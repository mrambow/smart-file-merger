namespace SmartFileMerger.Presentation;

using System.Globalization;
using Spectre.Console;
using SmartFileMerger.Domain.Interfaces;
using SmartFileMerger.Domain.Models;
using SmartFileMerger.Infrastructure;

/// <summary>
/// Spectre.Console-basierte Implementierung der Benutzeroberfläche für das interaktive Terminal.
/// </summary>
public sealed class SpectreConsoleUserInterface : IUserInterface
{
    private const string AppTitle = "SmartFileMerger";
    private const string AppSubtitle = "[dim]Intelligenter Verzeichnis-Merger mit interaktiver Konfliktauflösung[/]\n";
    private const string ModeNormal = "Normal (Dateien verschieben)";
    private const string ModeSimulation = "Simulation (--dry-run, keine Änderungen)";
    private const double TimestampIdenticalToleranceSeconds = 2.0;
    private const string WingetUpgradeCommand = "winget upgrade Circularis.SmartFileMerger";
    private const char DoubleQuote = '"';
    private const char SingleQuote = '\'';
    private const char ReplacementChar = '\uFFFD';
    private const string ExitConfirmationPrompt = "\n[dim]Drücke eine beliebige Taste zum Beenden …[/]";
    private const string SourcePromptLabel = "Quellverzeichnis (Source):";
    private const string TargetPromptLabel = "Zielverzeichnis (Target):";
    private const string PromptStyleCyan = "cyan";
    private const string SourceMissingErrorMarkup = "[red]Quellverzeichnis existiert nicht.[/]";

    private readonly IAnsiConsole _console;
    private readonly IFileSystemService _fileSystemService;
    private readonly bool _usesSystemConsole;

    public SpectreConsoleUserInterface(
        IAnsiConsole? console = null,
        IFileSystemService? fileSystemService = null)
    {
        _usesSystemConsole = console is null;
        _console = console ?? AnsiConsole.Console;
        _fileSystemService = fileSystemService ?? new WindowsFileSystemService();
    }

    public void ShowHeader()
    {
        _console.Write(new FigletText(AppTitle).Color(Color.Cyan1));
        _console.MarkupLine(AppSubtitle);
    }

    public void ShowUpdateNotice(string latestVersion, string releaseUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(latestVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(releaseUrl);

        var escapedVersion = EscapeForMarkup(latestVersion);
        var escapedUrl = EscapeForMarkup(releaseUrl);
        var content = $"[yellow]Eine neuere Version ({escapedVersion}) ist verfügbar![/]\n" +
                      $"Aktualisieren mit: [cyan]{WingetUpgradeCommand}[/]\n" +
                      $"oder Download unter: [link={escapedUrl}]{escapedUrl}[/]";

        var panel = new Panel(content)
        {
            Header = new PanelHeader("[yellow]Update verfügbar[/]"),
            Border = BoxBorder.Rounded,
            BorderStyle = new Style(Color.Yellow)
        };

        _console.Write(panel);
    }

    public (DirectoryRoot Source, DirectoryRoot Target, bool IsDryRun) PromptConfiguration(AppSettings? defaultSettings = null)
    {
        var settings = defaultSettings ?? AppSettings.Empty;
        var suggestedSource = settings.GetSuggestedSource(SafeDirectoryExists);
        var source = PromptSourceDirectory(suggestedSource);
        var suggestedTarget = settings.GetSuggestedTarget(source, SafeDirectoryExists);
        var target = PromptTargetDirectory(source, suggestedTarget);
        var isDryRun = PromptExecutionMode();

        return (source, target, isDryRun);
    }

    public bool ConfirmMerge(DirectoryRoot source, DirectoryRoot target, bool isDryRun)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("[bold]Parameter[/]")
            .AddColumn("[bold]Wert[/]");

        table.AddRow("Quelle", $"[cyan]{EscapeForMarkup(source.FullPath)}[/]");
        table.AddRow("Ziel", $"[cyan]{EscapeForMarkup(target.FullPath)}[/]");
        table.AddRow("Modus", isDryRun ? "[yellow]Simulation (Dry-Run)[/]" : "[green]Normal[/]");

        _console.Write(table);

        return _console.Confirm("Möchtest du den Vorgang jetzt starten?", defaultValue: false);
    }

    public void RunWithStatus(string statusMessage, Action work)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(statusMessage);
        ArgumentNullException.ThrowIfNull(work);

        _console.Status()
            .Spinner(Spinner.Known.Dots)
            .Start(EscapeForMarkup(statusMessage), _ => work());
    }

    public void RunWithProgress(Action<Action<MergeProgressUpdate>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        MergeProgressRenderer.Run(_console, work);
    }

    public IConflictResolutionStrategy PromptForConflictResolution(
        FileConflict conflict,
        int currentIndex,
        int totalConflicts,
        IReadOnlyList<IConflictResolutionStrategy> availableStrategies)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        ArgumentNullException.ThrowIfNull(availableStrategies);

        var diffTable = BuildConflictDiffTable(conflict);
        var panelHeader = $"[yellow]Konflikt {currentIndex} von {totalConflicts}:[/] [bold]{EscapeForMarkup(conflict.RelativePath.Value)}[/]";

        var panel = new Panel(diffTable)
        {
            Header = new PanelHeader(panelHeader),
            Border = BoxBorder.Rounded
        };

        _console.Write(panel);

        var selectionPrompt = new SelectionPrompt<IConflictResolutionStrategy>()
            .Title("Aktion zur Konfliktauflösung wählen:")
            .UseConverter(strategy => strategy.DisplayName)
            .AddChoices(availableStrategies);

        return _console.Prompt(selectionPrompt);
    }

    public string PromptForNewFileName(string defaultFileName, string promptMessage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultFileName);

        var message = string.IsNullOrWhiteSpace(promptMessage) ? "Neuer Dateiname:" : promptMessage;
        var promptTitle = $"{EscapeForMarkup(message)} [grey]({EscapeForMarkup(defaultFileName)})[/]";
        var prompt = new TextPrompt<string>(promptTitle)
            .DefaultValue(defaultFileName)
            .HideDefaultValue()
            .WithConverter(SanitizeTerminalText)
            .AllowEmpty();

        var result = _console.Prompt(prompt);
        if (string.IsNullOrWhiteSpace(result) || string.Equals(result, defaultFileName, StringComparison.Ordinal))
        {
            return defaultFileName;
        }

        return result.Trim();
    }

    public string PromptForCustomTargetFilePath(string defaultFullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultFullPath);

        var promptTitle = $"Neuer Zielpfad: [grey]({EscapeForMarkup(defaultFullPath)})[/]";
        var prompt = new TextPrompt<string>(promptTitle)
            .DefaultValue(defaultFullPath)
            .HideDefaultValue()
            .WithConverter(SanitizeTerminalText)
            .AllowEmpty();

        var result = _console.Prompt(prompt);
        if (string.IsNullOrWhiteSpace(result) || string.Equals(result, defaultFullPath, StringComparison.Ordinal))
        {
            return defaultFullPath;
        }

        return CleanPath(result);
    }

    public void ShowInfo(string message)
    {
        _console.MarkupLine($"[blue][[INFO]][/] {EscapeForMarkup(message)}");
    }

    public void ShowWarning(string message)
    {
        _console.MarkupLine($"[yellow][[WARN]][/] {EscapeForMarkup(message)}");
    }

    public void ShowError(string message)
    {
        _console.MarkupLine($"[red][[ERROR]][/] {EscapeForMarkup(message)}");
    }

    public void DisplayMergeSummary(MergeSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Metrik")
            .AddColumn(new TableColumn("Wert").RightAligned());

        AddSummaryRows(table, summary);

        var panelTitle = summary.IsDryRun ? "[yellow]Zusammenfassung (Simulation)[/]" : "[green]Zusammenfassung[/]";
        var borderStyle = summary.ErrorsOccurred > 0
            ? new Style(Color.Red)
            : summary.IsDryRun
                ? new Style(Color.Yellow)
                : new Style(Color.Green);

        var panel = new Panel(table)
        {
            Header = new PanelHeader(panelTitle),
            Border = BoxBorder.Rounded,
            BorderStyle = borderStyle
        };

        _console.Write(panel);
    }

    public void WaitForExitConfirmation()
    {
        if (!CanWaitForExitConfirmation())
        {
            return;
        }

        _console.MarkupLine(ExitConfirmationPrompt);
        _console.Input.ReadKey(intercept: true);
    }

    private bool CanWaitForExitConfirmation() =>
        _console.Profile.Capabilities.Interactive &&
        (!_usesSystemConsole || !Console.IsInputRedirected);

    #region Private Helpers - Prompts

    private DirectoryRoot PromptSourceDirectory(DirectoryRoot? defaultSource)
    {
        var currentDefault = defaultSource;
        while (true)
        {
            var selected = PromptAndValidateSourcePath(currentDefault);
            if (SafeDirectoryExists(selected))
            {
                return selected;
            }

            _console.MarkupLine(SourceMissingErrorMarkup);
            currentDefault = null;
        }
    }

    private DirectoryRoot PromptAndValidateSourcePath(DirectoryRoot? defaultSource)
    {
        var prompt = CreateDirectoryPrompt(SourcePromptLabel, defaultSource, ValidateSourcePath);
        var path = _console.Prompt(prompt);
        return ResolvePromptedDirectory(path, defaultSource);
    }

    private ValidationResult ValidateSourcePath(string? input)
    {
        var cleaned = CleanPath(input);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return ValidationResult.Error("[red]Quellpfad darf nicht leer sein.[/]");
        }

        try
        {
            var root = new DirectoryRoot(cleaned);
            if (!_fileSystemService.DirectoryExists(root.FullPath))
            {
                return ValidationResult.Error(SourceMissingErrorMarkup);
            }
        }
        catch (Exception ex)
        {
            return ValidationResult.Error($"[red]{EscapeForMarkup(ex.Message)}[/]");
        }

        return ValidationResult.Success();
    }

    private DirectoryRoot PromptTargetDirectory(DirectoryRoot source, DirectoryRoot? defaultTarget)
    {
        var currentDefault = defaultTarget;
        while (true)
        {
            var targetRoot = PromptAndValidateTargetPath(source, currentDefault);
            if (EnsureTargetDirectoryExists(targetRoot))
            {
                return targetRoot;
            }

            currentDefault = null;
            _console.MarkupLine("[yellow]Bitte gib ein anderes Zielverzeichnis an.[/]");
        }
    }

    private DirectoryRoot PromptAndValidateTargetPath(DirectoryRoot source, DirectoryRoot? defaultTarget)
    {
        var prompt = CreateDirectoryPrompt(
            TargetPromptLabel,
            defaultTarget,
            input => ValidateTargetPath(input, source));

        var path = _console.Prompt(prompt);
        return ResolvePromptedDirectory(path, defaultTarget);
    }

    private bool SafeDirectoryExists(DirectoryRoot directory)
    {
        try
        {
            return _fileSystemService.DirectoryExists(directory.FullPath);
        }
        catch
        {
            return false;
        }
    }

    private static TextPrompt<string> CreateDirectoryPrompt(
        string label,
        DirectoryRoot? defaultDirectory,
        Func<string, ValidationResult> validator)
    {
        if (defaultDirectory is null)
        {
            return new TextPrompt<string>(label)
                .PromptStyle(PromptStyleCyan)
                .Validate(validator);
        }

        var promptTitle = $"{label} [grey]({EscapeForMarkup(defaultDirectory.FullPath)})[/]";
        return new TextPrompt<string>(promptTitle)
            .PromptStyle(PromptStyleCyan)
            .DefaultValue(defaultDirectory.FullPath)
            .HideDefaultValue()
            .WithConverter(SanitizeTerminalText)
            .Validate(validator);
    }

    private static DirectoryRoot ResolvePromptedDirectory(string promptedPath, DirectoryRoot? defaultDirectory)
    {
        if (defaultDirectory is not null &&
            string.Equals(promptedPath, defaultDirectory.FullPath, StringComparison.Ordinal))
        {
            return defaultDirectory;
        }

        return new DirectoryRoot(CleanPath(promptedPath));
    }

    private static ValidationResult ValidateTargetPath(string? input, DirectoryRoot source)
    {
        var cleaned = CleanPath(input);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return ValidationResult.Error("[red]Zielpfad darf nicht leer sein.[/]");
        }

        try
        {
            var target = new DirectoryRoot(cleaned);
            if (string.Equals(target.FullPath, source.FullPath, StringComparison.OrdinalIgnoreCase))
            {
                return ValidationResult.Error("[red]Zielverzeichnis darf nicht mit dem Quellverzeichnis identisch sein.[/]");
            }

            if (target.IsSubdirectoryOf(source))
            {
                return ValidationResult.Error("[red]Zielverzeichnis darf kein Unterverzeichnis der Quelle sein.[/]");
            }
        }
        catch (Exception ex)
        {
            return ValidationResult.Error($"[red]{EscapeForMarkup(ex.Message)}[/]");
        }

        return ValidationResult.Success();
    }

    private bool EnsureTargetDirectoryExists(DirectoryRoot target)
    {
        if (_fileSystemService.DirectoryExists(target.FullPath))
        {
            return true;
        }

        var confirmed = _console.Confirm(
            $"Zielverzeichnis '[cyan]{EscapeForMarkup(target.FullPath)}[/]' existiert nicht. Soll es erstellt werden?",
            defaultValue: true);

        if (confirmed)
        {
            _fileSystemService.CreateDirectory(target.FullPath);
            return true;
        }

        return false;
    }

    private bool PromptExecutionMode()
    {
        var selectionPrompt = new SelectionPrompt<string>()
            .Title("Ausführungsmodus wählen:")
            .AddChoices(ModeNormal, ModeSimulation);

        var choice = _console.Prompt(selectionPrompt);
        return string.Equals(choice, ModeSimulation, StringComparison.Ordinal);
    }

    private static string CleanPath(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var trimmed = input.Trim();
        return HasMatchingEnclosingQuotes(trimmed) ? trimmed[1..^1] : trimmed;
    }

    private static bool HasMatchingEnclosingQuotes(string value) =>
        value.Length >= 2 &&
        ((value[0] == DoubleQuote && value[^1] == DoubleQuote) ||
         (value[0] == SingleQuote && value[^1] == SingleQuote));

    #endregion

    #region Private Helpers - Conflict Diff Table

    private static Table BuildConflictDiffTable(FileConflict conflict)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Eigenschaft")
            .AddColumn("Quelle (A)")
            .AddColumn("Ziel (B)")
            .AddColumn("Differenz");

        AddSizeRow(table, conflict);
        AddTimestampRow(table, conflict);

        return table;
    }

    private static void AddSizeRow(Table table, FileConflict conflict)
    {
        var sourceBytes = conflict.SourceFile.SizeInBytes;
        var targetBytes = conflict.TargetFile.SizeInBytes;
        var diff = conflict.SizeDifferenceInBytes;

        string sourceCol;
        string targetCol;
        string diffCol;

        if (diff == 0)
        {
            sourceCol = FormatBytes(sourceBytes);
            targetCol = FormatBytes(targetBytes);
            diffCol = "[dim]Identisch[/]";
        }
        else if (diff > 0)
        {
            sourceCol = $"[green]{FormatBytes(sourceBytes)}[/]";
            targetCol = $"[grey]{FormatBytes(targetBytes)}[/]";
            diffCol = $"[green]+{FormatBytes(diff)} (Quelle größer)[/]";
        }
        else
        {
            sourceCol = $"[grey]{FormatBytes(sourceBytes)}[/]";
            targetCol = $"[green]{FormatBytes(targetBytes)}[/]";
            diffCol = $"[grey]-{FormatBytes(Math.Abs(diff))} (Ziel größer)[/]";
        }

        table.AddRow("Dateigröße", sourceCol, targetCol, diffCol);
    }

    private static void AddTimestampRow(Table table, FileConflict conflict)
    {
        var sourceTime = conflict.SourceFile.LastWriteAtUtc.ToLocalTime();
        var targetTime = conflict.TargetFile.LastWriteAtUtc.ToLocalTime();
        var ageDiff = conflict.AgeDifference;

        string sourceCol;
        string targetCol;
        string diffCol;

        if (Math.Abs(ageDiff.TotalSeconds) < TimestampIdenticalToleranceSeconds)
        {
            sourceCol = sourceTime.ToString("yyyy-MM-dd HH:mm:ss");
            targetCol = targetTime.ToString("yyyy-MM-dd HH:mm:ss");
            diffCol = "[dim]Identisch[/]";
        }
        else if (ageDiff > TimeSpan.Zero)
        {
            sourceCol = $"[green]{sourceTime:yyyy-MM-dd HH:mm:ss}[/]";
            targetCol = $"[grey]{targetTime:yyyy-MM-dd HH:mm:ss}[/]";
            diffCol = $"[green]Quelle neuer (+{FormatTimeSpan(ageDiff)})[/]";
        }
        else
        {
            sourceCol = $"[grey]{sourceTime:yyyy-MM-dd HH:mm:ss}[/]";
            targetCol = $"[green]{targetTime:yyyy-MM-dd HH:mm:ss}[/]";
            diffCol = $"[grey]Ziel neuer (+{FormatTimeSpan(-ageDiff)})[/]";
        }

        table.AddRow("Änderungsdatum", sourceCol, targetCol, diffCol);
    }

    internal static string SanitizeTerminalText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var firstUnsafeIndex = FindFirstUnsafeCharIndex(text);
        if (firstUnsafeIndex < 0)
        {
            return text;
        }

        var buffer = text.ToCharArray();
        for (var i = firstUnsafeIndex; i < buffer.Length; i++)
        {
            if (IsUnsafeTerminalChar(buffer[i]))
            {
                buffer[i] = ReplacementChar;
            }
        }

        return new string(buffer);
    }

    internal static string EscapeForMarkup(string? text) =>
        Markup.Escape(SanitizeTerminalText(text));

    private static int FindFirstUnsafeCharIndex(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (IsUnsafeTerminalChar(text[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool IsUnsafeTerminalChar(char c) =>
        char.IsControl(c) ||
        c is '\u200E' or '\u200F' ||
        (c >= '\u202A' && c <= '\u202E') ||
        (c >= '\u2066' && c <= '\u2069');

    internal static string FormatBytes(long bytes)
    {
        string[] suffixes = ["B", "KB", "MB", "GB", "TB"];
        if (bytes == 0)
        {
            return "0 B";
        }

        var absBytes = Math.Abs(bytes);
        var place = Convert.ToInt32(Math.Floor(Math.Log(absBytes, 1024)));
        if (place >= suffixes.Length)
        {
            place = suffixes.Length - 1;
        }

        var num = Math.Round(absBytes / Math.Pow(1024, place), 1);
        var sign = bytes < 0 ? "-" : string.Empty;
        var formatted = num.ToString("0.#", CultureInfo.InvariantCulture);
        return $"{sign}{formatted} {suffixes[place]}";
    }

    private static string FormatTimeSpan(TimeSpan timeSpan)
    {
        var abs = timeSpan.Duration();
        if (abs.TotalDays >= 1)
        {
            return $"{(int)abs.TotalDays}d {abs.Hours}h";
        }

        if (abs.TotalHours >= 1)
        {
            return $"{(int)abs.TotalHours}h {abs.Minutes}m";
        }

        if (abs.TotalMinutes >= 1)
        {
            return $"{(int)abs.TotalMinutes}m {abs.Seconds}s";
        }

        return $"{(int)abs.TotalSeconds}s";
    }

    #endregion

    #region Private Helpers - Summary

    private static void AddSummaryRows(Table table, MergeSummary summary)
    {
        var modeValue = summary.IsDryRun ? "[yellow]Simulation (--dry-run)[/]" : "[green]Normal[/]";
        table.AddRow("Modus", modeValue);
        table.AddRow("Gescannte Dateien", summary.TotalFilesScanned.ToString());
        table.AddRow("Direkt verschoben", $"[green]{summary.FilesMovedDirectly}[/]");
        table.AddRow("Identische Duplikate (übersprungen)", $"[dim]{summary.IdenticalFilesSkipped}[/]");
        table.AddRow("Konflikte gelöst", $"[green]{summary.ConflictsResolved}[/]");

        var conflictsSkippedValue = summary.ConflictsSkipped > 0 ? $"[yellow]{summary.ConflictsSkipped}[/]" : "0";
        table.AddRow("Konflikte übersprungen", conflictsSkippedValue);

        var errorsValue = summary.ErrorsOccurred > 0 ? $"[red]{summary.ErrorsOccurred}[/]" : "[green]0[/]";
        table.AddRow("Fehler aufgetreten", errorsValue);

        var durationText = summary.ElapsedDuration.TotalSeconds.ToString("F2", CultureInfo.InvariantCulture) + " s";
        table.AddRow("Dauer", durationText);
    }

    #endregion
}
