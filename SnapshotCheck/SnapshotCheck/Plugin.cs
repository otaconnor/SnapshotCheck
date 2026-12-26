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

    private readonly BuffWatcher damageBuffs = new(BuffCatalog.All, Objects, Data);
    private readonly BuffWatcher mitigation = new(MitigationCatalog.All, Objects, Data);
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
        this.configWindow = new ConfigWindow(this);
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

    internal void ShowDamageExample() => this.ShowExample(this.damageBuffs);

    internal void ShowMitigationExample() => this.ShowExample(this.mitigation);

    /// <summary>Shows the first three buffs in the catalog as missed.</summary>
    private void ShowExample(BuffWatcher watcher) =>
        FlyText.AddFlyText(
            FlyTextKind.Damage, 1, 12345, 0, "Example Attack",
            MissedText + this.markers.Create([watcher.Icon(0), watcher.Icon(1), watcher.Icon(2)], Now), 0xFFFFFFFF, 0, 0);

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
            this.damageBuffs.Tracker.Clear();
            this.mitigation.Tracker.Clear();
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

        this.damageBuffs.Tracker.Prune(now, TargetMemory);
        this.mitigation.Tracker.Prune(now, TargetMemory);
    }

    private void ObserveTarget(ulong id, uint playerId, double now)
    {
        if (Objects.SearchById(id) is IBattleChara chara)
            this.Observe(id, (Character*)chara.Address, playerId, now);
    }

    private void Observe(ulong id, Character* chara, uint playerId, double now)
    {
        if (this.Config.Enabled)
            this.damageBuffs.Observe(id, chara, playerId, now);
        if (this.Config.MitigationEnabled)
            this.mitigation.Observe(id, chara, playerId, now);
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
        var tracker = this.damageBuffs.Tracker;
        var playerLost = tracker.RecentlyLost(player.GameObjectId, now, this.Config.WindowSeconds);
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
            var targetLost = tracker.RecentlyLost(targetId, now, this.Config.WindowSeconds);

            // An area attack is one line in the history, however many enemies it hits.
            logged |= this.Report(
                this.damageBuffs, playerLost, targetLost, action, isAuto, damage, logged ? null : this.History, now);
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

            var tracker = this.mitigation.Tracker;
            var window = this.Config.MitigationWindowSeconds;

            // Bosses often attack through an invisible helper that doesn't carry debuffs like Reprisal,
            // so for those look at every enemy being watched instead of the caster.
            var enemyLost = caster is { IsTargetable: true }
                ? tracker.RecentlyLost(caster.GameObjectId, now, window)
                : tracker.RecentlyLostAcross(this.recentTargets.Keys, now, window);
            this.Report(
                this.mitigation, tracker.RecentlyLost(player.GameObjectId, now, window), enemyLost,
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

    /// <summary>Queues icons for the damage numbers. Returns whether anything was missed.</summary>
    private bool Report(
        BuffWatcher watcher, List<(int Buff, double Late)> playerLost, List<(int Buff, double Late)> enemyLost,
        string action, bool isAuto, List<int> damage, List<string>? history, double now)
    {
        var missed = playerLost.Where(l => !watcher.Defs[l.Buff].OnTarget)
            .Concat(enemyLost.Where(l => watcher.Defs[l.Buff].OnTarget))
            .Where(l => this.Config.IsTracked(watcher.Defs[l.Buff]))
            .ToList();
        if (missed.Count == 0)
            return false;

        var icons = missed.Select(m => watcher.Icon(m.Buff)).ToArray();
        foreach (var value in damage)
            this.pending.Add(value, isAuto ? "" : action, icons, now);

        if (history != null)
        {
            var line = $"{DateTime.Now:HH:mm:ss}  {(action.Length == 0 ? "(unnamed)" : action)}: " +
                       string.Join(", ", missed.Select(m => $"{watcher.Defs[m.Buff].Name} (+{m.Late:0.00}s)"));
            Log.Debug("{Miss}", line);
            history.Insert(0, line);
            if (history.Count > 50)
                history.RemoveAt(50);
        }

        return true;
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
        var label = MissedText + this.markers.Create(icons, Now);
        var existing = text2?.TextValue ?? "";
        text2 = existing.Length == 0 ? label : new SeStringBuilder().Append(text2!).AddText(" " + label).Build();
    }
}
