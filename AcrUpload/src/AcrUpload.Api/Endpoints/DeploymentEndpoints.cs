using AcrUpload.Api.Models;
using AcrUpload.Api.Services;

namespace AcrUpload.Api.Endpoints;

public static class DeploymentEndpoints
{
    public static IEndpointRouteBuilder MapDeploymentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/deploy").WithTags("Deployments");

        // Simulates deploying a pushed artifact and records it in Cosmos DB.
        group.MapPost("/", async (
            DeployRequest request,
            IAcrContentReader contentReader,
            IDeploymentStore store,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var logger = loggerFactory.CreateLogger("Deployments");

            if (!ArtifactReference.TryParse(request.ArtifactReference, out var parsed))
            {
                return Results.BadRequest(new { error = "Invalid artifact reference. Expected 'registry/repository:tag' or 'registry/repository@digest'." });
            }

            // Pull the artifact manifest from ACR to confirm it exists and capture its digest.
            var reference = parsed.Digest ?? parsed.Tag ?? "latest";
            AcrManifest manifest;
            try
            {
                manifest = await contentReader.ReadManifestAsync(parsed.Registry, parsed.Repository, reference, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to read artifact {ArtifactReference} from ACR", request.ArtifactReference);
                return Results.Problem(
                    detail: $"Could not read artifact '{request.ArtifactReference}' from the registry: {ex.Message}",
                    statusCode: StatusCodes.Status502BadGateway);
            }

            var entity = new DeploymentEntity
            {
                Name = request.Name,
                ArtifactReference = request.ArtifactReference,
                Registry = parsed.Registry,
                Repository = parsed.Repository,
                Tag = parsed.Tag ?? parsed.Digest,
                ManifestDigest = manifest.Digest,
                ManifestMediaType = manifest.MediaType,
                ManifestSizeBytes = manifest.SizeBytes,
                Status = "Succeeded",
            };

            var saved = await store.SaveAsync(entity, cancellationToken);

            logger.LogInformation(
                "Recorded simulated deployment {DeploymentId} for {ArtifactReference} (digest {Digest})",
                saved.Id,
                saved.ArtifactReference,
                saved.ManifestDigest);

            var response = new DeployResponse(saved.Id, saved.Status, saved.ArtifactReference, saved.CreatedAt);
            return Results.Created($"/deploy/{saved.Id}", response);
        })
        .WithName("Deploy")
        .WithSummary("Simulates deploying an artifact reference and persists the deployment record.");

        group.MapGet("/{id}", async (
            string id,
            IDeploymentStore store,
            CancellationToken cancellationToken) =>
        {
            var entity = await store.GetAsync(id, cancellationToken);
            return entity is null ? Results.NotFound() : Results.Ok(entity);
        })
        .WithName("GetDeployment")
        .WithSummary("Gets a previously recorded deployment by id.");

        return app;
    }
}
