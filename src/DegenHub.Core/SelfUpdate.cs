namespace DegenHub.Core;

public sealed record UpdateManifest(int SchemaVersion, string AppId, string Repository, string Tag,
    string Version, long Sequence, DateTimeOffset IssuedUtc, DateTimeOffset ExpiresUtc, string Channel,
    string Architecture, string Asset, long SizeBytes, string Sha256, string SourceCommit);
public sealed record UpdateCheckpoint(long Sequence, string ManifestSha256, DateTimeOffset LastVerifiedUtc);
public sealed record SelfUpdateResult(string Status, string LatestVersion, bool Authenticated, bool DownloadAvailable)
{
    public bool MetadataCheckSucceeded { get; init; }
}
/// <summary>A downloaded package whose bytes matched the signed manifest's size and SHA-256.</summary>
public sealed record VerifiedUpdatePackage(string Path, string Version, long SizeBytes, string Sha256);
public interface ISelfUpdateService
{
    Task<SelfUpdateResult> CheckAsync(ReleaseChannel channel, CancellationToken cancellationToken);
    Task<VerifiedUpdatePackage> DownloadAsync(CancellationToken cancellationToken);
}
public interface IUpdateCheckpointStore
{
    Task<UpdateCheckpoint?> LoadAsync(CancellationToken cancellationToken);
    Task SaveAsync(UpdateCheckpoint checkpoint, CancellationToken cancellationToken);
}
