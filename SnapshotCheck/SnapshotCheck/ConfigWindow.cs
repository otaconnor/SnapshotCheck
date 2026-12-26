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
    private bool colorChanged;

    public ConfigWindow(Plugin plugin, ITextureProvider textures) : base("Will it Kill? - Snapshot Checker")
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
        this.ColorPicker("Color for misses", this.Config.MissColor, v => this.Config.MissColor = v);
        this.TextBox("Text for hits", this.Config.HitText, v => this.Config.HitText = v);
        this.ColorPicker("Color for hits", this.Config.HitColor, v => this.Config.HitColor = v);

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
            "snapshot and adds icons under the damage number. Each check below can be turned on or off " +
            "separately for damage buffs and mitigation, in their tabs. With both on, misses come first.");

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
            "and hits goes before the icons; leave it empty to show only icons. Text uses the game's color until you " +
            "pick one. Damage over time, pet damage, shields " +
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
        this.Checkbox("Check for Misses", this.Config.ShowMisses, v => this.Config.ShowMisses = v);
        Description("Marks your attacks that landed just after a damage buff ended.");
        this.Checkbox("Check for Hits", this.Config.ShowHits, v => this.Config.ShowHits = v);
        Description("Shows the damage buffs that applied to each of your attacks.");
        this.WindowSlider(this.plugin.DamageBuffs, "Seconds after buff ends", this.Config.WindowSeconds, 5f, v => this.Config.WindowSeconds = v);
        this.Checkbox("Include auto-attacks", this.Config.IncludeAutoAttacks, v => this.Config.IncludeAutoAttacks = v);
        this.ExampleButton(this.plugin.DamageBuffs);

        this.DrawBuffs("Party buffs", this.plugin.DamageBuffs, BuffKind.Party);
        this.DrawBuffs("Personal buffs", this.plugin.DamageBuffs, BuffKind.Personal);
        this.DrawHistory(this.plugin.DamageBuffs);
    }

    private void DrawMitigationTab()
    {
        this.Checkbox("Check for Misses", this.Config.MitigationShowMisses, v => this.Config.MitigationShowMisses = v);
        Description("Marks hits that mitigation, yours or an ally's, just missed: it ended shortly before, or went up too late.");
        this.Checkbox("Check for Hits", this.Config.MitigationShowHits, v => this.Config.MitigationShowHits = v);
        Description("Shows the mitigation, yours or an ally's, that applied to each hit you take.");
        this.WindowSlider(this.plugin.Mitigation, "Seconds after mitigation ends", this.Config.MitigationWindowSeconds, 15f, v => this.Config.MitigationWindowSeconds = v);
        this.Checkbox("Include enemy auto-attacks", this.Config.MitigationIncludeAutoAttacks, v => this.Config.MitigationIncludeAutoAttacks = v);
        this.ExampleButton(this.plugin.Mitigation);

        this.DrawBuffs("Tank", this.plugin.Mitigation, BuffKind.Tank);
        this.DrawBuffs("Healer", this.plugin.Mitigation, BuffKind.Healer);
        this.DrawBuffs("DPS", this.plugin.Mitigation, BuffKind.Dps);
        this.DrawHistory(this.plugin.Mitigation);
    }

    private static void Description(string text)
    {
        ImGui.Indent();
        ImGui.TextWrapped(text);
        ImGui.Unindent();
    }

    private void ExampleButton(BuffWatcher watcher)
    {
        ImGui.BeginDisabled(!this.plugin.IsEnabled(watcher));
        if (ImGui.Button("Show example"))
            this.plugin.ShowExample(watcher);
        ImGui.EndDisabled();
    }

    private void DrawHistory(BuffWatcher watcher)
    {
        var history = this.plugin.HistoryOf(watcher);

        if (!ImGui.CollapsingHeader("Recent results", ImGuiTreeNodeFlags.DefaultOpen))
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

    /// <summary>A color button that opens a color wheel. Null means the game's own color.</summary>
    private void ColorPicker(string label, uint? value, Action<uint?> set)
    {
        var color = value is { } custom ? ImGui.ColorConvertU32ToFloat4(custom) : Vector4.One;
        var rgb = new Vector3(color.X, color.Y, color.Z);
        if (ImGui.ColorEdit3(label, ref rgb, ImGuiColorEditFlags.PickerHueWheel | ImGuiColorEditFlags.NoInputs))
        {
            set(ImGui.ColorConvertFloat4ToU32(new Vector4(rgb, 1)));
            this.colorChanged = true;
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(value == null);
        if (ImGui.SmallButton($"Use game color##{label}"))
        {
            set(null);
            this.colorChanged = true;
        }

        ImGui.EndDisabled();

        // Changes arrive on every frame of a drag, so save once it ends.
        if (this.colorChanged && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            this.colorChanged = false;
            this.Config.Save();
        }
    }

    /// <summary>The time window only means something when looking for misses.</summary>
    private void WindowSlider(BuffWatcher watcher, string label, float value, float max, Action<float> set)
    {
        ImGui.BeginDisabled(!this.plugin.ModesOf(watcher).Misses);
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
