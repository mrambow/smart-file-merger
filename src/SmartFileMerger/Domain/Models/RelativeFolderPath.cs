namespace SmartFileMerger.Domain.Models;

/// <summary>
/// Kapselt einen normalisierten relativen Ordnerpfad (leer für das Stammverzeichnis)
/// inklusive Schutz vor Rooted-Pfaden und Path Traversal.
/// </summary>
public sealed record RelativeFolderPath : IComparable<RelativeFolderPath>
{
    private const char PrimarySeparator = '\\';
    private const char AlternateSeparator = '/';
    private const char VolumeSeparator = ':';
    private const string TraversalSegment = "..";

    public static RelativeFolderPath Root { get; } = new(string.Empty);

    public string Value { get; }

    public bool IsRoot => Value.Length == 0;

    public RelativeFolderPath(string relativeFolderPath)
    {
        ArgumentNullException.ThrowIfNull(relativeFolderPath);

        if (relativeFolderPath.Length == 0)
        {
            Value = string.Empty;
            return;
        }

        if (IsRootedPath(relativeFolderPath))
        {
            throw new ArgumentException("Ordnerpfad muss relativ sein.", nameof(relativeFolderPath));
        }

        var segments = relativeFolderPath.Split([PrimarySeparator, AlternateSeparator], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Any(static segment => segment.TrimEnd() == TraversalSegment))
        {
            throw new ArgumentException("Path traversal ('..') is not permitted.", nameof(relativeFolderPath));
        }

        Value = string.Join(PrimarySeparator, segments);
    }

    public bool Equals(RelativeFolderPath? other) =>
        other is not null && string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() =>
        StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    public int CompareTo(RelativeFolderPath? other) =>
        other is null ? 1 : StringComparer.OrdinalIgnoreCase.Compare(Value, other.Value);

    public override string ToString() => Value;

    public RelativeFilePath CombineWith(RelativeFilePath relativeFilePath)
    {
        ArgumentNullException.ThrowIfNull(relativeFilePath);

        return IsRoot
            ? relativeFilePath
            : RelativeFilePath.FromScannedPath($"{Value}{PrimarySeparator}{relativeFilePath.Value}");
    }

    private static bool IsRootedPath(string path) =>
        path[0] is PrimarySeparator or AlternateSeparator ||
        path.Contains(VolumeSeparator);
}
