namespace AcrUpload.Api.Models;

/// <summary>
/// Request for a short-lived, scoped token that lets a client push (AcrPush) an
/// artifact into the backing registry.
/// </summary>
/// <param name="Repository">
/// The repository to scope the token to, relative to the configured repository prefix
/// (e.g. "my-module"). When null, only the prefix is used.
/// </param>
public sealed record UploadTokenRequest(string? Repository);

/// <summary>
/// The upload "link" handed back to the client: a login server, the fully-qualified
/// repository, and a bearer token usable against the registry's OCI/Docker v2 API.
/// </summary>
public sealed record UploadTokenResponse(
    string LoginServer,
    string Repository,
    string AccessToken,
    DateTimeOffset ExpiresOn);
