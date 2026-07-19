using System.Text.Json.Serialization;

namespace AcrUpload.Api.Models;

/// <summary>
/// Persisted record of a (simulated) deployment, stored in Cosmos DB.
/// </summary>
public sealed class DeploymentEntity
{
    /// <summary>Cosmos DB document id and partition key.</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("n");

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("artifactReference")]
    public string ArtifactReference { get; set; } = string.Empty;

    [JsonPropertyName("registry")]
    public string? Registry { get; set; }

    [JsonPropertyName("repository")]
    public string? Repository { get; set; }

    [JsonPropertyName("tag")]
    public string? Tag { get; set; }

    [JsonPropertyName("manifestDigest")]
    public string? ManifestDigest { get; set; }

    [JsonPropertyName("manifestMediaType")]
    public string? ManifestMediaType { get; set; }

    [JsonPropertyName("manifestSizeBytes")]
    public long? ManifestSizeBytes { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = "Succeeded";

    [JsonPropertyName("createdAt")]
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
