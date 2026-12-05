using System;
using System.Text.Json;

namespace JarWin.Platform.SystemStateBackup;

public sealed class SystemStateBackupEntry
{
    public string Key { get; set; } = string.Empty;

    public DateTime CapturedAtUtc { get; set; }

    public JsonElement Value { get; set; }
}
