namespace SmartFileMerger.Application;

using System.Diagnostics;
using SmartFileMerger.Domain.Models;

internal sealed record FolderFileBatch
{
    public RelativeFolderPath Folder { get; }

    public IReadOnlyList<ScannedFile> Files { get; }

    public long TotalBytes { get; }

    public FolderFileBatch(RelativeFolderPath folder, IReadOnlyList<ScannedFile> files)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(files);

        var snapshot = files.ToList();
        if (snapshot.Any(static file => file is null))
        {
            throw new ArgumentNullException(nameof(files), "Dateiliste darf keine Null-Einträge enthalten.");
        }

        Folder = folder;
        Files = snapshot.AsReadOnly();
        TotalBytes = SumBytesSaturating(snapshot);
    }

    private static long SumBytesSaturating(IReadOnlyList<ScannedFile> files)
    {
        var total = 0L;
        foreach (var file in files)
        {
            total = MergeProgressTracker.SaturatingAddBytes(total, file.SizeInBytes);
        }

        return total;
    }
}

internal readonly record struct MergeLiveCounters(
    int FilesMovedDirectly,
    int IdenticalFilesSkipped,
    int ConflictsQueued,
    int ErrorsOccurred);

/// <summary>
/// Gruppiert gescannte Dateien deterministisch nach Ordnern und berechnet
/// fortschreitende Gesamt- und Ordner-Restzeiten auf Basis eines hybriden Byte+Overhead-EMA-Modells.
/// </summary>
internal sealed class MergeProgressTracker
{
    private const long MetadataOverheadBytesPerFile = 64L * 1024L;
    private const double EmaSmoothingAlpha = 0.3;
    private const double MinEmaSampleSeconds = 0.05;
    private const double MaxEstimatedSeconds = 999.0 * 3600.0;

    private readonly Func<TimeSpan> _elapsedProvider;
    private readonly int _totalFiles;
    private readonly long _totalBytes;
    private readonly double _totalWorkUnits;

    private int _processedFiles;
    private long _processedBytes;
    private double _completedWorkUnits;

    private FolderFileBatch? _activeFolderBatch;
    private int _folderProcessedFiles;
    private long _folderProcessedBytes;
    private double _folderTotalWorkUnits;
    private double _folderCompletedWorkUnits;

    private TimeSpan _lastWindowTimestamp = TimeSpan.Zero;
    private double _windowWorkUnits;
    private double _smoothedWorkUnitsPerSecond;

    public MergeProgressTracker(
        IReadOnlyList<FolderFileBatch> folderBatches,
        Func<TimeSpan>? elapsedProvider = null)
    {
        ArgumentNullException.ThrowIfNull(folderBatches);

        _elapsedProvider = elapsedProvider ?? CreateDefaultElapsedProvider();
        _totalFiles = folderBatches.Sum(batch => batch.Files.Count);
        _totalBytes = SumBatchBytesSaturating(folderBatches);
        _totalWorkUnits = ((double)_totalFiles * MetadataOverheadBytesPerFile) + _totalBytes;
    }

    public static IReadOnlyList<FolderFileBatch> GroupByFolder(IReadOnlyList<ScannedFile> scannedFiles)
    {
        ArgumentNullException.ThrowIfNull(scannedFiles);

        if (scannedFiles.Count == 0)
        {
            return Array.Empty<FolderFileBatch>();
        }

        return scannedFiles
            .GroupBy(file => file.RelativePath.Folder)
            .OrderBy(group => group.Key)
            .Select(CreateFolderBatch)
            .ToList();
    }

    public static long SaturatingAddBytes(long left, long right) =>
        left > long.MaxValue - right ? long.MaxValue : left + right;

    public MergeProgressUpdate BeginFile(
        FolderFileBatch folderBatch,
        ScannedFile file,
        MergeLiveCounters counters)
    {
        ArgumentNullException.ThrowIfNull(folderBatch);
        ArgumentNullException.ThrowIfNull(file);

        EnsureActiveFolder(folderBatch);
        var elapsed = ReadNonNegativeElapsed();
        return CreateSnapshot(folderBatch, file, counters, elapsed);
    }

    public MergeProgressUpdate CompleteFile(
        FolderFileBatch folderBatch,
        ScannedFile file,
        MergeLiveCounters counters)
    {
        ArgumentNullException.ThrowIfNull(folderBatch);
        ArgumentNullException.ThrowIfNull(file);

        EnsureActiveFolder(folderBatch);

        var workDelta = (double)MetadataOverheadBytesPerFile + file.SizeInBytes;
        _processedFiles++;
        _processedBytes = SaturatingAddBytes(_processedBytes, file.SizeInBytes);
        _completedWorkUnits += workDelta;
        _folderProcessedFiles++;
        _folderProcessedBytes = SaturatingAddBytes(_folderProcessedBytes, file.SizeInBytes);
        _folderCompletedWorkUnits += workDelta;

        var elapsed = ReadNonNegativeElapsed();
        UpdateThroughputEstimate(workDelta, elapsed);

        return CreateSnapshot(folderBatch, file, counters, elapsed);
    }

    private static long SumBatchBytesSaturating(IReadOnlyList<FolderFileBatch> folderBatches)
    {
        var total = 0L;
        foreach (var batch in folderBatches)
        {
            total = SaturatingAddBytes(total, batch.TotalBytes);
        }

        return total;
    }

    private static FolderFileBatch CreateFolderBatch(IGrouping<RelativeFolderPath, ScannedFile> group)
    {
        var orderedFiles = group
            .OrderBy(file => file.RelativePath.FileName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(file => file.RelativePath.Value, StringComparer.Ordinal)
            .ToList();

        return new FolderFileBatch(orderedFiles[0].RelativePath.Folder, orderedFiles);
    }

    private static Func<TimeSpan> CreateDefaultElapsedProvider()
    {
        var stopwatch = Stopwatch.StartNew();
        return () => stopwatch.Elapsed;
    }

    private void EnsureActiveFolder(FolderFileBatch folderBatch)
    {
        if (_activeFolderBatch is not null && _activeFolderBatch.Folder == folderBatch.Folder)
        {
            return;
        }

        _activeFolderBatch = folderBatch;
        _folderProcessedFiles = 0;
        _folderProcessedBytes = 0L;
        _folderTotalWorkUnits = ((double)folderBatch.Files.Count * MetadataOverheadBytesPerFile) + folderBatch.TotalBytes;
        _folderCompletedWorkUnits = 0.0;
    }

    private TimeSpan ReadNonNegativeElapsed()
    {
        var elapsed = _elapsedProvider();
        return elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed;
    }

    private void UpdateThroughputEstimate(double workDelta, TimeSpan elapsed)
    {
        _windowWorkUnits += workDelta;
        var windowSeconds = (elapsed - _lastWindowTimestamp).TotalSeconds;
        if (windowSeconds < MinEmaSampleSeconds)
        {
            return;
        }

        var instantRate = _windowWorkUnits / windowSeconds;
        _smoothedWorkUnitsPerSecond = _smoothedWorkUnitsPerSecond <= 0.0
            ? instantRate
            : (EmaSmoothingAlpha * instantRate) + ((1.0 - EmaSmoothingAlpha) * _smoothedWorkUnitsPerSecond);

        _lastWindowTimestamp = elapsed;
        _windowWorkUnits = 0.0;
    }

    private MergeProgressUpdate CreateSnapshot(
        FolderFileBatch folderBatch,
        ScannedFile file,
        MergeLiveCounters counters,
        TimeSpan elapsed)
    {
        var remainingOverallWorkUnits = Math.Max(0.0, _totalWorkUnits - _completedWorkUnits);
        var remainingFolderWorkUnits = Math.Max(0.0, _folderTotalWorkUnits - _folderCompletedWorkUnits);

        var folderInfo = new FolderProgressInfo(
            folderBatch.Folder,
            _folderProcessedFiles,
            folderBatch.Files.Count,
            _folderProcessedBytes,
            folderBatch.TotalBytes,
            EstimateRemaining(remainingFolderWorkUnits, elapsed));

        return new MergeProgressUpdate(
            _processedFiles,
            _totalFiles,
            _processedBytes,
            _totalBytes,
            elapsed,
            EstimateRemaining(remainingOverallWorkUnits, elapsed),
            folderInfo,
            file.RelativePath,
            counters.FilesMovedDirectly,
            counters.IdenticalFilesSkipped,
            counters.ConflictsQueued,
            counters.ErrorsOccurred);
    }

    private TimeSpan? EstimateRemaining(double remainingWorkUnits, TimeSpan elapsed)
    {
        if (_processedFiles == 0)
        {
            return null;
        }

        if (remainingWorkUnits <= 0.0)
        {
            return TimeSpan.Zero;
        }

        var rate = GetEffectiveWorkUnitsPerSecond(elapsed);
        if (rate <= 0.0)
        {
            return null;
        }

        var estimatedSeconds = Math.Min(remainingWorkUnits / rate, MaxEstimatedSeconds);
        return TimeSpan.FromSeconds(estimatedSeconds);
    }

    private double GetEffectiveWorkUnitsPerSecond(TimeSpan elapsed)
    {
        if (_smoothedWorkUnitsPerSecond > 0.0)
        {
            return _smoothedWorkUnitsPerSecond;
        }

        if (elapsed > TimeSpan.Zero && _completedWorkUnits > 0.0)
        {
            return _completedWorkUnits / elapsed.TotalSeconds;
        }

        return 0.0;
    }
}
