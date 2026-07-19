using AcrUpload.Api.Models;

namespace AcrUpload.Api.Services;

/// <summary>
/// Produces short-lived, repository-scoped push tokens for the backing ACR using
/// the server's own managed identity.
/// </summary>
public interface IAcrTokenService
{
    Task<UploadTokenResponse> GetUploadTokenAsync(string? repository, CancellationToken cancellationToken);

    /// <summary>
    /// Gets a raw ACR access token scoped to the given repository and actions
    /// (e.g. "pull" or "pull,push") for use as a bearer credential against the
    /// registry's OCI/Docker v2 API.
    /// </summary>
    Task<string> GetAccessTokenAsync(string loginServer, string repository, string actions, CancellationToken cancellationToken);
}
