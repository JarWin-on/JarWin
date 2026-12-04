
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace JarWin.Configuration;

public sealed class SettingsService : ISettingsService
{
    private const string SettingsFileName = "settings.json";
    private const string BackupFileName = "settings.json.bak";
    private const int BufferSize = 81920;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ILogger<SettingsService> _logger;

    private readonly string _settingsDirectory =
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "JarWin");

    private string SettingsFilePath =>
        Path.Combine(_settingsDirectory, SettingsFileName);

    private string BackupFilePath =>
        Path.Combine(_settingsDirectory, BackupFileName);

    public SettingsService(ILogger<SettingsService> logger)
    {
        _logger = logger;
    }

    public async Task<AppSettings> LoadAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            Directory.CreateDirectory(_settingsDirectory);

            if (File.Exists(SettingsFilePath))
            {
                try
                {
                    AppSettings settings =
                        await ReadSettingsAsync(
                            SettingsFilePath,
                            cancellationToken);

                    _logger.LogInformation(
                        "Настройки успешно загружены.");

                    return settings;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception) when (
                    exception is JsonException ||
                    exception is InvalidDataException)
                {
                    _logger.LogWarning(
                        exception,
                        "Основной файл настроек повреждён.");
                }
            }

            if (File.Exists(BackupFilePath))
            {
                try
                {
                    AppSettings backupSettings =
                        await ReadSettingsAsync(
                            BackupFilePath,
                            cancellationToken);

                    await WriteAtomicallyAsync(
                        backupSettings,
                        cancellationToken);

                    _logger.LogWarning(
                        "Настройки восстановлены из резервной копии.");

                    return backupSettings;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception) when (
                    exception is JsonException ||
                    exception is InvalidDataException)
                {
                    _logger.LogError(
                        exception,
                        "Резервная копия настроек повреждена.");
                }
            }

            AppSettings defaults = new();

            await WriteAtomicallyAsync(
                defaults,
                cancellationToken);

            _logger.LogInformation(
                "Созданы настройки по умолчанию.");

            return defaults;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(
        AppSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        ValidateSettings(settings);

        await _gate.WaitAsync(cancellationToken);

        try
        {
            Directory.CreateDirectory(_settingsDirectory);

            if (File.Exists(SettingsFilePath))
            {
                try
                {
                    AppSettings existingSettings =
                        await ReadSettingsAsync(
                            SettingsFilePath,
                            cancellationToken);

                    PreserveUnknownData(settings, existingSettings);

                    await CreateBackupAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception) when (
                    exception is JsonException ||
                    exception is InvalidDataException)
                {
                    _logger.LogWarning(
                        exception,
                        "Существующий файл настроек повреждён. Резервная копия не обновлена.");
                }
            }

            await WriteAtomicallyAsync(
                settings,
                cancellationToken);

            _logger.LogInformation(
                "Настройки успешно сохранены.");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<AppSettings> ResetToDefaultsAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            Directory.CreateDirectory(_settingsDirectory);

            if (File.Exists(SettingsFilePath))
            {
                try
                {
                    await ReadSettingsAsync(
                        SettingsFilePath,
                        cancellationToken);

                    await CreateBackupAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception) when (
                    exception is JsonException ||
                    exception is InvalidDataException)
                {
                    _logger.LogWarning(
                        exception,
                        "Перед сбросом текущие настройки не удалось прочитать.");
                }
            }

            AppSettings defaults = new();

            await WriteAtomicallyAsync(
                defaults,
                cancellationToken);

            _logger.LogInformation(
                "Настройки сброшены до значений по умолчанию.");

            return defaults;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static void ValidateSettings(AppSettings settings)
    {
        if (settings.SchemaVersion != AppSettings.CurrentSchemaVersion)
        {
            throw new ArgumentOutOfRangeException(
                nameof(settings),
                settings.SchemaVersion,
                "Версия схемы настроек не поддерживается.");
        }
    }

    private async Task<AppSettings> ReadSettingsAsync(
        string filePath,
        CancellationToken cancellationToken)
    {
        await using FileStream stream = new(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            BufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        using JsonDocument document = await JsonDocument.ParseAsync(
            stream,
            cancellationToken: cancellationToken);

        JsonElement root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException(
                "Корень JSON должен быть объектом.");
        }

        if (!root.TryGetProperty(
                "schemaVersion",
                out JsonElement versionElement) ||
            versionElement.ValueKind != JsonValueKind.Number ||
            !versionElement.TryGetInt32(out int version))
        {
            throw new InvalidDataException(
                "Версия схемы настроек отсутствует или некорректна.");
        }

        if (version != AppSettings.CurrentSchemaVersion)
        {
            throw new NotSupportedException(
                $"Версия схемы {version} не поддерживается.");
        }

        AppSettings? settings =
            JsonSerializer.Deserialize<AppSettings>(
                root.GetRawText(),
                JsonOptions);

        return settings ?? throw new InvalidDataException(
            "Не удалось прочитать настройки.");
    }

    private static void PreserveUnknownData(
        AppSettings target,
        AppSettings source)
    {
        target.ExtensionData ??= new Dictionary<string, JsonElement>(
            StringComparer.Ordinal);

        foreach (KeyValuePair<string, JsonElement> item
                 in source.ExtensionData)
        {
            if (!target.ExtensionData.ContainsKey(item.Key))
            {
                target.ExtensionData.Add(item.Key, item.Value);
            }
        }
    }

    private async Task WriteAtomicallyAsync(
        AppSettings settings,
        CancellationToken cancellationToken)
    {
        string temporaryPath =
            SettingsFilePath + "." +
            Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            await using (FileStream stream = new(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                BufferSize,
                FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    settings,
                    JsonOptions,
                    cancellationToken);

                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (File.Exists(SettingsFilePath))
            {
                File.Replace(
                    temporaryPath,
                    SettingsFilePath,
                    destinationBackupFileName: null);
            }
            else
            {
                File.Move(temporaryPath, SettingsFilePath);
            }
        }
        finally
        {
            TryDeleteTemporaryFile(temporaryPath);
        }
    }

    private async Task CreateBackupAsync(
        CancellationToken cancellationToken)
    {
        string temporaryPath =
            BackupFilePath + "." +
            Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            await using (FileStream source = new(
                SettingsFilePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                BufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                await using FileStream destination = new(
                    temporaryPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    BufferSize,
                    FileOptions.Asynchronous | FileOptions.WriteThrough);

                await source.CopyToAsync(
                    destination,
                    BufferSize,
                    cancellationToken);

                await destination.FlushAsync(cancellationToken);
                destination.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (File.Exists(BackupFilePath))
            {
                File.Replace(
                    temporaryPath,
                    BackupFilePath,
                    destinationBackupFileName: null);
            }
            else
            {
                File.Move(temporaryPath, BackupFilePath);
            }
        }
        finally
        {
            TryDeleteTemporaryFile(temporaryPath);
        }
    }

    private static void TryDeleteTemporaryFile(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
