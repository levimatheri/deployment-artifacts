using Microsoft.Azure.Cosmos;

namespace DeploymentArtifacts.Storage;

/// <summary>
/// Thin wrapper over the three Cosmos containers backing the server.
/// </summary>
public sealed class CosmosArtifactStore
{
    private readonly Container artifacts;
    private readonly Container items;
    private readonly Container deployments;

    private CosmosArtifactStore(Container artifacts, Container items, Container deployments)
    {
        this.artifacts = artifacts;
        this.items = items;
        this.deployments = deployments;
    }

    public static async Task<CosmosArtifactStore> CreateAsync(CosmosClient client, string databaseName, CancellationToken cancellationToken = default)
    {
        var database = (await client.CreateDatabaseIfNotExistsAsync(databaseName, cancellationToken: cancellationToken)).Database;

        var artifacts = (await database.CreateContainerIfNotExistsAsync(new ContainerProperties("artifacts", "/id"), cancellationToken: cancellationToken)).Container;
        var items = (await database.CreateContainerIfNotExistsAsync(new ContainerProperties("items", "/artifactId"), cancellationToken: cancellationToken)).Container;
        var deployments = (await database.CreateContainerIfNotExistsAsync(new ContainerProperties("deployments", "/id"), cancellationToken: cancellationToken)).Container;

        return new CosmosArtifactStore(artifacts, items, deployments);
    }

    // -- Artifacts --------------------------------------------------------

    public async Task<ArtifactDocument> UpsertArtifactAsync(ArtifactDocument doc, CancellationToken cancellationToken = default)
    {
        var response = await artifacts.UpsertItemAsync(doc, new PartitionKey(doc.Id), cancellationToken: cancellationToken);
        return response.Resource;
    }

    public async Task<ArtifactDocument?> TryGetArtifactAsync(string id, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await artifacts.ReadItemAsync<ArtifactDocument>(id, new PartitionKey(id), cancellationToken: cancellationToken);
            return response.Resource;
        }
        catch (CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    // -- Items ------------------------------------------------------------

    public async Task<ItemDocument> UpsertItemAsync(ItemDocument doc, CancellationToken cancellationToken = default)
    {
        var response = await items.UpsertItemAsync(doc, new PartitionKey(doc.ArtifactId), cancellationToken: cancellationToken);
        return response.Resource;
    }

    public async Task<int> CountItemsAsync(string artifactId, CancellationToken cancellationToken = default)
    {
        var query = new QueryDefinition("SELECT VALUE COUNT(1) FROM c WHERE c.artifactId = @artifactId")
            .WithParameter("@artifactId", artifactId);

        using var iterator = items.GetItemQueryIterator<int>(
            query,
            requestOptions: new QueryRequestOptions { PartitionKey = new PartitionKey(artifactId) });

        var count = 0;
        while (iterator.HasMoreResults)
        {
            foreach (var value in await iterator.ReadNextAsync(cancellationToken))
            {
                count += value;
            }
        }

        return count;
    }

    public async Task<IReadOnlyList<ItemDocument>> GetItemsOrderedAsync(string artifactId, CancellationToken cancellationToken = default)
    {
        var query = new QueryDefinition("SELECT * FROM c WHERE c.artifactId = @artifactId ORDER BY c.index ASC")
            .WithParameter("@artifactId", artifactId);

        using var iterator = items.GetItemQueryIterator<ItemDocument>(
            query,
            requestOptions: new QueryRequestOptions { PartitionKey = new PartitionKey(artifactId) });

        var results = new List<ItemDocument>();
        while (iterator.HasMoreResults)
        {
            results.AddRange(await iterator.ReadNextAsync(cancellationToken));
        }

        return results;
    }

    // -- Deployments ------------------------------------------------------

    public async Task<DeploymentDocument> UpsertDeploymentAsync(DeploymentDocument doc, CancellationToken cancellationToken = default)
    {
        var response = await deployments.UpsertItemAsync(doc, new PartitionKey(doc.Id), cancellationToken: cancellationToken);
        return response.Resource;
    }

    public async Task<DeploymentDocument?> TryGetDeploymentAsync(string id, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await deployments.ReadItemAsync<DeploymentDocument>(id, new PartitionKey(id), cancellationToken: cancellationToken);
            return response.Resource;
        }
        catch (CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }
}
