using System.Text.Json;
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
    private readonly string _backupDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JarWin");
    private string BackupFilePath => Path.Combine(_backupDirectory, "system-backup.json");

    public SystemStateBackupService(ILogger<SystemStateBackupService> logger) => _logger = logger;

    public async Task<T> CaptureIfAbsentAsync<T>(string key,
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
            if (document.Entries.TryGetValue(key, out var existing))
            {
                _logger.LogDebug("Using existing system-state backup for {Key}.", key);
                return JsonSerializer.Deserialize<T>(existing.Value, JsonOptions)!;
            }

            var originalValue = await readOriginalValue(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            document.Entries.Add(key, new SystemStateBackupEntry
            {
                Key = key,
                CapturedAtUtc = DateTime.UtcNow,
                Value = JsonSerializer.SerializeToElement(originalValue, JsonOptions)
            });
            await SaveDocumentAsync(document, cancellationToken);
            _logger.LogInformation("Captured original system value for {Key}.", key);
            return originalValue;
        }
        finally { _gate.Release(); }
    }

    public async Task<bool> ContainsAsync(string key, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var document = await LoadDocumentAsync(cancellationToken);
            return document.Entries.ContainsKey(key);
        }
        finally { _gate.Release(); }
    }

    private async Task<SystemStateBackupDocument> LoadDocumentAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(BackupFilePath)) return new SystemStateBackupDocument();
        var json = await File.ReadAllTextAsync(BackupFilePath, cancellationToken);
        SystemStateBackupDocument? document;
        try { document = JsonSerializer.Deserialize<SystemStateBackupDocument>(json, JsonOptions); }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The system-state backup is corrupted; automatic overwrite is blocked.", ex);
        }
        if (document is null) throw new InvalidDataException("The system-state backup is empty or invalid.");
        if (document.SchemaVersion != CurrentSchemaVersion)
            throw new NotSupportedException($"Backup schema {document.SchemaVersion} is not supported.");
        if (document.Entries is null) throw new InvalidDataException("The backup has no entries.");
        foreach (var pair in document.Entries)
            if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value is null ||
                pair.Value.Key != pair.Key || pair.Value.Value.ValueKind == JsonValueKind.Undefined)
                throw new InvalidDataException("The backup contains an invalid entry.");
        return document;
    }

    private async Task SaveDocumentAsync(SystemStateBackupDocument document, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_backupDirectory);
        var json = JsonSerializer.Serialize(document, JsonOptions);
        var temporaryPath = Path.Combine(_backupDirectory, $"system-backup.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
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
            if (File.Exists(BackupFilePath))
                File.Replace(temporaryPath, BackupFilePath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            else
                File.Move(temporaryPath, BackupFilePath);
        }
        finally { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
    }

    private static void ValidateKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.Length > MaxKeyLength)
            throw new ArgumentException($"Backup keys cannot exceed {MaxKeyLength} characters.", nameof(key));
    }

    private sealed class SystemStateBackupDocument
    {
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public Dictionary<string, SystemStateBackupEntry> Entries { get; set; } = new(StringComparer.Ordinal);
    }
}
