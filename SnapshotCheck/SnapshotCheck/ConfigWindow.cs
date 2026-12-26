using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;

namespace SnapshotCheck;

public sealed class ConfigWindow : Window
{
    private const int MaxTextLength = 32;

    private readonly Plugin plugin;
    private readonly ITextureProvider textures;

    public ConfigWindow(Plugin plugin, ITextureProvider textures) : base("Snapshot Check")
    {
        this.plugin = plugin;
        this.textures = textures;
        this.Size = new Vector2(420, 560);
        this.SizeCondition = ImGuiCond.FirstUseEver;
    }

    private Configuration Config => this.plugin.Config;

    public override void Draw()
    {
        this.Slider("Icon size", this.Config.IconHeight, 12f, 64f, "%.0f", v => this.Config.IconHeight = v);
        this.TextBox("Text for misses", this.Config.MissText, v => this.Config.MissText = v);
        this.TextBox("Text for hits", this.Config.HitText, v => this.Config.HitText = v);

        if (!ImGui.BeginTabBar("tabs"))
            return;

        if (ImGui.BeginTabItem("Damage buffs"))
        {
            this.DrawDamageTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Mitigation"))
        {
            this.DrawMitigationTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("About"))
        {
            DrawAboutTab();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

    private static void DrawAboutTab()
    {
        ImGui.TextWrapped(
            "The game decides which buffs and mitigation apply to a hit at one instant, called the snapshot. " +
            "That is often earlier than when the damage number appears. This plugin checks what was active at the " +
            "snapshot and adds icons under the damage number. Damage buffs and mitigation each have their own mode, " +
            "set in their tabs.");

        Heading("Check for Misses");
        ImGui.TextWrapped(
            "Shows what you just missed. If a damage buff ended shortly before your attack snapshotted, its icon " +
            "appears under that attack. If mitigation protecting you ended shortly before an enemy hit snapshotted, " +
            "its icon appears under the damage you took. So does mitigation that went up after the snapshot, too late to " +
            "reduce the hit, even though it was active when the damage appeared. The \"Seconds after\" sliders set how recently it must have ended.");

        Heading("Check for Hits");
        ImGui.TextWrapped(
            "Shows what worked. Every damage buff that was active when your attack snapshotted appears under that " +
            "attack, and all mitigation protecting you when an enemy hit snapshotted appears under the damage you took, " +
            "even if that was 0.");

        Heading("Good to know");
        ImGui.TextWrapped(
            "Only abilities ticked in the other tabs are shown, whether you or an ally used them. Text for misses " +
            "and hits goes before the icons; leave it empty to show only icons. Damage over time, pet damage, shields " +
            "and PvP are not covered.");
    }

    private static void Heading(string text)
    {
        ImGui.Spacing();
        ImGui.TextColored(ImGuiColors.DalamudViolet, text);
        ImGui.Separator();
    }

    private void DrawDamageTab()
    {
        this.ModeButtons(this.plugin.DamageBuffs);
        ImGui.TextWrapped(this.ShowingHits(this.plugin.DamageBuffs)
            ? "Shows the damage buffs that applied to each of your attacks."
            : "Marks your attacks that landed just after a damage buff ended.");
        this.Checkbox("Enabled", this.Config.Enabled, v => this.Config.Enabled = v);
        this.WindowSlider(this.plugin.DamageBuffs, "Seconds after buff ends", this.Config.WindowSeconds, 5f, v => this.Config.WindowSeconds = v);
        this.Checkbox("Include auto-attacks", this.Config.IncludeAutoAttacks, v => this.Config.IncludeAutoAttacks = v);
        if (ImGui.Button("Show example"))
            this.plugin.ShowExample(this.plugin.DamageBuffs);

        this.DrawBuffs("Party buffs", this.plugin.DamageBuffs, BuffKind.Party);
        this.DrawBuffs("Personal buffs", this.plugin.DamageBuffs, BuffKind.Personal);
        this.DrawHistory(this.plugin.DamageBuffs);
    }

    private void DrawMitigationTab()
    {
        this.ModeButtons(this.plugin.Mitigation);
        ImGui.TextWrapped(this.ShowingHits(this.plugin.Mitigation)
            ? "Shows the mitigation, yours or an ally's, that applied to each hit you take."
            : "Marks hits that mitigation, yours or an ally's, just missed: it ended shortly before, or went up too late.");
        this.Checkbox("Enabled", this.Config.MitigationEnabled, v => this.Config.MitigationEnabled = v);
        this.WindowSlider(this.plugin.Mitigation, "Seconds after mitigation ends", this.Config.MitigationWindowSeconds, 15f, v => this.Config.MitigationWindowSeconds = v);
        this.Checkbox("Include enemy auto-attacks", this.Config.MitigationIncludeAutoAttacks, v => this.Config.MitigationIncludeAutoAttacks = v);
        if (ImGui.Button("Show example"))
            this.plugin.ShowExample(this.plugin.Mitigation);

        this.DrawBuffs("Tank", this.plugin.Mitigation, BuffKind.Tank);
        this.DrawBuffs("Healer", this.plugin.Mitigation, BuffKind.Healer);
        this.DrawBuffs("DPS", this.plugin.Mitigation, BuffKind.Dps);
        this.DrawHistory(this.plugin.Mitigation);
    }

    private bool ShowingHits(BuffWatcher watcher) => this.plugin.ModeOf(watcher) == CheckMode.Hits;

    private void ModeButtons(BuffWatcher watcher)
    {
        ModeButton("Check for Misses", CheckMode.Misses);
        ImGui.SameLine();
        ModeButton("Check for Hits", CheckMode.Hits);

        void ModeButton(string label, CheckMode mode)
        {
            var current = this.plugin.ModeOf(watcher);
            if (ImGui.RadioButton(label, current == mode) && current != mode)
                this.plugin.SetMode(watcher, mode);
        }
    }

    private void DrawHistory(BuffWatcher watcher)
    {
        var history = this.plugin.HistoryOf(watcher);

        // The part after ### keeps the header's open state when the mode changes its title.
        var title = this.ShowingHits(watcher) ? "Recent hits###history" : "Recent misses###history";
        if (!ImGui.CollapsingHeader(title, ImGuiTreeNodeFlags.DefaultOpen))
            return;
        if (history.Count == 0)
            ImGui.TextUnformatted("None yet.");
        foreach (var line in history)
            ImGui.TextUnformatted(line);
    }

    private void DrawBuffs(string header, BuffWatcher watcher, BuffKind kind)
    {
        if (!ImGui.CollapsingHeader(header))
            return;

        string? job = null;
        for (var i = 0; i < watcher.Defs.Length; i++)
        {
            var buff = watcher.Defs[i];
            if (buff.Kind != kind)
                continue;

            if (buff.Job != job)
            {
                job = buff.Job;
                Heading(job);
            }

            this.DrawBuff(buff, watcher.Icon(i));
        }

        ImGui.Spacing();
    }

    /// <summary>A checkbox, the icon, then the name. Clicking any of them toggles the buff.</summary>
    private void DrawBuff(BuffDef buff, uint icon)
    {
        var on = this.Config.IsTracked(buff);
        var clicked = ImGui.Checkbox($"##{buff.Name}", ref on);

        ImGui.SameLine();
        var texture = this.textures.GetIcon(icon, ImGui.GetFrameHeight(), out var size);
        ImGui.Image(texture.Handle, size);
        var labelClicked = ImGui.IsItemClicked();

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(buff.Name);
        labelClicked |= ImGui.IsItemClicked();

        if (labelClicked)
            on = !on;
        if (!clicked && !labelClicked)
            return;
        this.Config.BuffOverrides[buff.Name] = on;
        this.Config.Save();
    }

    private void Checkbox(string label, bool value, Action<bool> set)
    {
        if (!ImGui.Checkbox(label, ref value))
            return;
        set(value);
        this.Config.Save();
    }

    private void TextBox(string label, string value, Action<string> set)
    {
        if (ImGui.InputTextWithHint(label, "Icons only", ref value, MaxTextLength))
            set(value);
        if (ImGui.IsItemDeactivatedAfterEdit())
            this.Config.Save();
    }

    /// <summary>The time window only means something when looking for misses.</summary>
    private void WindowSlider(BuffWatcher watcher, string label, float value, float max, Action<float> set)
    {
        ImGui.BeginDisabled(this.ShowingHits(watcher));
        this.Slider(label, value, 0.1f, max, "%.1f", set);
        ImGui.EndDisabled();
    }

    private void Slider(string label, float value, float min, float max, string format, Action<float> set)
    {
        if (ImGui.SliderFloat(label, ref value, min, max, format))
            set(Math.Clamp(value, min, max));
        if (ImGui.IsItemDeactivatedAfterEdit())
            this.Config.Save();
    }
}
