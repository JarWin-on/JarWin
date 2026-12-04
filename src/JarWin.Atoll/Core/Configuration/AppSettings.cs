using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace JarWin.Configuration;

public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public AppearanceSettings Appearance { get; set; } = new();

    public ShellLayoutSettings Shell { get; set; } = new();

    [JsonExtensionData]
    public Dictionary<string, JsonElement> ExtensionData { get; set; } =
        new(StringComparer.Ordinal);
}

public sealed class AppearanceSettings
{
    public string Theme { get; set; } = "PremiumDark";

    public string BackgroundColor { get; set; } = "#090B10";

    public string SecondaryBackgroundColor { get; set; } = "#171A22";

    public string TextColor { get; set; } = "#F2F5F8";
}

public sealed class ShellLayoutSettings
{
    public double ExpandedWidth { get; set; } = 1056;

    public double ExpandedHeight { get; set; } = 648;

    public double? Left { get; set; }

    public double? Top { get; set; }

    public bool IsPinned { get; set; }
}