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
    public int Version { get; set; } = 1;
    public CheckMode Mode { get; set; } = CheckMode.Misses;
    public float IconHeight { get; set; } = 24f;

    /// <summary>Shown before the icons in each mode. Empty shows only the icons.</summary>
    public string MissText { get; set; } = "Missed";
    public string HitText { get; set; } = "";

    public bool Enabled { get; set; } = true;
    public float WindowSeconds { get; set; } = 1f;
    public bool IncludeAutoAttacks { get; set; }

    public bool MitigationEnabled { get; set; } = true;
    public float MitigationWindowSeconds { get; set; } = 3f;
    public bool MitigationIncludeAutoAttacks { get; set; }

    /// <summary>
    /// Only choices the user has made, for both catalogs. Everything defaults to on except personal damage buffs.
    /// </summary>
    public Dictionary<string, bool> BuffOverrides { get; set; } = [];

    public bool IsTracked(BuffDef buff) =>
        this.BuffOverrides.TryGetValue(buff.Name, out var on) ? on : buff.Kind != BuffKind.Personal;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
