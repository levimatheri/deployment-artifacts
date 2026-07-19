using System.Net.Http.Headers;
using AcrUpload.Api.Models;

namespace AcrUpload.Api.Services;

/// <summary>
/// Reads manifests from ACR via the Docker/OCI registry v2 API, authenticating
/// with a pull-scoped token from <see cref="IAcrTokenService"/>.
/// </summary>
public sealed class AcrContentReader(
    HttpClient httpClient,
    IAcrTokenService tokenService,
    ILogger<AcrContentReader> logger) : IAcrContentReader
{
    // Manifest media types the registry may return for a Bicep/OCI artifact.
    private static readonly string[] ManifestMediaTypes =
    [
        "application/vnd.oci.image.manifest.v1+json",
        "application/vnd.oci.image.index.v1+json",
        "application/vnd.docker.distribution.manifest.v2+json",
        "application/vnd.docker.distribution.manifest.list.v2+json",
    ];

    public async Task<AcrManifest> ReadManifestAsync(string registry, string repository, string reference, CancellationToken cancellationToken)
    {
        var accessToken = await tokenService.GetAccessTokenAsync(registry, repository, "pull", cancellationToken);

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://{registry}/v2/{repository}/manifests/{reference}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        foreach (var acceptType in ManifestMediaTypes)
        {
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(acceptType));
        }

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var content = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Failed to read manifest {registry}/{repository}:{reference} ({(int)response.StatusCode}): {content}");
        }

        // ACR returns the canonical digest in the Docker-Content-Digest header.
        var digest = response.Headers.TryGetValues("Docker-Content-Digest", out var values)
            ? values.FirstOrDefault() ?? string.Empty
            : string.Empty;
        var mediaType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
        var size = response.Content.Headers.ContentLength ?? content.Length;

        logger.LogInformation(
            "Read manifest {Registry}/{Repository}:{Reference} digest={Digest} mediaType={MediaType} size={Size}",
            registry,
            repository,
            reference,
            digest,
            mediaType,
            size);

        return new AcrManifest(digest, mediaType, size, content);
    }
}
