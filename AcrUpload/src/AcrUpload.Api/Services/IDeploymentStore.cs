using AcrUpload.Api.Models;

namespace AcrUpload.Api.Services;

/// <summary>
/// Persists deployment records.
/// </summary>
public interface IDeploymentStore
{
    Task<DeploymentEntity> SaveAsync(DeploymentEntity deployment, CancellationToken cancellationToken);

    Task<DeploymentEntity?> GetAsync(string id, CancellationToken cancellationToken);
}
