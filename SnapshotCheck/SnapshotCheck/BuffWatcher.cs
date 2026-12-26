using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;

namespace SnapshotCheck;

/// <summary>Reads a catalog's statuses from game characters into a <see cref="BuffTracker"/>.</summary>
public sealed unsafe class BuffWatcher
{
    private readonly Dictionary<uint, int> indexByStatus = [];
    private readonly uint[] icons;
    private readonly ulong onTarget;

    public BuffWatcher(BuffDef[] defs, IDataManager data)
    {
        this.Defs = defs;
        this.Tracker = new BuffTracker(defs);
        for (var i = 0; i < defs.Length; i++)
        {
            if (defs[i].OnTarget)
                this.onTarget |= 1UL << i;
            foreach (var status in defs[i].StatusIds)
                this.indexByStatus.Add(status, i);
        }

        var statuses = data.GetExcelSheet<Lumina.Excel.Sheets.Status>();
        var actions = data.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        this.icons = defs.Select(d => d.IconAction != 0
            ? (uint)(actions.GetRowOrDefault(d.IconAction)?.Icon ?? 0)
            : (uint)(statuses.GetRowOrDefault(d.StatusIds[0])?.Icon ?? 0)).ToArray();
    }

    public BuffDef[] Defs { get; }

    public BuffTracker Tracker { get; }

    /// <summary>
    /// Buffs that are up now, as bits: the player's own statuses, plus debuffs on any of the enemies.
    /// </summary>
    public ulong Active(ulong playerId, IReadOnlyCollection<ulong> enemyIds, double now) =>
        (this.Tracker.ActiveAcross([playerId], now) & ~this.onTarget) |
        (this.Tracker.ActiveAcross(enemyIds, now) & this.onTarget);

    public uint Icon(int buff) => this.icons[buff];

    public void Observe(ulong id, Character* chara, uint playerId, double now)
    {
        var statuses = chara->GetStatusManager();
        if (statuses == null)
            return;

        var active = 0UL;
        foreach (ref var status in statuses->Status)
        {
            if (status.StatusId != 0 && this.indexByStatus.TryGetValue(status.StatusId, out var i) &&
                (!this.Defs[i].OwnOnly || status.SourceObject.ObjectId == playerId))
                active |= 1UL << i;
        }

        this.Tracker.Observe(id, active, now);
    }
}
