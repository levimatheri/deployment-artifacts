using AcrUpload.Api.Models;
using AcrUpload.Api.Services;

namespace AcrUpload.Api.Endpoints;

public static class RegistryEndpoints
{
    public static IEndpointRouteBuilder MapRegistryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/registry").WithTags("Registry");

        // Requests a short-lived, repository-scoped push token ("upload link").
        group.MapPost("/upload-token", async (
            UploadTokenRequest request,
            IAcrTokenService tokenService,
            CancellationToken cancellationToken) =>
        {
            var token = await tokenService.GetUploadTokenAsync(request.Repository, cancellationToken);
            return Results.Ok(token);
        })
        .WithName("GetUploadToken")
        .WithSummary("Issues a scoped ACR push token that a client can use to AcrPush an artifact.");

        return app;
    }
}
