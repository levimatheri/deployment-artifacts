using AcrUpload.Api.Options;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;

namespace AcrUpload.Api.Services;

/// <summary>
/// Creates the Cosmos DB database and container on startup when
/// <see cref="CosmosOptions.CreateResourcesOnStartup"/> is enabled. This is primarily
/// intended for local development against the Cosmos DB emulator.
/// </summary>
public sealed class CosmosInitializer(
    CosmosClient client,
    IOptions<CosmosOptions> options,
    ILogger<CosmosInitializer> logger) : IHostedService
{
    private readonly CosmosOptions options = options.Value;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.CreateResourcesOnStartup)
        {
            return;
        }

        logger.LogInformation(
            "Ensuring Cosmos DB database '{Database}' and container '{Container}' exist.",
            options.DatabaseName,
            options.ContainerName);

        var database = await client.CreateDatabaseIfNotExistsAsync(
            options.DatabaseName,
            cancellationToken: cancellationToken);

        await database.Database.CreateContainerIfNotExistsAsync(
            new ContainerProperties(options.ContainerName, partitionKeyPath: "/id"),
            cancellationToken: cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
