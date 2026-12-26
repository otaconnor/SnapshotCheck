using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;

namespace SnapshotCheck;

public sealed class ConfigWindow : Window
{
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

    private bool ShowingHits => this.Config.Mode == CheckMode.Hits;

    public override void Draw()
    {
        this.ModeButton("Check for Misses", CheckMode.Misses);
        ImGui.SameLine();
        this.ModeButton("Check for Hits", CheckMode.Hits);
        this.Slider("Icon size", this.Config.IconHeight, 12f, 64f, "%.0f", v => this.Config.IconHeight = v);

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

        ImGui.EndTabBar();
    }

    private void DrawDamageTab()
    {
        ImGui.TextWrapped(this.ShowingHits
            ? "Shows the damage buffs that applied to each of your attacks."
            : "Marks your attacks that landed just after a damage buff ended.");
        this.Checkbox("Enabled", this.Config.Enabled, v => this.Config.Enabled = v);
        this.WindowSlider("Seconds after buff ends", this.Config.WindowSeconds, 5f, v => this.Config.WindowSeconds = v);
        this.Checkbox("Include auto-attacks", this.Config.IncludeAutoAttacks, v => this.Config.IncludeAutoAttacks = v);
        if (ImGui.Button("Show example"))
            this.plugin.ShowExample(this.plugin.DamageBuffs);

        this.DrawBuffs("Party buffs", this.plugin.DamageBuffs, BuffKind.Party);
        this.DrawBuffs("Personal buffs", this.plugin.DamageBuffs, BuffKind.Personal);
        this.DrawHistory(this.plugin.History);
    }

    private void DrawMitigationTab()
    {
        ImGui.TextWrapped(this.ShowingHits
            ? "Shows which of your mitigation applied to each hit you take."
            : "Marks damage you took just after mitigation you used ended.");
        this.Checkbox("Enabled", this.Config.MitigationEnabled, v => this.Config.MitigationEnabled = v);
        this.WindowSlider("Seconds after mitigation ends", this.Config.MitigationWindowSeconds, 15f, v => this.Config.MitigationWindowSeconds = v);
        this.Checkbox("Include enemy auto-attacks", this.Config.MitigationIncludeAutoAttacks, v => this.Config.MitigationIncludeAutoAttacks = v);
        if (ImGui.Button("Show example"))
            this.plugin.ShowExample(this.plugin.Mitigation);

        this.DrawBuffs("Tank", this.plugin.Mitigation, BuffKind.Tank);
        this.DrawBuffs("Healer", this.plugin.Mitigation, BuffKind.Healer);
        this.DrawBuffs("DPS", this.plugin.Mitigation, BuffKind.Dps);
        this.DrawHistory(this.plugin.MitigationHistory);
    }

    private void ModeButton(string label, CheckMode mode)
    {
        if (ImGui.RadioButton(label, this.Config.Mode == mode) && this.Config.Mode != mode)
            this.plugin.SetMode(mode);
    }

    private void DrawHistory(List<string> history)
    {
        // The part after ### keeps the header's open state when the mode changes its title.
        var title = this.ShowingHits ? "Recent hits###history" : "Recent misses###history";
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
                ImGui.Spacing();
                ImGui.TextColored(ImGuiColors.DalamudViolet, job);
                ImGui.Separator();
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
        var texture = this.textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty();
        var height = ImGui.GetFrameHeight();
        ImGui.Image(texture.Handle, new Vector2(height * texture.Width / texture.Height, height));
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

    /// <summary>The time window only means something when looking for misses.</summary>
    private void WindowSlider(string label, float value, float max, Action<float> set)
    {
        ImGui.BeginDisabled(this.ShowingHits);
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
