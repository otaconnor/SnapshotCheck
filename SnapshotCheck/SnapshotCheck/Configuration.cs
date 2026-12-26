using System.Collections.Generic;
using Dalamud.Configuration;

namespace SnapshotCheck;

public enum CheckMode
{
    /// <summary>Show the icons of buffs that ended just before the snapshot.</summary>
    Misses,

    /// <summary>Show the icons of buffs that were up at the snapshot.</summary>
    Hits,
}

public sealed class Configuration : IPluginConfiguration
{
    public const float DefaultIconHeight = 24f;

    private const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;
    public float IconHeight { get; set; } = DefaultIconHeight;

    /// <summary>Shown before the icons in each mode. Empty shows only the icons.</summary>
    public string MissText { get; set; } = "Missed";
    public string HitText { get; set; } = "";

    public bool Enabled { get; set; } = true;

    /// <summary>For damage buffs. Mitigation has its own.</summary>
    public CheckMode Mode { get; set; } = CheckMode.Misses;
    public float WindowSeconds { get; set; } = 1f;
    public bool IncludeAutoAttacks { get; set; }

    public bool MitigationEnabled { get; set; } = true;
    public CheckMode MitigationMode { get; set; } = CheckMode.Misses;
    public float MitigationWindowSeconds { get; set; } = 3f;
    public bool MitigationIncludeAutoAttacks { get; set; }

    /// <summary>
    /// Only choices the user has made, for both catalogs. Everything defaults to on except personal damage buffs.
    /// </summary>
    public Dictionary<string, bool> BuffOverrides { get; set; } = [];

    public bool IsTracked(BuffDef buff) =>
        this.BuffOverrides.GetValueOrDefault(buff.Name, buff.Kind != BuffKind.Personal);

    /// <summary>Carries choices made in an older version over to the settings that replaced them.</summary>
    public void Migrate()
    {
        if (this.Version >= CurrentVersion)
            return;

        // Version 1 had one mode for everything, and one entry for these two abilities.
        this.MitigationMode = this.Mode;
        if (this.BuffOverrides.Remove("Kerachole / Taurochole", out var on))
            this.BuffOverrides["Kerachole"] = this.BuffOverrides["Taurochole"] = on;

        this.Version = CurrentVersion;
        this.Save();
    }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
