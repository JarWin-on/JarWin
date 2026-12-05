using JarWin.Configuration;
using JarWin.Logging;
using JarWin.Navigation;
using JarWin.Platform;
using JarWin.Platform.Diagnostics;
using JarWin.Platform.SystemStateBackup;
using JarWin.Theming;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;

namespace JarWin.DependencyInjection;

public static class JarWinCoreServiceCollectionExtensions
{
    public static IServiceCollection AddJarWinCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddSerilog(SerilogConfiguration.CreateLogger(), dispose: true);
        });

        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IWindowsEnvironment, WindowsEnvironmentService>();
        services.AddSingleton<FileSystemDiagnostics>();
        services.AddSingleton<IWindowsDiagnostics, WindowsDiagnosticsService>();
        services.AddSingleton<ISystemStateBackupService, SystemStateBackupService>();
        services.AddSingleton<ThemeService>();

        return services;
    }
}
