using System.Net;
using AcrUpload.Api.Models;
using AcrUpload.Api.Options;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;

namespace AcrUpload.Api.Services;

/// <summary>
/// Stores deployment records in a Cosmos DB container, partitioned by document id.
/// </summary>
public sealed class CosmosDeploymentStore(
    CosmosClient client,
    IOptions<CosmosOptions> options) : IDeploymentStore
{
    private readonly CosmosOptions options = options.Value;

    private Container Container => client.GetContainer(options.DatabaseName, options.ContainerName);

    public async Task<DeploymentEntity> SaveAsync(DeploymentEntity deployment, CancellationToken cancellationToken)
    {
        var response = await Container.UpsertItemAsync(
            deployment,
            new PartitionKey(deployment.Id),
            cancellationToken: cancellationToken);

        return response.Resource;
    }

    public async Task<DeploymentEntity?> GetAsync(string id, CancellationToken cancellationToken)
    {
        try
        {
            var response = await Container.ReadItemAsync<DeploymentEntity>(
                id,
                new PartitionKey(id),
                cancellationToken: cancellationToken);

            return response.Resource;
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }
}
