namespace SmartFileMerger.Domain.Models;

/// <summary>
/// Speichert die zuletzt verwendeten Quell- und Zielverzeichnisse für interaktive Vorschläge.
/// </summary>
public sealed record AppSettings(
    DirectoryRoot? LastSourceDirectory = null,
    DirectoryRoot? LastTargetDirectory = null)
{
    private const string IdenticalDirectoriesMessage = "Quell- und Zielverzeichnis dürfen nicht identisch sein.";
    private const string TargetSubdirectoryMessage = "Zielverzeichnis darf kein Unterordner des Quellverzeichnisses sein.";

    public static AppSettings Empty { get; } = new();

    public DirectoryRoot? GetSuggestedSource(Func<DirectoryRoot, bool> directoryExists)
    {
        ArgumentNullException.ThrowIfNull(directoryExists);

        if (LastSourceDirectory is null)
        {
            return null;
        }

        return directoryExists(LastSourceDirectory) ? LastSourceDirectory : null;
    }

    public DirectoryRoot? GetSuggestedTarget(
        DirectoryRoot selectedSource,
        Func<DirectoryRoot, bool> directoryExists)
    {
        ArgumentNullException.ThrowIfNull(selectedSource);
        ArgumentNullException.ThrowIfNull(directoryExists);

        if (LastTargetDirectory is null)
        {
            return null;
        }

        if (AreSameDirectory(selectedSource, LastTargetDirectory) ||
            LastTargetDirectory.IsSubdirectoryOf(selectedSource))
        {
            return null;
        }

        return directoryExists(LastTargetDirectory) ? LastTargetDirectory : null;
    }

    public AppSettings WithDirectories(DirectoryRoot source, DirectoryRoot target)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);

        if (AreSameDirectory(source, target))
        {
            throw new ArgumentException(IdenticalDirectoriesMessage, nameof(target));
        }

        if (target.IsSubdirectoryOf(source))
        {
            throw new ArgumentException(TargetSubdirectoryMessage, nameof(target));
        }

        return new AppSettings(source, target);
    }

    private static bool AreSameDirectory(DirectoryRoot first, DirectoryRoot second) =>
        string.Equals(first.FullPath, second.FullPath, StringComparison.OrdinalIgnoreCase);
}
