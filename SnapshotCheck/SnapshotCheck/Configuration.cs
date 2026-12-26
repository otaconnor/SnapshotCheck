using System.Collections.Generic;
using Dalamud.Configuration;
using Newtonsoft.Json;

namespace SnapshotCheck;

public sealed class Configuration : IPluginConfiguration
{
    public const float DefaultIconHeight = 24f;

    private const int CurrentVersion = 3;

    public int Version { get; set; } = CurrentVersion;
    public float IconHeight { get; set; } = DefaultIconHeight;

    /// <summary>Shown before the icons of buffs that missed or made the snapshot. Empty shows only the icons.</summary>
    public string MissText { get; set; } = "Missed";
    public string HitText { get; set; } = "";

    /// <summary>Text colors in ImGui's format, or null for the color the game gave the flying text.</summary>
    public uint? MissColor { get; set; }
    public uint? HitColor { get; set; }

    /// <summary>What to show for damage buffs. Nothing is checked when both are off.</summary>
    public bool ShowMisses { get; set; } = true;
    public bool ShowHits { get; set; }
    public float WindowSeconds { get; set; } = 1f;
    public bool IncludeAutoAttacks { get; set; }

    public bool MitigationShowMisses { get; set; } = true;
    public bool MitigationShowHits { get; set; }
    public float MitigationWindowSeconds { get; set; } = 3f;
    public bool MitigationIncludeAutoAttacks { get; set; }

    /// <summary>
    /// Only choices the user has made, for both catalogs. Everything defaults to on except personal damage buffs.
    /// </summary>
    public Dictionary<string, bool> BuffOverrides { get; set; } = [];

    // Only read from settings saved by older versions. Mode 0 was misses and 1 was hits.
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public bool? Enabled { get; set; }
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public bool? MitigationEnabled { get; set; }
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public int? Mode { get; set; }
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public int? MitigationMode { get; set; }

    public bool IsTracked(BuffDef buff) =>
        this.BuffOverrides.GetValueOrDefault(buff.Name, buff.Kind != BuffKind.Personal);

    /// <summary>
    /// Carries choices made in an older version over to the settings that replaced them. Returns whether anything changed.
    /// </summary>
    public bool Migrate()
    {
        if (this.Version >= CurrentVersion)
            return false;

        // Version 1 had one mode for everything, and one entry for these two abilities.
        this.MitigationMode ??= this.Mode;
        if (this.BuffOverrides.Remove("Kerachole / Taurochole", out var on))
            this.BuffOverrides["Kerachole"] = this.BuffOverrides["Taurochole"] = on;

        // Version 2 could only show misses or hits, with a separate switch for off.
        (this.ShowMisses, this.ShowHits) = Split(this.Enabled, this.Mode);
        (this.MitigationShowMisses, this.MitigationShowHits) = Split(this.MitigationEnabled, this.MitigationMode);
        this.Enabled = this.MitigationEnabled = null;
        this.Mode = this.MitigationMode = null;

        this.Version = CurrentVersion;
        return true;

        static (bool Misses, bool Hits) Split(bool? enabled, int? mode) =>
            (enabled != false && mode != 1, enabled != false && mode == 1);
    }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
