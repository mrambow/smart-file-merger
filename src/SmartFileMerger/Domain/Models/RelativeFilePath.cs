namespace SmartFileMerger.Domain.Models;

/// <summary>
/// Kapselt einen relativen Dateipfad und verhindert versehentliche Verwendung absoluter Pfade.
/// </summary>
public sealed record RelativeFilePath
{
    private const char PrimarySeparator = '\\';
    private const char AlternateSeparator = '/';
    private const char VolumeSeparator = ':';
    private const char ExtensionSeparator = '.';
    private const string TraversalSegment = "..";

    public string Value { get; }

    public RelativeFilePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new ArgumentException("Relativer Pfad darf nicht leer sein.", nameof(relativePath));
        }

        var cleaned = relativePath.Trim().Trim('"', '\'');
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            throw new ArgumentException("Relativer Pfad darf nicht leer sein.", nameof(relativePath));
        }

        Value = ValidateAndNormalize(cleaned, trimTraversalWhitespace: true, nameof(relativePath));
    }

    private RelativeFilePath(string normalizedValue, bool isValidated)
    {
        _ = isValidated;
        Value = normalizedValue;
    }

    public static RelativeFilePath FromScannedPath(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);

        if (relativePath.Length == 0)
        {
            throw new ArgumentException("Relativer Pfad darf nicht leer sein.", nameof(relativePath));
        }

        var normalized = ValidateAndNormalize(relativePath, trimTraversalWhitespace: false, nameof(relativePath));
        return new RelativeFilePath(normalized, isValidated: true);
    }

    public string FileName
    {
        get
        {
            var separatorIndex = Value.LastIndexOf(PrimarySeparator);
            return separatorIndex < 0 ? Value : Value[(separatorIndex + 1)..];
        }
    }

    public string Extension
    {
        get
        {
            var fileName = FileName;
            var dotIndex = fileName.LastIndexOf(ExtensionSeparator);
            return dotIndex < 0 || dotIndex == fileName.Length - 1
                ? string.Empty
                : fileName[dotIndex..];
        }
    }

    public string FileNameWithoutExtension
    {
        get
        {
            var fileName = FileName;
            var dotIndex = fileName.LastIndexOf(ExtensionSeparator);
            return dotIndex < 0 ? fileName : fileName[..dotIndex];
        }
    }

    public string DirectoryName
    {
        get
        {
            var separatorIndex = Value.LastIndexOf(PrimarySeparator);
            return separatorIndex < 0 ? string.Empty : Value[..separatorIndex];
        }
    }

    public RelativeFolderPath Folder =>
        DirectoryName.Length == 0 ? RelativeFolderPath.Root : new RelativeFolderPath(DirectoryName);

    private static string ValidateAndNormalize(string path, bool trimTraversalWhitespace, string paramName)
    {
        if (IsRootedPath(path))
        {
            throw new ArgumentException("Pfad muss relativ sein.", paramName);
        }

        if (EndsWithSeparator(path))
        {
            throw new ArgumentException("Pfad muss auf eine Datei verweisen.", paramName);
        }

        var segments = path.Split([PrimarySeparator, AlternateSeparator], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || string.IsNullOrWhiteSpace(segments[^1]))
        {
            throw new ArgumentException("Relativer Pfad darf nicht leer sein.", paramName);
        }

        if (ContainsPathTraversal(segments, trimTraversalWhitespace))
        {
            throw new ArgumentException("Path traversal ('..') is not permitted.", paramName);
        }

        return string.Join(PrimarySeparator, segments);
    }

    private static bool IsRootedPath(string path) =>
        path[0] is PrimarySeparator or AlternateSeparator ||
        path.Contains(VolumeSeparator);

    private static bool EndsWithSeparator(string path) =>
        path[^1] is PrimarySeparator or AlternateSeparator;

    private static bool ContainsPathTraversal(string[] segments, bool trimBothSides) =>
        trimBothSides
            ? segments.Any(static segment => segment.Trim() == TraversalSegment)
            : segments.Any(static segment => segment.TrimEnd() == TraversalSegment);
}
