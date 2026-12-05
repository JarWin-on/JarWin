using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DynamicIsland.Services;

/// <summary>One-time cleanup of Claude Code and Codex hooks installed by older JarWin builds.</summary>
public static class LegacyAgentHooksCleanup
{
    private static readonly JsonDocumentOptions JsonOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static void Run()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        bool claudeClean = CleanFile(
            Path.Combine(profile, ".claude", "settings.json"),
            ["PermissionRequest", "Notification", "Stop", "PostToolUse"]);
        bool codexClean = CleanFile(
            Path.Combine(profile, ".codex", "hooks.json"),
            ["PermissionRequest", "Stop"]);

        if (!claudeClean || !codexClean) return;

        string atoll = Path.Combine(profile, ".atoll");
        TryDelete(Path.Combine(atoll, "claude-hook.ps1"));
        TryDelete(Path.Combine(atoll, "bridge.token"));
        TryDelete(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DynamicIsland", "bridge.token"));
    }

    private static bool CleanFile(string path, string[] events)
    {
        if (!File.Exists(path)) return true;

        try
        {
            string text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) return true;

            var root = JsonNode.Parse(text, documentOptions: JsonOptions) as JsonObject;
            if (root == null) return false;
            if (root["hooks"] is not JsonObject hooks) return true;

            bool changed = false;
            foreach (string evt in events)
            {
                if (hooks[evt] is not JsonArray list) continue;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (!IsJarWinHook(list[i]?.ToJsonString())) continue;
                    list.RemoveAt(i);
                    changed = true;
                }

                if (changed && list.Count == 0) hooks.Remove(evt);
            }

            if (changed)
            {
                if (hooks.Count == 0) root.Remove("hooks");

                string backup = path + ".before-jarwin-removal";
                if (!File.Exists(backup)) File.Copy(path, backup);
                File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                Log.Write("legacy agent hooks removed: " + path);
            }

            return !IsJarWinHook(root.ToJsonString());
        }
        catch (Exception ex)
        {
            Log.Write("legacy agent hook cleanup failed (" + Path.GetFileName(path) + "): " + ex.GetType().Name);
            return false;
        }
    }

    private static bool IsJarWinHook(string? value) =>
        value != null &&
        (value.Contains("claude-hook.ps1", StringComparison.OrdinalIgnoreCase) ||
         ((value.Contains("JarWin.exe", StringComparison.OrdinalIgnoreCase) ||
           value.Contains("DynamicIsland.exe", StringComparison.OrdinalIgnoreCase)) &&
          value.Contains("--hook", StringComparison.Ordinal)));

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            Log.Write("legacy agent file cleanup failed (" + Path.GetFileName(path) + "): " + ex.GetType().Name);
        }
    }
}
