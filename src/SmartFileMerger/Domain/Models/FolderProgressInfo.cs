namespace SmartFileMerger.Domain.Models;

/// <summary>
/// Repräsentiert den Fortschritt innerhalb des aktuell verarbeiteten Ordners.
/// </summary>
public sealed record FolderProgressInfo
{
    public RelativeFolderPath Folder { get; }

    public int ProcessedFiles { get; }

    public int TotalFiles { get; }

    public long ProcessedBytes { get; }

    public long TotalBytes { get; }

    public TimeSpan? EstimatedRemaining { get; }

    public FolderProgressInfo(
        RelativeFolderPath folder,
        int processedFiles,
        int totalFiles,
        long processedBytes,
        long totalBytes,
        TimeSpan? estimatedRemaining)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentOutOfRangeException.ThrowIfNegative(processedFiles);
        ArgumentOutOfRangeException.ThrowIfNegative(totalFiles);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(processedFiles, totalFiles);
        ArgumentOutOfRangeException.ThrowIfNegative(processedBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(totalBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(processedBytes, totalBytes);
        ArgumentOutOfRangeException.ThrowIfLessThan(
            estimatedRemaining ?? TimeSpan.Zero,
            TimeSpan.Zero,
            nameof(estimatedRemaining));

        Folder = folder;
        ProcessedFiles = processedFiles;
        TotalFiles = totalFiles;
        ProcessedBytes = processedBytes;
        TotalBytes = totalBytes;
        EstimatedRemaining = estimatedRemaining;
    }
}
