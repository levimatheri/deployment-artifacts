using AcrUpload.Api.Models;

namespace AcrUpload.Api.Services;

/// <summary>
/// Reads artifact content (manifests) from an Azure Container Registry.
/// </summary>
public interface IAcrContentReader
{
    /// <summary>
    /// Fetches the manifest for the given repository reference (tag or digest)
    /// using a pull-scoped token minted from the server's managed identity.
    /// </summary>
    Task<AcrManifest> ReadManifestAsync(string registry, string repository, string reference, CancellationToken cancellationToken);
}
