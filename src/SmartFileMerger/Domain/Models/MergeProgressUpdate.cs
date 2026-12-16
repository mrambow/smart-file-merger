namespace SmartFileMerger.Domain.Models;

/// <summary>
/// Strukturierter, unveränderlicher Fortschritts-Snapshot des laufenden Merge-Vorgangs.
/// </summary>
public sealed record MergeProgressUpdate
{
    public int ProcessedFiles { get; }

    public int TotalFiles { get; }

    public long ProcessedBytes { get; }

    public long TotalBytes { get; }

    public TimeSpan Elapsed { get; }

    public TimeSpan? EstimatedRemaining { get; }

    public FolderProgressInfo CurrentFolder { get; }

    public RelativeFilePath CurrentFile { get; }

    public int FilesMovedDirectly { get; }

    public int IdenticalFilesSkipped { get; }

    public int ConflictsQueued { get; }

    public int ErrorsOccurred { get; }

    public MergeProgressUpdate(
        int processedFiles,
        int totalFiles,
        long processedBytes,
        long totalBytes,
        TimeSpan elapsed,
        TimeSpan? estimatedRemaining,
        FolderProgressInfo currentFolder,
        RelativeFilePath currentFile,
        int filesMovedDirectly,
        int identicalFilesSkipped,
        int conflictsQueued,
        int errorsOccurred)
    {
        ArgumentNullException.ThrowIfNull(currentFolder);
        ArgumentNullException.ThrowIfNull(currentFile);
        ArgumentOutOfRangeException.ThrowIfNegative(processedFiles);
        ArgumentOutOfRangeException.ThrowIfNegative(totalFiles);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(processedFiles, totalFiles);
        ArgumentOutOfRangeException.ThrowIfNegative(processedBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(totalBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(processedBytes, totalBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(filesMovedDirectly);
        ArgumentOutOfRangeException.ThrowIfNegative(identicalFilesSkipped);
        ArgumentOutOfRangeException.ThrowIfNegative(conflictsQueued);
        ArgumentOutOfRangeException.ThrowIfNegative(errorsOccurred);

        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(
            estimatedRemaining ?? TimeSpan.Zero,
            TimeSpan.Zero,
            nameof(estimatedRemaining));

        ProcessedFiles = processedFiles;
        TotalFiles = totalFiles;
        ProcessedBytes = processedBytes;
        TotalBytes = totalBytes;
        Elapsed = elapsed;
        EstimatedRemaining = estimatedRemaining;
        CurrentFolder = currentFolder;
        CurrentFile = currentFile;
        FilesMovedDirectly = filesMovedDirectly;
        IdenticalFilesSkipped = identicalFilesSkipped;
        ConflictsQueued = conflictsQueued;
        ErrorsOccurred = errorsOccurred;
    }
}
