
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace JarWin.Platform.Diagnostics;

public sealed class FileSystemDiagnostics
{
    public Task<WindowsDiagnosticResult> CheckLocalAppDataAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string localAppData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData);

        if (string.IsNullOrWhiteSpace(localAppData))
        {
            return Task.FromResult(new WindowsDiagnosticResult(
                "LocalAppData",
                false,
                "Не удалось определить папку LocalAppData."));
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            string testDirectory = Path.Combine(
                localAppData,
                "JarWin",
                "Diagnostics");

            Directory.CreateDirectory(testDirectory);

            string testFile = Path.Combine(
                testDirectory,
                $"diagnostic-{Guid.NewGuid():N}.tmp");

            try
            {
                File.WriteAllText(testFile, "JarWin filesystem test");

                cancellationToken.ThrowIfCancellationRequested();

                string content = File.ReadAllText(testFile);

                if (content != "JarWin filesystem test")
                {
                    return Task.FromResult(new WindowsDiagnosticResult(
                        "Файловая система",
                        false,
                        "Не удалось корректно прочитать тестовые данные.",
                        testDirectory));
                }

                return Task.FromResult(new WindowsDiagnosticResult(
                    "Файловая система",
                    true,
                    "Чтение и запись файлов работают.",
                    testDirectory));
            }
            finally
            {
                if (File.Exists(testFile))
                {
                    File.Delete(testFile);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (UnauthorizedAccessException ex)
        {
            return Task.FromResult(new WindowsDiagnosticResult(
                "Файловая система",
                false,
                "Недостаточно прав для записи файлов.",
                ex.Message));
        }
        catch (IOException ex)
        {
            return Task.FromResult(new WindowsDiagnosticResult(
                "Файловая система",
                false,
                "Ошибка при работе с файлами.",
                ex.Message));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new WindowsDiagnosticResult(
                "Файловая система",
                false,
                "Не удалось выполнить проверку файловой системы.",
                ex.Message));
        }
    }
}
