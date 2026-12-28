namespace SmartFileMerger;

using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using SmartFileMerger.Application;
using SmartFileMerger.Application.Strategies;
using SmartFileMerger.Domain.Interfaces;
using SmartFileMerger.Domain.Models;
using SmartFileMerger.Infrastructure;
using SmartFileMerger.Presentation;

/// <summary>
/// Einstiegspunkt der Anwendung und Konfiguration des DI-Containers.
/// </summary>
public static class Program
{
    private const int SuccessExitCode = 0;
    private const int ErrorExitCode = 1;
    private const int UpdateTimeoutSeconds = 2;
    private const string UserCancelledMessage = "Vorgang durch Benutzer abgebrochen.";
    private const string UnexpectedErrorPrefix = "Ein unerwarteter Fehler ist aufgetreten: ";
    private const string FlagPrefix = "-";
    private const string DryRunLongFlag = "--dry-run";
    private const string DryRunShortFlag = "-d";
    private const string NoWaitFlag = "--no-wait";
    private const string DefaultVersionFallback = "1.0.0";

    public static async Task<int> Main(string[] args) =>
        await RunAsync(args, null);

    public static async Task<int> RunAsync(string[]? args = null, IServiceProvider? customServices = null)
    {
        if (customServices is not null)
        {
            var customUi = customServices.GetRequiredService<IUserInterface>();
            return await ExecuteWorkflowAsync(customServices, customUi, args);
        }

        using var serviceProvider = ConfigureServices();
        var ui = serviceProvider.GetRequiredService<IUserInterface>();
        return await ExecuteWorkflowAsync(serviceProvider, ui, args);
    }

    public static Task<int> RunAsync(IServiceProvider serviceProvider, IUserInterface ui, string[]? args = null) =>
        ExecuteWorkflowAsync(serviceProvider, ui, args);

    public static ServiceProvider ConfigureServices()
    {
        var services = CreateServiceCollection();
        return services.BuildServiceProvider();
    }

    public static IServiceCollection CreateServiceCollection()
    {
        var services = new ServiceCollection();

        services.AddSingleton<IFileSystemService, WindowsFileSystemService>();
        services.AddSingleton<IAppSettingsService, JsonAppSettingsService>();
        services.AddSingleton<IUserInterface, SpectreConsoleUserInterface>();
        services.AddSingleton<IUpdateCheckService, GitHubUpdateCheckService>();

        services.AddTransient<IConflictResolutionStrategy, OverwriteTargetStrategy>();
        services.AddTransient<IConflictResolutionStrategy, MoveOrRenameTargetStrategy>();
        services.AddTransient<IConflictResolutionStrategy, RenameSourceStrategy>();
        services.AddTransient<IConflictResolutionStrategy, SkipConflictStrategy>();

        services.AddSingleton<ConflictResolutionRunner>();
        services.AddSingleton<MergeOrchestrator>();

        return services;
    }

    public static async Task<int> ExecuteWorkflowAsync(
        IServiceProvider serviceProvider,
        IUserInterface ui,
        string[]? args = null)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(ui);

        var hasCliConfig = TryParseCommandLineArguments(args, out var cliConfig);
        var shouldWaitForExit = !HasNoWaitFlag(args) && !hasCliConfig;

        try
        {
            ui.ShowHeader();
            await ShowUpdateNoticeIfAvailableAsync(serviceProvider, ui);

            var configuration = ResolveConfiguration(serviceProvider, hasCliConfig, cliConfig, ui);
            return await ExecuteMergeWorkflowAsync(serviceProvider, ui, configuration);
        }
        catch (Exception ex)
        {
            ui.ShowError($"{UnexpectedErrorPrefix}{ex.Message}");
            return ErrorExitCode;
        }
        finally
        {
            WaitForExitIfRequired(ui, shouldWaitForExit);
        }
    }

    private static async Task ShowUpdateNoticeIfAvailableAsync(IServiceProvider serviceProvider, IUserInterface ui)
    {
        var updateChecker = serviceProvider.GetService<IUpdateCheckService>();
        if (updateChecker is null)
        {
            return;
        }

        (bool hasUpdate, string latestVersion, string releaseUrl) checkResult;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(UpdateTimeoutSeconds));
            checkResult = await updateChecker.CheckForUpdateAsync(GetCurrentVersion(), cts.Token);
        }
        catch
        {
            // Update-Prüfung ist Best-Effort und blockiert den Hauptablauf niemals
            return;
        }

        if (!checkResult.hasUpdate)
        {
            return;
        }

        ui.ShowUpdateNotice(checkResult.latestVersion, checkResult.releaseUrl);
    }

    private static async Task<int> ExecuteMergeWorkflowAsync(
        IServiceProvider serviceProvider,
        IUserInterface ui,
        (DirectoryRoot Source, DirectoryRoot Target, bool IsDryRun) configuration)
    {
        var orchestrator = serviceProvider.GetRequiredService<MergeOrchestrator>();
        var (source, target, isDryRun) = configuration;

        if (!ui.ConfirmMerge(source, target, isDryRun))
        {
            ui.ShowInfo(UserCancelledMessage);
            return SuccessExitCode;
        }

        var summary = await orchestrator.ExecuteAsync(source, target, isDryRun);
        SaveLastDirectoriesSafely(serviceProvider, source, target, isDryRun);
        ui.DisplayMergeSummary(summary);

        return summary.ErrorsOccurred > 0 ? ErrorExitCode : SuccessExitCode;
    }

    private static void SaveLastDirectoriesSafely(
        IServiceProvider serviceProvider,
        DirectoryRoot source,
        DirectoryRoot target,
        bool isDryRun)
    {
        if (isDryRun)
        {
            return;
        }

        var settingsService = serviceProvider.GetService<IAppSettingsService>();
        if (settingsService is null)
        {
            return;
        }

        try
        {
            settingsService.Save(AppSettings.Empty.WithDirectories(source, target));
        }
        catch
        {
            // Persistenzfehler dürfen den Merge-Vorgang niemals abbrechen
        }
    }

    private static void WaitForExitIfRequired(IUserInterface ui, bool shouldWaitForExit)
    {
        if (!shouldWaitForExit)
        {
            return;
        }

        ui.WaitForExitConfirmation();
    }

    private static (DirectoryRoot Source, DirectoryRoot Target, bool IsDryRun) ResolveConfiguration(
        IServiceProvider serviceProvider,
        bool hasCliConfig,
        (DirectoryRoot Source, DirectoryRoot Target, bool IsDryRun) cliConfig,
        IUserInterface ui)
    {
        if (hasCliConfig)
        {
            return cliConfig;
        }

        var settingsService = serviceProvider.GetService<IAppSettingsService>();
        if (settingsService is null)
        {
            return ui.PromptConfiguration();
        }

        var settings = LoadSettingsSafely(settingsService);
        return ui.PromptConfiguration(settings);
    }

    private static AppSettings LoadSettingsSafely(IAppSettingsService settingsService)
    {
        try
        {
            return settingsService.Load();
        }
        catch
        {
            return AppSettings.Empty;
        }
    }

    private static bool TryParseCommandLineArguments(
        string[]? args,
        out (DirectoryRoot Source, DirectoryRoot Target, bool IsDryRun) config)
    {
        config = default;

        if (args is null || args.Length < 2)
        {
            return false;
        }

        var nonFlagArgs = args.Where(arg => !IsFlag(arg)).ToList();
        if (nonFlagArgs.Count < 2)
        {
            return false;
        }

        var isDryRun = args.Any(IsDryRunFlag);

        return TryCreateDirectoryRoots(nonFlagArgs[0], nonFlagArgs[1], isDryRun, out config);
    }

    private static bool HasNoWaitFlag(string[]? args) =>
        args is not null && args.Any(IsNoWaitFlag);

    private static bool IsFlag(string arg) =>
        !string.IsNullOrEmpty(arg) && arg.StartsWith(FlagPrefix, StringComparison.Ordinal);

    private static bool IsDryRunFlag(string arg) =>
        string.Equals(arg, DryRunLongFlag, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(arg, DryRunShortFlag, StringComparison.OrdinalIgnoreCase);

    private static bool IsNoWaitFlag(string arg) =>
        string.Equals(arg, NoWaitFlag, StringComparison.OrdinalIgnoreCase);

    private static bool TryCreateDirectoryRoots(
        string sourcePath,
        string targetPath,
        bool isDryRun,
        out (DirectoryRoot Source, DirectoryRoot Target, bool IsDryRun) config)
    {
        try
        {
            var source = new DirectoryRoot(sourcePath);
            var target = new DirectoryRoot(targetPath);
            config = (source, target, isDryRun);
            return true;
        }
        catch
        {
            config = default;
            return false;
        }
    }

    private static string GetCurrentVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informationalVersion))
        {
            return informationalVersion.Split('+')[0];
        }

        var assemblyVersion = assembly.GetName().Version;
        if (assemblyVersion is not null)
        {
            return $"{assemblyVersion.Major}.{assemblyVersion.Minor}.{assemblyVersion.Build}";
        }

        return DefaultVersionFallback;
    }
}
