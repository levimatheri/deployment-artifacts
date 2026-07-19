using Newtonsoft.Json;

namespace DeploymentArtifacts;

// ---------------------------------------------------------------------------
// Cosmos documents (persisted). The Cosmos SDK serializes with Newtonsoft.Json
// by default and requires a lowercase "id" property.
// ---------------------------------------------------------------------------

/// <summary>
/// Manifest for a chunked deployment payload. One document per artifact.
/// </summary>
public class ArtifactDocument
{
    [JsonProperty("id")]
    public required string Id { get; set; }

    public required string Name { get; set; }

    public int ExpectedChunkCount { get; set; }

    public int ReceivedChunkCount { get; set; }

    public string? ContentType { get; set; }

    public long? TotalSize { get; set; }

    public string? Sha256 { get; set; }

    public string Status { get; set; } = ArtifactStatus.AwaitingChunks;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// A single chunk of an artifact. Partitioned by <see cref="ArtifactId"/> so all
/// chunks for an artifact are co-located. The document id is the chunk index.
/// </summary>
public class ItemDocument
{
    [JsonProperty("id")]
    public required string Id { get; set; }

    public required string ArtifactId { get; set; }

    public int Index { get; set; }

    /// <summary>Base64-encoded chunk bytes. Kept below the 2MB Cosmos document limit.</summary>
    public required string Data { get; set; }

    /// <summary>Raw (decoded) byte length of the chunk.</summary>
    public int Size { get; set; }

    public string? Sha256 { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// A deploy operation referencing an artifact. The reassembled payload is written
/// to a file (it can exceed the 2MB document limit) and referenced by path here.
/// </summary>
public class DeploymentDocument
{
    [JsonProperty("id")]
    public required string Id { get; set; }

    public required string ArtifactId { get; set; }

    public string ProvisioningState { get; set; } = DeploymentState.Accepted;

    public long? ReassembledSize { get; set; }

    public string? ReassembledPath { get; set; }

    public string? Sha256 { get; set; }

    public string? Error { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

public static class ArtifactStatus
{
    public const string AwaitingChunks = nameof(AwaitingChunks);
    public const string Complete = nameof(Complete);
}

public static class DeploymentState
{
    public const string Accepted = nameof(Accepted);
    public const string Succeeded = nameof(Succeeded);
    public const string Failed = nameof(Failed);
}

// ---------------------------------------------------------------------------
// Request DTOs (System.Text.Json, used by the minimal API). ARM-style envelope
// with a "properties" bag.
// ---------------------------------------------------------------------------

public record ArtifactProperties(
    int ExpectedChunkCount,
    string? ContentType = null,
    long? TotalSize = null,
    string? Sha256 = null);

public record ArtifactPutRequest(ArtifactProperties Properties);

public record ItemProperties(
    string Data,
    string? Sha256 = null);

public record ItemPutRequest(ItemProperties Properties);

public record DeployProperties(string ArtifactId);

public record DeployPutRequest(DeployProperties Properties);