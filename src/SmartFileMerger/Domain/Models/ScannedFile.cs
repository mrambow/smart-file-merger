namespace SmartFileMerger.Domain.Models;

/// <summary>
/// Repräsentiert eine beim Scan gefundene Quelldatei inklusive Dateigröße.
/// </summary>
public sealed record ScannedFile
{
    public RelativeFilePath RelativePath { get; }

    public long SizeInBytes { get; }

    public ScannedFile(RelativeFilePath relativePath, long sizeInBytes)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        ArgumentOutOfRangeException.ThrowIfNegative(sizeInBytes);

        RelativePath = relativePath;
        SizeInBytes = sizeInBytes;
    }
}
