namespace AcrUpload.Api.Options;

/// <summary>
/// Configuration for the Cosmos DB account used to persist deployment records.
/// </summary>
public sealed class CosmosOptions
{
    public const string SectionName = "Cosmos";

    /// <summary>
    /// The Cosmos DB account endpoint, e.g. "https://myaccount.documents.azure.com:443/".
    /// </summary>
    public string AccountEndpoint { get; set; } = string.Empty;

    /// <summary>
    /// Optional account key. When set (e.g. for the local Cosmos DB emulator) it is used
    /// for authentication instead of <see cref="Azure.Core.TokenCredential"/>.
    /// </summary>
    public string? AccountKey { get; set; }

    public string DatabaseName { get; set; } = "acrupload";

    public string ContainerName { get; set; } = "deployments";

    /// <summary>
    /// When true, the database and container are created on startup if they do not exist.
    /// Intended for local development against the emulator.
    /// </summary>
    public bool CreateResourcesOnStartup { get; set; }

    /// <summary>
    /// True when an account key is configured (e.g. the local emulator).
    /// </summary>
    public bool UsesAccountKey => !string.IsNullOrWhiteSpace(AccountKey);
}
