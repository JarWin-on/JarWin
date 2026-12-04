namespace JarWin.Platform.SystemStateBackup;

public interface ISystemStateBackupService
{
    Task<T> CaptureIfAbsentAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> readOriginalValue,
        CancellationToken cancellationToken = default);

    Task<bool> ContainsAsync(
        string key,
        CancellationToken cancellationToken = default);
}
