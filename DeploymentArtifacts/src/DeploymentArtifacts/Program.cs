using System.Security.Cryptography;
using DeploymentArtifacts;
using DeploymentArtifacts.Storage;
using Microsoft.Azure.Cosmos;

// Max base64 length per chunk document. Cosmos caps documents at 2MB; leave
// headroom for the surrounding JSON envelope.
const int MaxBase64Length = 1_900_000;

var builder = WebApplication.CreateBuilder(args);

var cosmosConnectionString = builder.Configuration["Cosmos:ConnectionString"]
    // Well-known local Cosmos DB emulator connection string.
    ?? "AccountEndpoint=https://localhost:8081/;AccountKey=C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEHLM+4QDU5DE2nQ9nDuVTqobD4b8mGGyPMbIZnqyMsEcaGQy67XIw/Jw==";
var databaseName = builder.Configuration["Cosmos:DatabaseName"] ?? "DeploymentArtifacts";
var outputDirectory = builder.Configuration["Artifacts:OutputDirectory"]
    ?? Path.Combine(Path.GetTempPath(), "deployment-artifacts");

builder.Services.AddSingleton(_ =>
{
    var options = new CosmosClientOptions
    {
        ConnectionMode = ConnectionMode.Gateway,
        LimitToEndpoint = true,
        // Serialize C# PascalCase properties as camelCase so they match the
        // partition key paths (/artifactId) and the SQL queries (c.artifactId, c.index).
        SerializerOptions = new CosmosSerializationOptions
        {
            PropertyNamingPolicy = CosmosPropertyNamingPolicy.CamelCase,
        },
    };

    // The Cosmos emulator uses a self-signed certificate. Only bypass validation
    // in Development so this never weakens a real deployment.
    if (builder.Environment.IsDevelopment())
    {
        options.HttpClientFactory = () => new HttpClient(new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        });
    }

    return new CosmosClient(cosmosConnectionString, options);
});

builder.Services.AddSingleton(sp =>
    CosmosArtifactStore.CreateAsync(sp.GetRequiredService<CosmosClient>(), databaseName).GetAwaiter().GetResult());

var app = builder.Build();

Directory.CreateDirectory(outputDirectory);

// -- PUT artifact -----------------------------------------------------------
app.MapPut("/artifacts/{artifactName}", async (
    string artifactName,
    ArtifactPutRequest request,
    CosmosArtifactStore store,
    CancellationToken cancellationToken) =>
{
    if (request.Properties.ExpectedChunkCount <= 0)
    {
        return Results.BadRequest(Error("InvalidExpectedChunkCount", "expectedChunkCount must be greater than zero."));
    }

    var existing = await store.TryGetArtifactAsync(artifactName, cancellationToken);
    var now = DateTimeOffset.UtcNow;

    var doc = new ArtifactDocument
    {
        Id = artifactName,
        Name = artifactName,
        ExpectedChunkCount = request.Properties.ExpectedChunkCount,
        ReceivedChunkCount = existing?.ReceivedChunkCount ?? 0,
        ContentType = request.Properties.ContentType,
        TotalSize = request.Properties.TotalSize,
        Sha256 = request.Properties.Sha256,
        Status = (existing?.ReceivedChunkCount ?? 0) >= request.Properties.ExpectedChunkCount
            ? ArtifactStatus.Complete
            : ArtifactStatus.AwaitingChunks,
        CreatedAt = existing?.CreatedAt ?? now,
        UpdatedAt = now,
    };

    var saved = await store.UpsertArtifactAsync(doc, cancellationToken);
    return existing is null ? Results.Created($"/artifacts/{artifactName}", saved) : Results.Ok(saved);
});

// -- PUT item (chunk) -------------------------------------------------------
app.MapPut("/artifacts/{artifactName}/items/{index:int}", async (
    string artifactName,
    int index,
    ItemPutRequest request,
    CosmosArtifactStore store,
    CancellationToken cancellationToken) =>
{
    var artifact = await store.TryGetArtifactAsync(artifactName, cancellationToken);
    if (artifact is null)
    {
        return Results.NotFound(Error("ArtifactNotFound", $"Artifact '{artifactName}' does not exist."));
    }

    if (index < 0 || index >= artifact.ExpectedChunkCount)
    {
        return Results.BadRequest(Error("IndexOutOfRange", $"Chunk index {index} is outside [0, {artifact.ExpectedChunkCount})."));
    }

    if (string.IsNullOrEmpty(request.Properties.Data))
    {
        return Results.BadRequest(Error("EmptyChunk", "Chunk data must not be empty."));
    }

    if (request.Properties.Data.Length > MaxBase64Length)
    {
        return Results.BadRequest(Error("ChunkTooLarge", $"Base64 chunk length {request.Properties.Data.Length} exceeds the {MaxBase64Length} limit."));
    }

    byte[] bytes;
    try
    {
        bytes = Convert.FromBase64String(request.Properties.Data);
    }
    catch (FormatException)
    {
        return Results.BadRequest(Error("InvalidBase64", "Chunk data is not valid base64."));
    }

    var item = new ItemDocument
    {
        Id = index.ToString(),
        ArtifactId = artifactName,
        Index = index,
        Data = request.Properties.Data,
        Size = bytes.Length,
        Sha256 = request.Properties.Sha256,
        CreatedAt = DateTimeOffset.UtcNow,
    };

    var saved = await store.UpsertItemAsync(item, cancellationToken);

    // Recompute received count so re-PUTs of the same index stay idempotent.
    var received = await store.CountItemsAsync(artifactName, cancellationToken);
    artifact.ReceivedChunkCount = received;
    artifact.Status = received >= artifact.ExpectedChunkCount ? ArtifactStatus.Complete : ArtifactStatus.AwaitingChunks;
    artifact.UpdatedAt = DateTimeOffset.UtcNow;
    await store.UpsertArtifactAsync(artifact, cancellationToken);

    return Results.Ok(saved);
});

// -- PUT deploy operation ---------------------------------------------------
app.MapPut("/deployments/{deploymentName}", async (
    string deploymentName,
    DeployPutRequest request,
    CosmosArtifactStore store,
    CancellationToken cancellationToken) =>
{
    var artifactId = request.Properties.ArtifactId;
    var artifact = await store.TryGetArtifactAsync(artifactId, cancellationToken);
    if (artifact is null)
    {
        return Results.NotFound(Error("ArtifactNotFound", $"Artifact '{artifactId}' does not exist."));
    }

    var received = await store.CountItemsAsync(artifactId, cancellationToken);
    if (received != artifact.ExpectedChunkCount)
    {
        return Results.Conflict(Error(
            "IncompleteArtifact",
            $"Artifact '{artifactId}' has {received}/{artifact.ExpectedChunkCount} chunks."));
    }

    var now = DateTimeOffset.UtcNow;
    var items = await store.GetItemsOrderedAsync(artifactId, cancellationToken);

    // Validate contiguous indices 0..N-1 before reassembling.
    for (var i = 0; i < items.Count; i++)
    {
        if (items[i].Index != i)
        {
            return await FailDeployment(store, deploymentName, artifactId, now,
                "MissingChunk", $"Expected chunk index {i} but found {items[i].Index}.", cancellationToken);
        }
    }

    var outputPath = Path.Combine(outputDirectory, $"{artifactId}.json");
    long totalSize;
    string hashHex;
    try
    {
        await using var output = File.Create(outputPath);
        using var sha = SHA256.Create();
        await using var cryptoStream = new CryptoStream(output, sha, CryptoStreamMode.Write);

        foreach (var item in items)
        {
            var bytes = Convert.FromBase64String(item.Data);
            await cryptoStream.WriteAsync(bytes, cancellationToken);
        }

        await cryptoStream.FlushFinalBlockAsync(cancellationToken);
        totalSize = output.Length;
        hashHex = Convert.ToHexString(sha.Hash!).ToLowerInvariant();
    }
    catch (Exception ex)
    {
        return await FailDeployment(store, deploymentName, artifactId, now,
            "ReassemblyFailed", ex.Message, cancellationToken);
    }

    // Optional integrity checks against declared manifest values.
    if (artifact.TotalSize is { } expectedSize && expectedSize != totalSize)
    {
        return await FailDeployment(store, deploymentName, artifactId, now,
            "SizeMismatch", $"Reassembled size {totalSize} does not match declared {expectedSize}.", cancellationToken);
    }

    if (artifact.Sha256 is { } expectedHash && !string.Equals(expectedHash, hashHex, StringComparison.OrdinalIgnoreCase))
    {
        return await FailDeployment(store, deploymentName, artifactId, now,
            "HashMismatch", "Reassembled SHA-256 does not match the declared hash.", cancellationToken);
    }

    var deployment = new DeploymentDocument
    {
        Id = deploymentName,
        ArtifactId = artifactId,
        ProvisioningState = DeploymentState.Succeeded,
        ReassembledSize = totalSize,
        ReassembledPath = outputPath,
        Sha256 = hashHex,
        CreatedAt = now,
        UpdatedAt = DateTimeOffset.UtcNow,
    };

    var saved = await store.UpsertDeploymentAsync(deployment, cancellationToken);
    return Results.Ok(saved);
});

// -- Read endpoints (convenience) -------------------------------------------
app.MapGet("/artifacts/{artifactName}", async (string artifactName, CosmosArtifactStore store, CancellationToken cancellationToken) =>
    await store.TryGetArtifactAsync(artifactName, cancellationToken) is { } a
        ? Results.Ok(a)
        : Results.NotFound(Error("ArtifactNotFound", $"Artifact '{artifactName}' does not exist.")));

app.MapGet("/artifacts/{artifactName}/items", async (string artifactName, CosmosArtifactStore store, CancellationToken cancellationToken) =>
    Results.Ok(await store.GetItemsOrderedAsync(artifactName, cancellationToken)));

app.MapGet("/deployments/{deploymentName}", async (string deploymentName, CosmosArtifactStore store, CancellationToken cancellationToken) =>
    await store.TryGetDeploymentAsync(deploymentName, cancellationToken) is { } d
        ? Results.Ok(d)
        : Results.NotFound(Error("DeploymentNotFound", $"Deployment '{deploymentName}' does not exist.")));

await app.RunAsync();

static object Error(string code, string message) => new { error = new { code, message } };

static async Task<IResult> FailDeployment(
    CosmosArtifactStore store,
    string deploymentName,
    string artifactId,
    DateTimeOffset createdAt,
    string code,
    string message,
    CancellationToken cancellationToken)
{
    await store.UpsertDeploymentAsync(new DeploymentDocument
    {
        Id = deploymentName,
        ArtifactId = artifactId,
        ProvisioningState = DeploymentState.Failed,
        Error = message,
        CreatedAt = createdAt,
        UpdatedAt = DateTimeOffset.UtcNow,
    }, cancellationToken);

    return Results.Conflict(Error(code, message));
}