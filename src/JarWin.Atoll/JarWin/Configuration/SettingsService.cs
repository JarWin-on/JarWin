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
    private readonly string _settingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JarWin");

    private string SettingsFilePath => Path.Combine(_settingsDirectory, SettingsFileName);
    private string BackupFilePath => Path.Combine(_settingsDirectory, BackupFileName);

    public SettingsService(ILogger<SettingsService> logger) => _logger = logger;

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(_settingsDirectory);
            if (File.Exists(SettingsFilePath))
            {
                try
                {
                    var settings = await ReadSettingsAsync(SettingsFilePath, cancellationToken);
                    _logger.LogInformation("JarWin settings loaded.");
                    return settings;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (ex is JsonException or InvalidDataException)
                {
                    _logger.LogWarning(ex, "The primary settings file is corrupted.");
                }
            }

            if (File.Exists(BackupFilePath))
            {
                try
                {
                    var backup = await ReadSettingsAsync(BackupFilePath, cancellationToken);
                    await WriteAtomicallyAsync(backup, cancellationToken);
                    _logger.LogWarning("Settings restored from backup.");
                    return backup;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (ex is JsonException or InvalidDataException)
                {
                    _logger.LogError(ex, "The settings backup is corrupted.");
                }
            }

            var defaults = new AppSettings();
            await WriteAtomicallyAsync(defaults, cancellationToken);
            _logger.LogInformation("Created default settings.");
            return defaults;
        }
        finally { _gate.Release(); }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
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
                    var existing = await ReadSettingsAsync(SettingsFilePath, cancellationToken);
                    PreserveUnknownData(settings, existing);
                    await CreateBackupAsync(cancellationToken);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (ex is JsonException or InvalidDataException)
                {
                    _logger.LogWarning(ex, "Existing settings are invalid; backup was not updated.");
                }
            }
            await WriteAtomicallyAsync(settings, cancellationToken);
            _logger.LogInformation("Settings saved.");
        }
        finally { _gate.Release(); }
    }

    public async Task<AppSettings> ResetToDefaultsAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(_settingsDirectory);
            if (File.Exists(SettingsFilePath))
            {
                try
                {
                    await ReadSettingsAsync(SettingsFilePath, cancellationToken);
                    await CreateBackupAsync(cancellationToken);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (ex is JsonException or InvalidDataException)
                {
                    _logger.LogWarning(ex, "Current settings could not be read before reset.");
                }
            }
            var defaults = new AppSettings();
            await WriteAtomicallyAsync(defaults, cancellationToken);
            _logger.LogInformation("Settings reset to defaults.");
            return defaults;
        }
        finally { _gate.Release(); }
    }

    private static void ValidateSettings(AppSettings settings)
    {
        if (settings.SchemaVersion != AppSettings.CurrentSchemaVersion)
            throw new ArgumentOutOfRangeException(nameof(settings), settings.SchemaVersion,
                "The settings schema version is not supported.");
    }

    private async Task<AppSettings> ReadSettingsAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("The JSON root must be an object.");
        if (!root.TryGetProperty("schemaVersion", out var versionElement) ||
            versionElement.ValueKind != JsonValueKind.Number ||
            !versionElement.TryGetInt32(out var version))
            throw new InvalidDataException("The settings schema version is missing or invalid.");
        if (version != AppSettings.CurrentSchemaVersion)
            throw new NotSupportedException($"Settings schema version {version} is not supported.");

        return JsonSerializer.Deserialize<AppSettings>(root.GetRawText(), JsonOptions)
            ?? throw new InvalidDataException("Settings could not be deserialized.");
    }

    private static void PreserveUnknownData(AppSettings target, AppSettings source)
    {
        target.ExtensionData ??= new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var item in source.ExtensionData)
            if (!target.ExtensionData.ContainsKey(item.Key))
                target.ExtensionData.Add(item.Key, item.Value);
    }

    private async Task WriteAtomicallyAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        var temporaryPath = SettingsFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, BufferSize, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, settings, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (File.Exists(SettingsFilePath))
                File.Replace(temporaryPath, SettingsFilePath, destinationBackupFileName: null);
            else
                File.Move(temporaryPath, SettingsFilePath);
        }
        finally { TryDeleteTemporaryFile(temporaryPath); }
    }

    private async Task CreateBackupAsync(CancellationToken cancellationToken)
    {
        var temporaryPath = BackupFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var source = new FileStream(SettingsFilePath, FileMode.Open, FileAccess.Read,
                FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var destination = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, BufferSize, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await source.CopyToAsync(destination, BufferSize, cancellationToken);
                await destination.FlushAsync(cancellationToken);
                destination.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (File.Exists(BackupFilePath))
                File.Replace(temporaryPath, BackupFilePath, destinationBackupFileName: null);
            else
                File.Move(temporaryPath, BackupFilePath);
        }
        finally { TryDeleteTemporaryFile(temporaryPath); }
    }

    private static void TryDeleteTemporaryFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
