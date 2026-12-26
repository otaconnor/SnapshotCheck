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
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace SnapshotCheck;

public sealed unsafe class Plugin : IDalamudPlugin
{
    private const string Command = "/snapshotcheck";
    private const double EnemyMemory = 10;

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

    private readonly PendingIcons pending = new();
    private readonly IconMarkers markers = new();
    private readonly IconOverlay overlay;

    /// <summary>When each enemy was last targeted, hit by the player, or hit the player. Never contains the player.</summary>
    private readonly Dictionary<ulong, double> watchedEnemies = [];

    // Newest first.
    private readonly List<string> damageHistory = [];
    private readonly List<string> mitigationHistory = [];
    private readonly WindowSystem windows = new("SnapshotCheck");
    private readonly ConfigWindow configWindow;
    private readonly Hook<ActionEffectHandler.Delegates.Receive> receiveHook;

    public Plugin()
    {
        this.Config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        this.Config.Migrate();
        this.configWindow = new ConfigWindow(this, Textures);
        this.windows.AddWindow(this.configWindow);
        this.overlay = new IconOverlay(GameGui, Textures, this.markers);

        // Created first: if a game patch breaks the address, loading fails before anything is subscribed.
        this.receiveHook = Interop.HookFromAddress<ActionEffectHandler.Delegates.Receive>(
            (nint)ActionEffectHandler.MemberFunctionPointers.Receive, this.OnReceive);

        Commands.AddHandler(Command, new CommandInfo((_, _) => this.configWindow.Toggle())
        {
            HelpMessage = "Open Snapshot Check settings and recent results.",
        });
        PluginInterface.UiBuilder.Draw += this.OnDraw;
        PluginInterface.UiBuilder.OpenConfigUi += this.configWindow.Toggle;
        PluginInterface.UiBuilder.OpenMainUi += this.configWindow.Toggle;
        ClientState.TerritoryChanged += this.OnTerritoryChanged;
        Framework.Update += this.OnUpdate;
        FlyText.FlyTextCreated += this.OnFlyText;
        this.receiveHook.Enable();
    }

    internal Configuration Config { get; }

    internal BuffWatcher DamageBuffs { get; } = new(BuffCatalog.All, Data);

    internal BuffWatcher Mitigation { get; } = new(MitigationCatalog.All, Data);

    private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    public void Dispose()
    {
        this.receiveHook.Dispose();
        FlyText.FlyTextCreated -= this.OnFlyText;
        Framework.Update -= this.OnUpdate;
        ClientState.TerritoryChanged -= this.OnTerritoryChanged;
        PluginInterface.UiBuilder.OpenMainUi -= this.configWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi -= this.configWindow.Toggle;
        PluginInterface.UiBuilder.Draw -= this.OnDraw;
        Commands.RemoveHandler(Command);
        this.windows.RemoveAllWindows();
    }

    internal CheckMode ModeOf(BuffWatcher watcher) =>
        watcher == this.Mitigation ? this.Config.MitigationMode : this.Config.Mode;

    internal List<string> HistoryOf(BuffWatcher watcher) =>
        watcher == this.Mitigation ? this.mitigationHistory : this.damageHistory;

    internal void SetMode(BuffWatcher watcher, CheckMode mode)
    {
        if (watcher == this.Mitigation)
            this.Config.MitigationMode = mode;
        else
            this.Config.Mode = mode;
        this.Config.Save();

        // Its lines belong to the other mode.
        this.HistoryOf(watcher).Clear();
    }

    /// <summary>Shows the first three buffs in the catalog the way its current mode would.</summary>
    internal void ShowExample(BuffWatcher watcher) =>
        FlyText.AddFlyText(
            FlyTextKind.Damage, 1, 12345, 0, "Example Attack",
            this.TextFor(watcher) + this.markers.Create([watcher.Icon(0), watcher.Icon(1), watcher.Icon(2)], Now), 0xFFFFFFFF, 0, 0);

    /// <summary>What goes before the icons.</summary>
    private string TextFor(BuffWatcher watcher) =>
        this.ModeOf(watcher) == CheckMode.Misses ? this.Config.MissText : this.Config.HitText;

    private void OnDraw()
    {
        this.markers.Prune(Now);
        this.overlay.Draw(this.Config.IconHeight);
        this.windows.Draw();
    }

    private void OnTerritoryChanged(uint territory)
    {
        this.DamageBuffs.Tracker.Clear();
        this.Mitigation.Tracker.Clear();
        this.pending.Clear();
        this.markers.Clear();
        this.watchedEnemies.Clear();
    }

    private void OnUpdate(IFramework framework)
    {
        var player = Objects.LocalPlayer;
        if (player == null || ClientState.IsPvP)
            return;

        var now = Now;
        this.Observe(player, player.EntityId, now);

        if (Targets.Target is { } target && target.GameObjectId != player.GameObjectId)
            this.watchedEnemies[target.GameObjectId] = now;
        foreach (var (id, seen) in this.watchedEnemies)
        {
            if (now - seen > EnemyMemory)
                this.watchedEnemies.Remove(id);
            else
                this.ObserveEnemy(id, player.EntityId, now);
        }

        this.DamageBuffs.Tracker.Prune(now, EnemyMemory);
        this.Mitigation.Tracker.Prune(now, EnemyMemory);
    }

    private void ObserveEnemy(ulong id, uint playerId, double now)
    {
        if (Objects.SearchById(id) is IBattleChara chara)
            this.Observe(chara, playerId, now);
    }

    private void Observe(IBattleChara chara, uint playerId, double now)
    {
        var id = chara.GameObjectId;
        var character = (Character*)chara.Address;
        if (this.Config.Enabled)
            this.DamageBuffs.Observe(id, character, playerId, now);
        if (this.Config.MitigationEnabled)
            this.Mitigation.Observe(id, character, playerId, now);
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
        var player = Objects.LocalPlayer;
        if (player == null || ClientState.IsPvP || (ActionType)header->ActionType != ActionType.Action)
            return;

        if (casterEntityId == player.EntityId)
        {
            if (this.Config.Enabled)
                this.CheckOutgoing(player, header, effects, targetIds);
        }
        else if (this.Config.MitigationEnabled)
        {
            this.CheckIncoming(player, casterEntityId, header, effects, targetIds);
        }
    }

    private void CheckOutgoing(
        IBattleChara player, ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects, GameObjectId* targetIds)
    {
        var (action, isAuto) = GetAction(header->ActionId);
        if (isAuto && !this.Config.IncludeAutoAttacks)
            return;

        // Refresh now rather than trusting the last frame: a buff may have dropped earlier in this one.
        var now = Now;
        this.Observe(player, player.EntityId, now);
        var logged = false;

        for (var t = 0; t < header->NumTargets; t++)
        {
            ulong targetId = targetIds[t];
            if (targetId == player.GameObjectId)
                continue;

            var damage = ReadDamage(ref effects[t]);
            damage.RemoveAll(value => value == 0);
            if (damage.Count == 0)
                continue;

            this.watchedEnemies[targetId] = now;
            this.ObserveEnemy(targetId, player.EntityId, now);
            var found = this.FindBuffs(this.DamageBuffs, player.GameObjectId, [targetId], this.Config.WindowSeconds, now);
            if (found.Count == 0)
                continue;

            this.QueueIcons(this.DamageBuffs, found, damage, isAuto ? "" : action, now);

            // An area attack is one line in the history, however many enemies it hits.
            if (!logged)
                this.AddHistory(this.DamageBuffs, found, action);
            logged = true;
        }
    }

    private void CheckIncoming(
        IBattleChara player, uint casterEntityId, ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects, GameObjectId* targetIds)
    {
        // This sees every action by anyone nearby, so rule out the ones that didn't hit the player first.
        var index = new Span<GameObjectId>(targetIds, header->NumTargets).IndexOf((GameObjectId)player.GameObjectId);
        if (index < 0)
            return;

        var damage = ReadDamage(ref effects[index]);
        if (damage.Count == 0)
            return;

        var caster = Objects.SearchByEntityId(casterEntityId);
        if (caster is IPlayerCharacter)
            return;

        var (action, isAuto) = GetAction(header->ActionId);
        if (isAuto && !this.Config.MitigationIncludeAutoAttacks)
            return;

        var now = Now;
        if (caster != null)
            this.watchedEnemies[caster.GameObjectId] = now;

        // Bosses often attack through an invisible helper that doesn't carry debuffs like Reprisal,
        // so for those look at every enemy being watched instead of the caster.
        ulong[] enemies = caster is { IsTargetable: true }
            ? [caster.GameObjectId]
            : [.. this.watchedEnemies.Keys];

        this.Observe(player, player.EntityId, now);
        foreach (var id in enemies)
            this.ObserveEnemy(id, player.EntityId, now);

        var found = this.FindBuffs(this.Mitigation, player.GameObjectId, enemies, this.Config.MitigationWindowSeconds, now);
        if (found.Count > 0)
            this.AddHistory(this.Mitigation, found, action);

        // Mitigation used too late isn't up yet, so look again when the damage number appears.
        LateCheck? late = null;
        if (this.Config.MitigationMode == CheckMode.Misses)
        {
            var shown = found.Aggregate(0UL, (bits, f) => bits | (1UL << f.Buff));
            var active = this.Mitigation.Active(player.GameObjectId, enemies, now);
            late = new LateCheck(action, player.GameObjectId, enemies, active, shown);
        }

        if (found.Count > 0 || late != null)
            this.QueueIcons(this.Mitigation, found, damage, isAuto ? "" : action, now, late);
    }

    private static (string Name, bool IsAuto) GetAction(uint actionId)
    {
        const uint autoAttackCategory = 1;
        var action = Data.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(actionId);
        return (action?.Name.ExtractText() ?? "", action?.ActionCategory.RowId == autoAttackCategory);
    }

    /// <summary>The damage numbers of a hit. A hit that shields or mitigation fully absorbed has a 0.</summary>
    private static List<int> ReadDamage(ref ActionEffectHandler.TargetEffects target)
    {
        var damage = new List<int>();
        foreach (ref var effect in target.Effects)
        {
            // 3 = damage, 5 = blocked, 6 = parried.
            if (effect.Type is 3 or 5 or 6)
                damage.Add(effect.Value | ((effect.Param4 & 0x40) != 0 ? effect.Param3 << 16 : 0));
        }

        return damage;
    }

    /// <summary>
    /// The tracked buffs to show for a hit: ones that just ended, or in Hits mode ones that are up (Late is 0).
    /// </summary>
    private List<(int Buff, double Late)> FindBuffs(
        BuffWatcher watcher, ulong playerId, IReadOnlyCollection<ulong> enemyIds, double window, double now)
    {
        return Find([playerId]).Where(f => !watcher.Defs[f.Buff].OnTarget)
            .Concat(Find(enemyIds).Where(f => watcher.Defs[f.Buff].OnTarget))
            .Where(f => this.Config.IsTracked(watcher.Defs[f.Buff]))
            .ToList();

        IEnumerable<(int Buff, double Late)> Find(IReadOnlyCollection<ulong> ids)
        {
            if (this.ModeOf(watcher) == CheckMode.Misses)
                return watcher.Tracker.RecentlyLostAcross(ids, now, window);
            var active = watcher.Tracker.ActiveAcross(ids, now);
            return Enumerable.Range(0, watcher.Defs.Length).Where(i => (active & (1UL << i)) != 0).Select(i => (i, 0.0));
        }
    }

    private void QueueIcons(
        BuffWatcher watcher, List<(int Buff, double Late)> found, List<int> damage, string flyTextName, double now,
        LateCheck? late = null)
    {
        var hit = new PendingHit(this.TextFor(watcher), found.Select(f => watcher.Icon(f.Buff)).ToArray(), late);
        foreach (var value in damage)
            this.pending.Add(value, flyTextName, hit, now);
    }

    /// <summary>Mitigation that is up as the damage number appears, but went up after the snapshot.</summary>
    private uint[] FindLate(LateCheck late, double now)
    {
        var gained = this.Mitigation.Tracker.Gained(
            late.Active, this.Mitigation.Active(late.PlayerId, late.EnemyIds, now)) & ~late.Shown;
        var buffs = Enumerable.Range(0, this.Mitigation.Defs.Length)
            .Where(i => (gained & (1UL << i)) != 0 && this.Config.IsTracked(this.Mitigation.Defs[i]))
            .ToArray();

        // The mode may have changed since the snapshot, and the history only holds lines for the current one.
        if (buffs.Length > 0 && !late.Logged && this.Config.MitigationMode == CheckMode.Misses)
        {
            this.AddHistory(this.Mitigation, late.Action, buffs.Select(i => this.Mitigation.Defs[i].Name + " (too late)"));
            late.Logged = true;
        }

        return buffs.Select(this.Mitigation.Icon).ToArray();
    }

    private void AddHistory(BuffWatcher watcher, List<(int Buff, double Late)> found, string action)
    {
        var misses = this.ModeOf(watcher) == CheckMode.Misses;
        this.AddHistory(
            watcher, action, found.Select(f => watcher.Defs[f.Buff].Name + (misses ? $" (+{f.Late:0.00}s)" : "")));
    }

    private void AddHistory(BuffWatcher watcher, string action, IEnumerable<string> buffs)
    {
        var line = $"{DateTime.Now:HH:mm:ss}  {(action.Length == 0 ? "(unnamed)" : action)}: " +
                   string.Join(", ", buffs);
        Log.Debug("{Mode}: {Line}", this.ModeOf(watcher), line);
        var history = this.HistoryOf(watcher);
        history.Insert(0, line);
        if (history.Count > 50)
            history.RemoveAt(50);
    }

    private void OnFlyText(
        ref FlyTextKind kind, ref int val1, ref int val2, ref SeString text1, ref SeString text2,
        ref uint color, ref uint icon, ref uint damageTypeIcon, ref float yOffset, ref bool handled)
    {
        if (this.pending.IsEmpty)
            return;

        if (kind is not (FlyTextKind.Damage or FlyTextKind.DamageDh or FlyTextKind.DamageCrit or FlyTextKind.DamageCritDh
            or FlyTextKind.AutoAttackOrDot or FlyTextKind.AutoAttackOrDotDh
            or FlyTextKind.AutoAttackOrDotCrit or FlyTextKind.AutoAttackOrDotCritDh))
            return;

        // Whether damage taken is passed as a negative number is undocumented, so accept either sign.
        var now = Now;
        if (this.pending.Take(Math.Abs(val1), text1?.TextValue ?? "", now) is not { } hit)
            return;

        var icons = hit.Late == null ? hit.Icons : [.. hit.Icons, .. this.FindLate(hit.Late, now)];
        if (icons.Length == 0)
            return;

        // These kinds draw text2 as a small subtitle, and the overlay draws the icons after the text.
        // Keep whatever the game put there.
        var label = hit.Text + this.markers.Create(icons, now);
        var existing = text2?.TextValue ?? "";
        text2 = existing.Length == 0 ? label : new SeStringBuilder().Append(text2!).AddText(" " + label).Build();
    }
}
