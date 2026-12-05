
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace JarWin.Platform.Diagnostics;

public sealed class WindowsDiagnosticsService : IWindowsDiagnostics
{
    private readonly IWindowsEnvironment _windowsEnvironment;
    private readonly FileSystemDiagnostics _fileSystemDiagnostics;
    private readonly ILogger<WindowsDiagnosticsService> _logger;

    public WindowsDiagnosticsService(
        IWindowsEnvironment windowsEnvironment,
        FileSystemDiagnostics fileSystemDiagnostics,
        ILogger<WindowsDiagnosticsService> logger)
    {
        _windowsEnvironment = windowsEnvironment;
        _fileSystemDiagnostics = fileSystemDiagnostics;
        _logger = logger;
    }

    public async Task<IReadOnlyList<WindowsDiagnosticResult>> RunDiagnosticsAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var results = new List<WindowsDiagnosticResult>();

        if (!OperatingSystem.IsWindows())
        {
            results.Add(new WindowsDiagnosticResult(
                "Операционная система",
                false,
                "Обнаружена неподдерживаемая операционная система."));

            return results;
        }

        var environment = _windowsEnvironment.GetEnvironmentInfo();

        results.Add(new WindowsDiagnosticResult(
            "Операционная система",
            true,
            "Windows обнаружена.",
            $"Версия: {environment.Version}; сборка: {environment.BuildNumber}"));

        bool architectureSupported =
            environment.Architecture == Architecture.X64 ||
            environment.Architecture == Architecture.Arm64;

        results.Add(new WindowsDiagnosticResult(
            "Архитектура системы",
            architectureSupported,
            architectureSupported
                ? "Архитектура поддерживается."
                : "Архитектура пока не поддерживается.",
            environment.Architecture.ToString()));

        results.Add(new WindowsDiagnosticResult(
            "Права администратора",
            environment.IsAdministrator,
            environment.IsAdministrator
                ? "JarWin запущен с правами администратора."
                : "JarWin запущен без повышенных прав.",
            environment.IsAdministrator
                ? "Доступны административные права."
                : "Для некоторых системных операций потребуется повышение прав через UAC."));

        var fileSystemResult =
            await _fileSystemDiagnostics.CheckLocalAppDataAsync(
                cancellationToken);

        results.Add(fileSystemResult);

        foreach (var result in results)
        {
            _logger.LogInformation(
                "Диагностика Windows: {CheckName}. Успешно: {IsSuccessful}. Результат: {Message}. Детали: {Details}",
                result.CheckName,
                result.IsSuccessful,
                result.Message,
                result.Details);
        }

        return results;
    }
}
