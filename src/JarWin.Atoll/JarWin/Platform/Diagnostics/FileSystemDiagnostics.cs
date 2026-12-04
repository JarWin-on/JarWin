namespace JarWin.Platform.Diagnostics;

public sealed class FileSystemDiagnostics
{
    public Task<WindowsDiagnosticResult> CheckLocalAppDataAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
            return Task.FromResult(new WindowsDiagnosticResult("LocalAppData", false,
                "Could not determine the LocalAppData folder."));

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var testDirectory = Path.Combine(localAppData, "JarWin", "Diagnostics");
            Directory.CreateDirectory(testDirectory);
            var testFile = Path.Combine(testDirectory, $"diagnostic-{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllText(testFile, "JarWin filesystem test");
                cancellationToken.ThrowIfCancellationRequested();
                var content = File.ReadAllText(testFile);
                return Task.FromResult(content == "JarWin filesystem test"
                    ? new WindowsDiagnosticResult("File system", true, "File read/write works.", testDirectory)
                    : new WindowsDiagnosticResult("File system", false, "Test data could not be read correctly.", testDirectory));
            }
            finally { if (File.Exists(testFile)) File.Delete(testFile); }
        }
        catch (OperationCanceledException) { throw; }
        catch (UnauthorizedAccessException ex)
        {
            return Task.FromResult(new WindowsDiagnosticResult("File system", false,
                "Insufficient permissions to write files.", ex.Message));
        }
        catch (IOException ex)
        {
            return Task.FromResult(new WindowsDiagnosticResult("File system", false,
                "File system operation failed.", ex.Message));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new WindowsDiagnosticResult("File system", false,
                "File system check failed.", ex.Message));
        }
    }
}
