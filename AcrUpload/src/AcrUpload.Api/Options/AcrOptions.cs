namespace AcrUpload.Api.Options;

/// <summary>
/// Configuration for the backing Azure Container Registry.
/// </summary>
public sealed class AcrOptions
{
    public const string SectionName = "Acr";

    /// <summary>
    /// The ACR login server, e.g. "myregistry.azurecr.io".
    /// </summary>
    public string LoginServer { get; set; } = string.Empty;

    /// <summary>
    /// Default repository namespace prefix that upload tokens are scoped to.
    /// </summary>
    public string RepositoryPrefix { get; set; } = "bicep/modules";
}
