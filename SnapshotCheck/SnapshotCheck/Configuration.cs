using System.Collections.Generic;
using Dalamud.Configuration;

namespace SnapshotCheck;

public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public float IconHeight { get; set; } = 24f;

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
