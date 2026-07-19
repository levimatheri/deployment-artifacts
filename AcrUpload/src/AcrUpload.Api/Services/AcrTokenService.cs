using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using AcrUpload.Api.Models;
using AcrUpload.Api.Options;
using Azure.Core;
using Microsoft.Extensions.Options;

namespace AcrUpload.Api.Services;

/// <summary>
/// Implements the ACR OAuth2 token exchange:
/// 1. Acquire an AAD token via the server's managed identity.
/// 2. Exchange it for an ACR refresh token (/oauth2/exchange).
/// 3. Exchange the refresh token for an access token scoped to pull+push on a
///    specific repository (/oauth2/token).
/// The resulting access token is what a client uses as a bearer credential when
/// pushing an artifact with the OCI/Docker v2 API.
/// </summary>
public sealed class AcrTokenService(
    HttpClient httpClient,
    TokenCredential credential,
    IOptions<AcrOptions> options,
    ILogger<AcrTokenService> logger) : IAcrTokenService
{
    // AAD resource (audience) for Azure Container Registry.
    private static readonly string[] AcrScopes = ["https://containerregistry.azure.net/.default"];

    private readonly AcrOptions options = options.Value;

    public async Task<UploadTokenResponse> GetUploadTokenAsync(string? repository, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.LoginServer))
        {
            throw new InvalidOperationException("Acr:LoginServer is not configured.");
        }

        var fullRepository = BuildRepository(repository);
        var loginServer = options.LoginServer;

        var accessToken = await GetAccessTokenAsync(loginServer, fullRepository, "pull,push", cancellationToken);

        logger.LogInformation("Issued ACR push token for {LoginServer}/{Repository}", loginServer, fullRepository);

        // Security note: logs the raw push token. Keep at Debug and never enable in production.
        logger.LogDebug(
            "ACR push token for {LoginServer}/{Repository}: {AccessToken}",
            loginServer,
            fullRepository,
            accessToken);

        // ACR access tokens are valid for ~3 hours; report a conservative expiry.
        return new UploadTokenResponse(
            loginServer,
            fullRepository,
            accessToken,
            DateTimeOffset.UtcNow.AddHours(3));
    }

    public async Task<string> GetAccessTokenAsync(string loginServer, string repository, string actions, CancellationToken cancellationToken)
    {
        var aadToken = await credential.GetTokenAsync(
            new TokenRequestContext(AcrScopes),
            cancellationToken);

        var refreshToken = await ExchangeForRefreshTokenAsync(loginServer, aadToken.Token, cancellationToken);
        return await ExchangeForAccessTokenAsync(loginServer, repository, actions, refreshToken, cancellationToken);
    }

    private string BuildRepository(string? repository)
    {
        var prefix = options.RepositoryPrefix.Trim('/');
        var suffix = repository?.Trim('/');

        return string.IsNullOrEmpty(suffix)
            ? prefix
            : string.IsNullOrEmpty(prefix) ? suffix : $"{prefix}/{suffix}";
    }

    private async Task<string> ExchangeForRefreshTokenAsync(string loginServer, string aadToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{loginServer}/oauth2/exchange")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "access_token",
                ["service"] = loginServer,
                ["access_token"] = aadToken,
            }),
        };

        var payload = await SendAsync<AcrRefreshTokenResponse>(request, cancellationToken);

        if (string.IsNullOrEmpty(payload.RefreshToken))
        {
            throw new InvalidOperationException("ACR did not return a refresh token.");
        }

        return payload.RefreshToken;
    }

    private async Task<string> ExchangeForAccessTokenAsync(string loginServer, string repository, string actions, string refreshToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{loginServer}/oauth2/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["service"] = loginServer,
                ["scope"] = $"repository:{repository}:{actions}",
                ["refresh_token"] = refreshToken,
            }),
        };

        var payload = await SendAsync<AcrAccessTokenResponse>(request, cancellationToken);

        if (string.IsNullOrEmpty(payload.AccessToken))
        {
            throw new InvalidOperationException("ACR did not return an access token.");
        }

        return payload.AccessToken;
    }

    private async Task<T> SendAsync<T>(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"ACR token request to {request.RequestUri} failed with {(int)response.StatusCode}: {body}");
        }

        return JsonSerializer.Deserialize<T>(body)
            ?? throw new InvalidOperationException($"ACR returned an empty response for {request.RequestUri}.");
    }

    private sealed record AcrRefreshTokenResponse(
        [property: JsonPropertyName("refresh_token")] string? RefreshToken);

    private sealed record AcrAccessTokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken);
}
