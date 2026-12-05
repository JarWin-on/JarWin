
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace JarWin.Platform.SystemStateBackup;

public sealed class SystemStateBackupService : ISystemStateBackupService
{
    private const int CurrentSchemaVersion = 1;
    private const int MaxKeyLength = 256;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ILogger<SystemStateBackupService> _logger;
    private readonly string _backupDirectory;
    private readonly string _backupFilePath;

    public SystemStateBackupService(
        ILogger<SystemStateBackupService> logger)
    {
        _logger = logger;

        _backupDirectory = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "JarWin");

        _backupFilePath = Path.Combine(
            _backupDirectory,
            "system-backup.json");
    }

    public async Task<T> CaptureIfAbsentAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> readOriginalValue,
        CancellationToken cancellationToken = default)
    {
        ValidateKey(key);

        ArgumentNullException.ThrowIfNull(readOriginalValue);

        await _gate.WaitAsync(cancellationToken);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var document = await LoadDocumentAsync(cancellationToken);

            if (document.Entries.TryGetValue(key, out var existingEntry))
            {
                _logger.LogDebug(
                    "Используется существующая резервная копия системного параметра {Key}.",
                    key);

                return JsonSerializer.Deserialize<T>(
                    existingEntry.Value,
                    JsonOptions)!;
            }

            // Считываем исходное значение до применения системного изменения.
            // Блокировка предотвращает параллельное создание копии этого ключа.
            var originalValue = await readOriginalValue(cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            var entry = new SystemStateBackupEntry
            {
                Key = key,
                CapturedAtUtc = DateTime.UtcNow,
                Value = JsonSerializer.SerializeToElement(
                    originalValue,
                    JsonOptions)
            };

            document.Entries.Add(key, entry);

            // Если запись не удалась, метод выбросит исключение.
            // Вызывающий код не должен применять системное изменение.
            await SaveDocumentAsync(document, cancellationToken);

            _logger.LogInformation(
                "Создана резервная копия системного параметра {Key}.",
                key);

            return originalValue;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> ContainsAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        ValidateKey(key);

        await _gate.WaitAsync(cancellationToken);

        try
        {
            var document = await LoadDocumentAsync(cancellationToken);

            return document.Entries.ContainsKey(key);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<SystemStateBackupDocument> LoadDocumentAsync(
        CancellationToken cancellationToken)
    {
        if (!File.Exists(_backupFilePath))
        {
            return new SystemStateBackupDocument();
        }

        var json = await File.ReadAllTextAsync(
            _backupFilePath,
            cancellationToken);

        SystemStateBackupDocument? document;

        try
        {
            document = JsonSerializer.Deserialize<SystemStateBackupDocument>(
                json,
                JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                "Файл резервной копии системных параметров повреждён. " +
                "Автоматическая перезапись запрещена.",
                exception);
        }

        if (document is null)
        {
            throw new InvalidDataException(
                "Файл резервной копии системных параметров пуст или содержит некорректные данные.");
        }

        if (document.SchemaVersion != CurrentSchemaVersion)
        {
            throw new NotSupportedException(
                $"Версия схемы резервной копии {document.SchemaVersion} " +
                $"не поддерживается. Текущая версия: {CurrentSchemaVersion}.");
        }

        if (document.Entries is null)
        {
            throw new InvalidDataException(
                "В файле резервной копии отсутствует список записей.");
        }

        foreach (var pair in document.Entries)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) ||
                pair.Value is null ||
                pair.Value.Key != pair.Key ||
                pair.Value.Value.ValueKind == JsonValueKind.Undefined)
            {
                throw new InvalidDataException(
                    "Файл резервной копии содержит некорректную запись.");
            }
        }

        return document;
    }

    private async Task SaveDocumentAsync(
        SystemStateBackupDocument document,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_backupDirectory);

        var json = JsonSerializer.Serialize(document, JsonOptions);

        var temporaryFilePath = Path.Combine(
            _backupDirectory,
            $"system-backup.{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var stream = new FileStream(
                temporaryFilePath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                options: FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await using (var writer = new StreamWriter(stream, leaveOpen: true))
                {
                    await writer.WriteAsync(json.AsMemory(), cancellationToken);
                    await writer.FlushAsync(cancellationToken);
                }

                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (File.Exists(_backupFilePath))
            {
                File.Replace(
                    temporaryFilePath,
                    _backupFilePath,
                    destinationBackupFileName: null,
                    ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(
                    temporaryFilePath,
                    _backupFilePath);
            }
        }
        finally
        {
            if (File.Exists(temporaryFilePath))
            {
                File.Delete(temporaryFilePath);
            }
        }
    }

    private static void ValidateKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        if (key.Length > MaxKeyLength)
        {
            throw new ArgumentException(
                $"Ключ резервной копии не должен превышать {MaxKeyLength} символов.",
                nameof(key));
        }
    }

    private sealed class SystemStateBackupDocument
    {
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        public Dictionary<string, SystemStateBackupEntry> Entries { get; set; }
            = new(StringComparer.Ordinal);
    }
}
