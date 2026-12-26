using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using Dalamud.Game.ClientState.Objects;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.FlyText;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Hooking;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace SnapshotCheck;

public sealed unsafe class Plugin : IDalamudPlugin
{
    private const string Command = "/snapshotcheck";
    private const double TargetMemory = 10;
    private const string MissedText = "Missed";

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] private static ICommandManager Commands { get; set; } = null!;
    [PluginService] private static IClientState ClientState { get; set; } = null!;
    [PluginService] private static IObjectTable Objects { get; set; } = null!;
    [PluginService] private static ITargetManager Targets { get; set; } = null!;
    [PluginService] private static IFramework Framework { get; set; } = null!;
    [PluginService] private static IFlyTextGui FlyText { get; set; } = null!;
    [PluginService] private static IDataManager Data { get; set; } = null!;
    [PluginService] private static IGameInteropProvider Interop { get; set; } = null!;
    [PluginService] private static IPluginLog Log { get; set; } = null!;
    [PluginService] private static IGameGui GameGui { get; set; } = null!;
    [PluginService] private static ITextureProvider Textures { get; set; } = null!;

    private readonly PendingMisses pending = new();
    private readonly IconMarkers markers = new();
    private readonly IconOverlay overlay;
    private readonly Dictionary<ulong, double> recentTargets = [];
    private readonly WindowSystem windows = new("SnapshotCheck");
    private readonly ConfigWindow configWindow;
    private readonly Hook<ActionEffectHandler.Delegates.Receive> receiveHook;
    private uint territory;

    public Plugin()
    {
        this.Config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        this.configWindow = new ConfigWindow(this, Textures);
        this.windows.AddWindow(this.configWindow);
        this.overlay = new IconOverlay(GameGui, Textures, this.markers);

        // Created first: if a game patch breaks the address, loading fails before anything is subscribed.
        this.receiveHook = Interop.HookFromAddress<ActionEffectHandler.Delegates.Receive>(
            (nint)ActionEffectHandler.MemberFunctionPointers.Receive, this.OnReceive);

        Commands.AddHandler(Command, new CommandInfo((_, _) => this.configWindow.Toggle())
        {
            HelpMessage = "Open Snapshot Check settings and recent misses.",
        });
        PluginInterface.UiBuilder.Draw += this.OnDraw;
        PluginInterface.UiBuilder.OpenConfigUi += this.configWindow.Toggle;
        PluginInterface.UiBuilder.OpenMainUi += this.configWindow.Toggle;
        Framework.Update += this.OnUpdate;
        FlyText.FlyTextCreated += this.OnFlyText;
        this.receiveHook.Enable();
    }

    internal Configuration Config { get; }

    internal BuffWatcher DamageBuffs { get; } = new(BuffCatalog.All, Objects, Data);

    internal BuffWatcher Mitigation { get; } = new(MitigationCatalog.All, Objects, Data);

    /// <summary>Newest first.</summary>
    internal List<string> History { get; } = [];

    /// <summary>Newest first.</summary>
    internal List<string> MitigationHistory { get; } = [];

    private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    public void Dispose()
    {
        this.receiveHook.Dispose();
        FlyText.FlyTextCreated -= this.OnFlyText;
        Framework.Update -= this.OnUpdate;
        PluginInterface.UiBuilder.OpenMainUi -= this.configWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi -= this.configWindow.Toggle;
        PluginInterface.UiBuilder.Draw -= this.OnDraw;
        Commands.RemoveHandler(Command);
        this.windows.RemoveAllWindows();
    }

    internal void SetMode(CheckMode mode)
    {
        this.Config.Mode = mode;
        this.Config.Save();

        // Anything already found belongs to the other mode.
        this.pending.Clear();
        this.History.Clear();
        this.MitigationHistory.Clear();
    }

    /// <summary>Shows the first three buffs in the catalog the way the current mode would.</summary>
    internal void ShowExample(BuffWatcher watcher) =>
        FlyText.AddFlyText(
            FlyTextKind.Damage, 1, 12345, 0, "Example Attack",
            this.Subtitle([watcher.Icon(0), watcher.Icon(1), watcher.Icon(2)]), 0xFFFFFFFF, 0, 0);

    private string Subtitle(uint[] icons) =>
        (this.Config.Mode == CheckMode.Misses ? MissedText : "") + this.markers.Create(icons, Now);

    private void OnDraw()
    {
        this.markers.Prune(Now);
        this.overlay.Draw(this.Config.IconHeight);
        this.windows.Draw();
    }

    private void OnUpdate(IFramework framework)
    {
        if (ClientState.TerritoryType != this.territory)
        {
            this.territory = ClientState.TerritoryType;
            this.DamageBuffs.Tracker.Clear();
            this.Mitigation.Tracker.Clear();
            this.pending.Clear();
            this.markers.Clear();
            this.recentTargets.Clear();
        }

        var player = Objects.LocalPlayer;
        if (player == null || ClientState.IsPvP)
            return;

        var now = Now;
        this.Observe(player.GameObjectId, (Character*)player.Address, player.EntityId, now);

        // Enemy debuffs: watch the current target plus anything that recently hit or was hit by the player.
        if (Targets.Target is { } target)
            this.recentTargets[target.GameObjectId] = now;
        foreach (var (id, seen) in this.recentTargets.ToArray())
        {
            if (now - seen > TargetMemory)
                this.recentTargets.Remove(id);
            else if (id != player.GameObjectId)
                this.ObserveTarget(id, player.EntityId, now);
        }

        this.DamageBuffs.Tracker.Prune(now, TargetMemory);
        this.Mitigation.Tracker.Prune(now, TargetMemory);
    }

    private void ObserveTarget(ulong id, uint playerId, double now)
    {
        if (Objects.SearchById(id) is IBattleChara chara)
            this.Observe(id, (Character*)chara.Address, playerId, now);
    }

    private void Observe(ulong id, Character* chara, uint playerId, double now)
    {
        if (this.Config.Enabled)
            this.DamageBuffs.Observe(id, chara, playerId, now);
        if (this.Config.MitigationEnabled)
            this.Mitigation.Observe(id, chara, playerId, now);
    }

    private void OnReceive(
        uint casterEntityId, Character* casterPtr, Vector3* targetPos, ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects, GameObjectId* targetEntityIds)
    {
        try
        {
            this.CheckAction(casterEntityId, header, effects, targetEntityIds);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to check an action result");
        }

        this.receiveHook.Original(casterEntityId, casterPtr, targetPos, header, effects, targetEntityIds);
    }

    /// <summary>
    /// Runs when the server's result for an attack arrives. Buff removals come from the same server,
    /// so comparing the two here mostly cancels out latency, unlike comparing against the button press.
    /// </summary>
    private void CheckAction(
        uint casterEntityId, ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects, GameObjectId* targetIds)
    {
        const byte actionTypeAction = 1;
        const uint autoAttackCategory = 1;
        var player = Objects.LocalPlayer;
        if (player == null || ClientState.IsPvP || header->ActionType != actionTypeAction)
            return;

        var outgoing = casterEntityId == player.EntityId;
        if (outgoing ? !this.Config.Enabled : !this.Config.MitigationEnabled)
            return;

        var action = Data.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(header->ActionId);
        var isAuto = action?.ActionCategory.RowId == autoAttackCategory;
        if (isAuto && !(outgoing ? this.Config.IncludeAutoAttacks : this.Config.MitigationIncludeAutoAttacks))
            return;

        var now = Now;
        var name = action?.Name.ExtractText() ?? "";
        if (outgoing)
            this.CheckOutgoing(player, name, isAuto, header, effects, targetIds, now);
        else
            this.CheckIncoming(player, casterEntityId, name, isAuto, header, effects, targetIds, now);
    }

    private void CheckOutgoing(
        IBattleChara player, string action, bool isAuto, ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects, GameObjectId* targetIds, double now)
    {
        // Refresh now rather than trusting the last frame: a buff may have dropped earlier in this one.
        this.Observe(player.GameObjectId, (Character*)player.Address, player.EntityId, now);
        var logged = false;

        for (var t = 0; t < header->NumTargets; t++)
        {
            ulong targetId = targetIds[t];
            if (targetId == player.GameObjectId)
                continue;

            var damage = ReadDamage(ref effects[t]);
            if (damage.Count == 0)
                continue;

            this.recentTargets[targetId] = now;
            this.ObserveTarget(targetId, player.EntityId, now);

            // An area attack is one line in the history, however many enemies it hits.
            logged |= this.Report(
                this.DamageBuffs, player.GameObjectId, [targetId], this.Config.WindowSeconds,
                action, isAuto, damage, logged ? null : this.History, now);
        }
    }

    private void CheckIncoming(
        IBattleChara player, uint casterEntityId, string action, bool isAuto, ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects, GameObjectId* targetIds, double now)
    {
        var caster = Objects.SearchByEntityId(casterEntityId);
        if (caster is IPlayerCharacter)
            return;

        for (var t = 0; t < header->NumTargets; t++)
        {
            ulong targetId = targetIds[t];
            if (targetId != player.GameObjectId)
                continue;

            var damage = ReadDamage(ref effects[t]);
            if (damage.Count == 0)
                return;

            this.Observe(player.GameObjectId, (Character*)player.Address, player.EntityId, now);
            if (caster != null)
                this.recentTargets[caster.GameObjectId] = now;
            foreach (var id in this.recentTargets.Keys)
            {
                if (id != player.GameObjectId)
                    this.ObserveTarget(id, player.EntityId, now);
            }

            // Bosses often attack through an invisible helper that doesn't carry debuffs like Reprisal,
            // so for those look at every enemy being watched instead of the caster.
            IReadOnlyCollection<ulong> enemies = caster is { IsTargetable: true }
                ? [caster.GameObjectId]
                : this.recentTargets.Keys;
            this.Report(
                this.Mitigation, player.GameObjectId, enemies, this.Config.MitigationWindowSeconds,
                action, isAuto, damage, this.MitigationHistory, now);
            return;
        }
    }

    private static List<int> ReadDamage(ref ActionEffectHandler.TargetEffects target)
    {
        var damage = new List<int>();
        foreach (ref var effect in target.Effects)
        {
            // 3 = damage, 5 = blocked, 6 = parried.
            if (effect.Type is not (3 or 5 or 6))
                continue;
            var value = effect.Value | ((effect.Param4 & 0x40) != 0 ? effect.Param3 << 16 : 0);
            if (value != 0)
                damage.Add(value);
        }

        return damage;
    }

    /// <summary>
    /// Queues icons for the damage numbers: buffs that just ended, or in Hits mode buffs that are up.
    /// Returns whether there were any.
    /// </summary>
    private bool Report(
        BuffWatcher watcher, ulong playerId, IReadOnlyCollection<ulong> enemyIds, double window, string action, bool isAuto, List<int> damage, List<string>? history, double now)
    {
        var hits = this.Config.Mode == CheckMode.Hits;
        var found = Find([playerId]).Where(f => !watcher.Defs[f.Buff].OnTarget)
            .Concat(Find(enemyIds).Where(f => watcher.Defs[f.Buff].OnTarget))
            .Where(f => this.Config.IsTracked(watcher.Defs[f.Buff]))
            .ToList();
        if (found.Count == 0)
            return false;

        var icons = found.Select(f => watcher.Icon(f.Buff)).ToArray();
        foreach (var value in damage)
            this.pending.Add(value, isAuto ? "" : action, icons, now);

        if (history != null)
        {
            var line = $"{DateTime.Now:HH:mm:ss}  {(action.Length == 0 ? "(unnamed)" : action)}: " +
                       string.Join(", ", found.Select(f => watcher.Defs[f.Buff].Name + (hits ? "" : $" (+{f.Late:0.00}s)")));
            Log.Debug("{Mode}: {Line}", this.Config.Mode, line);
            history.Insert(0, line);
            if (history.Count > 50)
                history.RemoveAt(50);
        }

        return true;

        IEnumerable<(int Buff, double Late)> Find(IReadOnlyCollection<ulong> ids)
        {
            if (!hits)
                return watcher.Tracker.RecentlyLostAcross(ids, now, window);
            var active = watcher.Tracker.ActiveAcross(ids, now);
            return Enumerable.Range(0, watcher.Defs.Length).Where(i => (active & (1UL << i)) != 0).Select(i => (i, 0.0));
        }
    }

    private void OnFlyText(
        ref FlyTextKind kind, ref int val1, ref int val2, ref SeString text1, ref SeString text2,
        ref uint color, ref uint icon, ref uint damageTypeIcon, ref float yOffset, ref bool handled)
    {
        if (kind is not (FlyTextKind.Damage or FlyTextKind.DamageDh or FlyTextKind.DamageCrit or FlyTextKind.DamageCritDh
            or FlyTextKind.AutoAttackOrDot or FlyTextKind.AutoAttackOrDotDh
            or FlyTextKind.AutoAttackOrDotCrit or FlyTextKind.AutoAttackOrDotCritDh))
            return;

        // Whether damage taken is passed as a negative number is undocumented, so accept either sign.
        if (this.pending.Take(Math.Abs(val1), text1?.TextValue ?? "", Now) is not { } icons)
            return;

        // These kinds draw text2 as a small subtitle, and the overlay draws the icons after the text.
        // Keep whatever the game put there.
        var label = this.Subtitle(icons);
        var existing = text2?.TextValue ?? "";
        text2 = existing.Length == 0 ? label : new SeStringBuilder().Append(text2!).AddText(" " + label).Build();
    }
}
