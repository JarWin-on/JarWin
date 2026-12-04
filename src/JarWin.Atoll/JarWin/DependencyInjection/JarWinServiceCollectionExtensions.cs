using JarWin.Configuration;
using JarWin.Logging;
using JarWin.Navigation;
using JarWin.Platform;
using JarWin.Platform.Diagnostics;
using JarWin.Platform.SystemStateBackup;
using JarWin.Theming;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace JarWin.DependencyInjection;

public static class JarWinServiceCollectionExtensions
{
    /// <summary>Registers the migrated JarWin Core foundation without replacing Atoll's existing services.</summary>
    public static IServiceCollection AddJarWinFoundation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var logger = SerilogConfiguration.CreateLogger();
        services.AddLogging(builder => builder.AddSerilog(logger, dispose: true));
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<IWindowsEnvironment, WindowsEnvironmentService>();
        services.AddSingleton<FileSystemDiagnostics>();
        services.AddSingleton<IWindowsDiagnostics, WindowsDiagnosticsService>();
        services.AddSingleton<ISystemStateBackupService, SystemStateBackupService>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<ThemeService>();
        return services;
    }
}
