using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;

namespace SnapshotCheck;

/// <summary>Reads a catalog's statuses from game characters into a <see cref="BuffTracker"/>.</summary>
public sealed unsafe class BuffWatcher
{
    private readonly IObjectTable objects;
    private readonly Dictionary<uint, int> indexByStatus = [];
    private readonly uint[] icons;

    public BuffWatcher(BuffDef[] defs, IObjectTable objects, IDataManager data)
    {
        this.Defs = defs;
        this.objects = objects;
        for (var i = 0; i < defs.Length; i++)
        {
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

    public BuffTracker Tracker { get; } = new();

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
                (!this.Defs[i].OwnOnly || this.IsOwn(status.SourceObject.ObjectId, playerId)))
                active |= 1UL << i;
        }

        this.Tracker.Observe(id, active, now);
    }

    // Pets count too: Fey Illumination is applied by the scholar's faerie.
    private bool IsOwn(uint sourceId, uint playerId) =>
        sourceId == playerId || this.objects.SearchByEntityId(sourceId)?.OwnerId == playerId;
}
