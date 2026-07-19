namespace AcrUpload.Api.Models;

/// <summary>
/// A parsed OCI artifact reference of the form
/// "registry/repository:tag" or "registry/repository@digest".
/// </summary>
public sealed record ArtifactReference(string Registry, string Repository, string? Tag, string? Digest)
{
    public static bool TryParse(string? value, out ArtifactReference reference)
    {
        reference = new ArtifactReference(string.Empty, string.Empty, null, null);

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var remainder = value.Trim();
        string? digest = null;
        string? tag = null;

        var atIndex = remainder.IndexOf('@');
        if (atIndex >= 0)
        {
            digest = remainder[(atIndex + 1)..];
            remainder = remainder[..atIndex];
        }
        else
        {
            // A ':' after the last '/' denotes a tag (ports appear before the first '/').
            var lastSlash = remainder.LastIndexOf('/');
            var colonIndex = remainder.LastIndexOf(':');
            if (colonIndex > lastSlash)
            {
                tag = remainder[(colonIndex + 1)..];
                remainder = remainder[..colonIndex];
            }
        }

        var firstSlash = remainder.IndexOf('/');
        if (firstSlash <= 0 || firstSlash == remainder.Length - 1)
        {
            return false;
        }

        var registry = remainder[..firstSlash];
        var repository = remainder[(firstSlash + 1)..];

        if (string.IsNullOrEmpty(registry) || string.IsNullOrEmpty(repository))
        {
            return false;
        }

        reference = new ArtifactReference(registry, repository, tag, digest);
        return true;
    }
}
