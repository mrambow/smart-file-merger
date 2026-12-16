namespace SmartFileMerger.Presentation;

using System.Diagnostics;
using System.Globalization;
using Spectre.Console;
using Spectre.Console.Rendering;
using SmartFileMerger.Domain.Models;

/// <summary>
/// Rendert die zweistufige Live-Fortschrittsanzeige (Gesamt und aktueller Ordner)
/// inklusive Dateizähler, Datenvolumen, Restzeit und Statuszeile via Spectre.Console.
/// </summary>
internal static class MergeProgressRenderer
{
    private const string OverallDescription = "[bold green]Gesamt[/]";
    private const string InitialFolderDescription = "[cyan]Ordner:[/] [dim]Vorbereiten …[/]";
    private const string RootFolderDisplayName = "(Stammverzeichnis)";
    private const string Ellipsis = "…";
    private const string MissingEtaText = "ETA --:--";
    private const char PrimaryDirectorySeparator = '\\';
    private const int ProgressBarWidth = 14;
    private const int MaxFolderDisplayLength = 20;
    private const int MaxFileNameDisplayLength = 36;
    private const int ExtensionReserveChars = 4;
    private const int StemContextChars = 3;
    private const int DefaultSuffixDivisor = 3;
    private const int MinPrefixChars = 2;
    private const int RefreshIntervalMilliseconds = 50;
    private const double MinTaskMaxValue = 1.0;

    private static readonly CultureInfo CountCulture = CultureInfo.GetCultureInfo("de-DE");

    public static void Run(IAnsiConsole console, Action<Action<MergeProgressUpdate>> work)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(work);

        var state = new RenderState();

        console.Progress()
            .AutoClear(false)
            .AutoRefresh(true)
            .Columns(
                new TaskDescriptionColumn { Alignment = Justify.Left },
                new ProgressBarColumn { Width = ProgressBarWidth },
                new PercentageColumn(),
                new ProgressMetricsColumn(state),
                new ProgressTimingColumn(state),
                new SpinnerColumn())
            .UseRenderHook((renderable, _) => BuildCompositeView(renderable, state))
            .Start(ctx => ExecuteProgress(ctx, state, work));
    }

    private static void ExecuteProgress(
        ProgressContext ctx,
        RenderState state,
        Action<Action<MergeProgressUpdate>> work)
    {
        var overallTask = ctx.AddTask(OverallDescription, autoStart: true, maxValue: MinTaskMaxValue);
        var folderTask = ctx.AddTask(InitialFolderDescription, autoStart: true, maxValue: MinTaskMaxValue);

        state.Initialize(overallTask.Id);

        var refreshStopwatch = Stopwatch.StartNew();
        work(update => ApplyUpdate(ctx, overallTask, folderTask, state, refreshStopwatch, update));
        state.MarkCompleted();
        ctx.Refresh();
    }

    private static void ApplyUpdate(
        ProgressContext ctx,
        ProgressTask overallTask,
        ProgressTask folderTask,
        RenderState state,
        Stopwatch refreshStopwatch,
        MergeProgressUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);

        var folderChanged = state.ApplyUpdate(
            update,
            isNewFolder => UpdateProgressTasks(overallTask, folderTask, update, isNewFolder));

        if (ShouldRefresh(update, folderChanged, refreshStopwatch))
        {
            ctx.Refresh();
            refreshStopwatch.Restart();
        }
    }

    private static void UpdateProgressTasks(
        ProgressTask overallTask,
        ProgressTask folderTask,
        MergeProgressUpdate update,
        bool folderChanged)
    {
        if (folderChanged)
        {
            var displayFolder = FormatFolderDisplayName(update.CurrentFolder.Folder);
            folderTask.Description = $"[cyan]Ordner:[/] {Markup.Escape(displayFolder)}";
            SetTaskProgressSafely(overallTask, update.ProcessedFiles, Math.Max(MinTaskMaxValue, update.TotalFiles));
            SetTaskProgressSafely(folderTask, update.CurrentFolder.ProcessedFiles, Math.Max(MinTaskMaxValue, update.CurrentFolder.TotalFiles));
            return;
        }

        overallTask.Value = update.ProcessedFiles;
        folderTask.Value = update.CurrentFolder.ProcessedFiles;
    }

    private static void SetTaskProgressSafely(ProgressTask task, double newValue, double newMaxValue)
    {
        if (newValue < task.Value)
        {
            task.Value = newValue;
            task.MaxValue = newMaxValue;
            return;
        }

        task.MaxValue = newMaxValue;
        task.Value = newValue;
    }

    private static string FormatFolderDisplayName(RelativeFolderPath folder)
    {
        if (folder.IsRoot)
        {
            return RootFolderDisplayName;
        }

        var clean = SpectreConsoleUserInterface.SanitizeTerminalText(folder.Value);
        if (clean.Length <= MaxFolderDisplayLength)
        {
            return clean;
        }

        var suffixStart = SkipLowSurrogateAtStart(clean, clean.Length - (MaxFolderDisplayLength - Ellipsis.Length));
        var tail = clean[suffixStart..];
        var separatorIndex = tail.IndexOf(PrimaryDirectorySeparator);
        var trimmedTail = separatorIndex >= 0 && separatorIndex < tail.Length - 1
            ? tail[separatorIndex..]
            : tail;

        return Ellipsis + trimmedTail;
    }

    private static bool ShouldRefresh(
        MergeProgressUpdate update,
        bool folderChanged,
        Stopwatch refreshStopwatch)
    {
        if (folderChanged)
        {
            return true;
        }

        if (update.TotalFiles > 0 && update.ProcessedFiles == update.TotalFiles)
        {
            return true;
        }

        return refreshStopwatch.ElapsedMilliseconds >= RefreshIntervalMilliseconds;
    }

    private static IRenderable BuildCompositeView(IRenderable progressGrid, RenderState state)
    {
        if (!state.TryGetSnapshot(out _, out var update, out _) || update is null)
        {
            return progressGrid;
        }

        return new Rows(progressGrid, BuildStatusFooter(update));
    }

    private static IRenderable BuildStatusFooter(MergeProgressUpdate update)
    {
        var truncatedFile = TruncateFileName(update.CurrentFile.FileName);
        var escapedFile = Markup.Escape(truncatedFile);
        var errorPart = update.ErrorsOccurred > 0
            ? $"[red]Fehler: {FormatCount(update.ErrorsOccurred)}[/]"
            : "[dim]Fehler: 0[/]";

        var markup =
            $"[dim]Datei:[/] {escapedFile}  [dim]|[/]  " +
            $"[green]Verschoben: {FormatCount(update.FilesMovedDirectly)}[/]  [dim]•[/]  " +
            $"[dim]Duplikate: {FormatCount(update.IdenticalFilesSkipped)}[/]  [dim]•[/]  " +
            $"[yellow]Konflikte: {FormatCount(update.ConflictsQueued)}[/]  [dim]•[/]  " +
            errorPart;

        return new Markup(markup);
    }

    private static string TruncateFileName(string fileName)
    {
        var clean = SpectreConsoleUserInterface.SanitizeTerminalText(fileName);
        if (clean.Length <= MaxFileNameDisplayLength)
        {
            return clean;
        }

        var dotIndex = clean.LastIndexOf('.');
        var extensionLength = dotIndex > 0 && clean.Length - dotIndex <= MaxFileNameDisplayLength - ExtensionReserveChars
            ? clean.Length - dotIndex
            : 0;

        var maxSuffixLength = MaxFileNameDisplayLength - MinPrefixChars;
        var suffixLength = Math.Max(extensionLength + StemContextChars, (MaxFileNameDisplayLength - Ellipsis.Length) / DefaultSuffixDivisor);
        suffixLength = Math.Min(suffixLength, maxSuffixLength);

        var maxPrefixLength = MaxFileNameDisplayLength - Ellipsis.Length - suffixLength;
        var prefixLength = TrimHighSurrogateAtEnd(clean, maxPrefixLength);
        var suffixStart = SkipLowSurrogateAtStart(clean, clean.Length - suffixLength);

        return clean[..prefixLength] + Ellipsis + clean[suffixStart..];
    }

    private static int TrimHighSurrogateAtEnd(string text, int length) =>
        length > 0 && char.IsHighSurrogate(text[length - 1]) ? length - 1 : length;

    private static int SkipLowSurrogateAtStart(string text, int startIndex) =>
        startIndex < text.Length && char.IsLowSurrogate(text[startIndex]) ? startIndex + 1 : startIndex;

    private static string FormatEta(TimeSpan? eta) =>
        eta.HasValue ? $"ETA {FormatClock(eta.Value)}" : MissingEtaText;

    private static string FormatClock(TimeSpan duration)
    {
        var abs = duration.Duration();
        var totalHours = (int)abs.TotalHours;
        if (totalHours > 0)
        {
            return $"{totalHours:00}:{abs.Minutes:00}:{abs.Seconds:00}";
        }

        return $"{abs.Minutes:00}:{abs.Seconds:00}";
    }

    private static string FormatCount(int count) =>
        count.ToString("N0", CountCulture);

    private sealed class RenderState
    {
        private readonly object _sync = new();
        private int _overallTaskId;
        private MergeProgressUpdate? _latestUpdate;
        private long _updateTimestamp;
        private bool _isCompleted;

        public void Initialize(int overallTaskId)
        {
            lock (_sync)
            {
                _overallTaskId = overallTaskId;
            }
        }

        public bool ApplyUpdate(MergeProgressUpdate update, Action<bool> updateTasks)
        {
            lock (_sync)
            {
                var folderChanged = _latestUpdate is null ||
                                    _latestUpdate.CurrentFolder.Folder != update.CurrentFolder.Folder;

                updateTasks(folderChanged);
                _latestUpdate = update;
                _updateTimestamp = Stopwatch.GetTimestamp();
                return folderChanged;
            }
        }

        public void MarkCompleted()
        {
            lock (_sync)
            {
                _isCompleted = true;
            }
        }

        public bool TryGetSnapshot(out int overallTaskId, out MergeProgressUpdate? update, out TimeSpan liveElapsed)
        {
            lock (_sync)
            {
                overallTaskId = _overallTaskId;
                update = _latestUpdate;
                liveElapsed = ComputeLiveElapsed();
                return update is not null;
            }
        }

        private TimeSpan ComputeLiveElapsed()
        {
            if (_latestUpdate is null)
            {
                return TimeSpan.Zero;
            }

            return _isCompleted
                ? _latestUpdate.Elapsed
                : _latestUpdate.Elapsed + Stopwatch.GetElapsedTime(_updateTimestamp);
        }
    }

    private sealed class ProgressMetricsColumn : ProgressColumn
    {
        private readonly RenderState _state;

        public ProgressMetricsColumn(RenderState state)
        {
            _state = state;
        }

        protected override bool NoWrap => true;

        public override IRenderable Render(RenderOptions options, ProgressTask task, TimeSpan deltaTime)
        {
            if (!_state.TryGetSnapshot(out var overallTaskId, out var update, out _) || update is null)
            {
                return Text.Empty;
            }

            var isOverall = task.Id == overallTaskId;
            var processedFiles = isOverall ? update.ProcessedFiles : update.CurrentFolder.ProcessedFiles;
            var totalFiles = isOverall ? update.TotalFiles : update.CurrentFolder.TotalFiles;
            var processedBytes = isOverall ? update.ProcessedBytes : update.CurrentFolder.ProcessedBytes;
            var totalBytes = isOverall ? update.TotalBytes : update.CurrentFolder.TotalBytes;

            var text = $"{FormatCount(processedFiles)} / {FormatCount(totalFiles)} Dateien " +
                       $"({SpectreConsoleUserInterface.FormatBytes(processedBytes)} / {SpectreConsoleUserInterface.FormatBytes(totalBytes)})";

            return new Markup($"[grey]{text}[/]");
        }
    }

    private sealed class ProgressTimingColumn : ProgressColumn
    {
        private readonly RenderState _state;

        public ProgressTimingColumn(RenderState state)
        {
            _state = state;
        }

        protected override bool NoWrap => true;

        public override IRenderable Render(RenderOptions options, ProgressTask task, TimeSpan deltaTime)
        {
            if (!_state.TryGetSnapshot(out var overallTaskId, out var update, out var liveElapsed) || update is null)
            {
                return Text.Empty;
            }

            if (task.Id == overallTaskId)
            {
                var overallTiming = $"{FormatClock(liveElapsed)} | {FormatEta(update.EstimatedRemaining)}";
                return new Markup($"[cyan]{overallTiming}[/]");
            }

            return new Markup($"[dim]{FormatEta(update.CurrentFolder.EstimatedRemaining)}[/]");
        }
    }
}
