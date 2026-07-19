namespace AcrUpload.Api.Models;

/// <summary>
/// The manifest of an artifact read from the registry.
/// </summary>
public sealed record AcrManifest(
    string Digest,
    string MediaType,
    long SizeBytes,
    string Content);
