namespace SmartFileMerger.Domain.Interfaces;

using SmartFileMerger.Domain.Models;

/// <summary>
/// Port zum Laden und Speichern der lokalen Benutzereinstellungen.
/// </summary>
public interface IAppSettingsService
{
    AppSettings Load();

    void Save(AppSettings settings);
}
