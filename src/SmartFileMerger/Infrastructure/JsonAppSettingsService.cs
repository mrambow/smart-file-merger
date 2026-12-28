namespace SmartFileMerger.Infrastructure;

using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using SmartFileMerger.Domain.Interfaces;
using SmartFileMerger.Domain.Models;

/// <summary>
/// Fehlertolerante JSON-Implementierung von <see cref="IAppSettingsService"/> über <see cref="IFileSystemService"/>.
/// </summary>
public sealed class JsonAppSettingsService : IAppSettingsService
{
    private const string AppDirectoryName = "SmartFileMerger";
    private const string ConfigFileName = "config.json";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly IFileSystemService _fileSystem;
    private readonly string _configFilePath;

    public JsonAppSettingsService(IFileSystemService fileSystem, string? configFilePath = null)
    {
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _configFilePath = configFilePath ?? ResolveDefaultConfigFilePath();
    }

    public AppSettings Load()
    {
        if (string.IsNullOrWhiteSpace(_configFilePath))
        {
            return AppSettings.Empty;
        }

        return LoadFromFile();
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (string.IsNullOrWhiteSpace(_configFilePath))
        {
            return;
        }

        WriteSettingsToFile(settings);
    }

    private AppSettings LoadFromFile()
    {
        try
        {
            if (!_fileSystem.FileExists(_configFilePath))
            {
                return AppSettings.Empty;
            }

            var json = _fileSystem.ReadAllText(_configFilePath);
            return DeserializeSettings(json);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return AppSettings.Empty;
        }
    }

    private void WriteSettingsToFile(AppSettings settings)
    {
        try
        {
            var dto = new AppSettingsDto(
                settings.LastSourceDirectory?.FullPath,
                settings.LastTargetDirectory?.FullPath);
            var json = JsonSerializer.Serialize(dto, SerializerOptions);
            _fileSystem.WriteAllText(_configFilePath, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Persistenz ist Best-Effort und darf den Merge-Workflow niemals abbrechen.
        }
    }

    private static AppSettings DeserializeSettings(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return AppSettings.Empty;
        }

        var dto = JsonSerializer.Deserialize<AppSettingsDto>(json, SerializerOptions);
        if (dto is null)
        {
            return AppSettings.Empty;
        }

        return new AppSettings(
            TryCreateDirectoryRoot(dto.LastSourceDirectory),
            TryCreateDirectoryRoot(dto.LastTargetDirectory));
    }

    private static DirectoryRoot? TryCreateDirectoryRoot(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return null;
        }

        try
        {
            return new DirectoryRoot(rawPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static string ResolveDefaultConfigFilePath()
    {
        var baseDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(baseDirectory))
        {
            baseDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }

        if (string.IsNullOrWhiteSpace(baseDirectory))
        {
            return string.Empty;
        }

        return Path.Combine(baseDirectory, AppDirectoryName, ConfigFileName);
    }

    private sealed record AppSettingsDto(
        [property: JsonPropertyName("lastSourceDirectory")] string? LastSourceDirectory,
        [property: JsonPropertyName("lastTargetDirectory")] string? LastTargetDirectory);
}
