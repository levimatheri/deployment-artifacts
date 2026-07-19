namespace AcrUpload.Api.Models;

/// <summary>
/// Request to (simulate) deploying a previously-pushed artifact.
/// </summary>
/// <param name="ArtifactReference">
/// The full OCI artifact reference the client pushed, e.g.
/// "myregistry.azurecr.io/bicep/modules/my-module:v1".
/// </param>
/// <param name="Name">An optional friendly name for the deployment.</param>
public sealed record DeployRequest(string ArtifactReference, string? Name);

/// <summary>
/// Result of a simulated deployment.
/// </summary>
public sealed record DeployResponse(
    string DeploymentId,
    string Status,
    string ArtifactReference,
    DateTimeOffset CreatedAt);
