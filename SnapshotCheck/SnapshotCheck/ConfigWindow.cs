using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace SnapshotCheck;

public sealed class ConfigWindow : Window
{
    private readonly Plugin plugin;

    public ConfigWindow(Plugin plugin) : base("Snapshot Check")
    {
        this.plugin = plugin;
        this.Size = new Vector2(420, 520);
        this.SizeCondition = ImGuiCond.FirstUseEver;
    }

    private Configuration Config => this.plugin.Config;

    public override void Draw()
    {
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
        ImGui.TextWrapped("Marks your attacks that landed just after a damage buff ended.");
        this.Checkbox("Enabled", this.Config.Enabled, v => this.Config.Enabled = v);
        this.Slider("Seconds after buff ends", this.Config.WindowSeconds, 0.1f, 5f, "%.1f", v => this.Config.WindowSeconds = v);
        this.Checkbox("Include auto-attacks", this.Config.IncludeAutoAttacks, v => this.Config.IncludeAutoAttacks = v);
        if (ImGui.Button("Show example"))
            this.plugin.ShowDamageExample();

        this.DrawBuffs("Party buffs", BuffCatalog.All, BuffKind.Party);
        this.DrawBuffs("Personal buffs", BuffCatalog.All, BuffKind.Personal);
        DrawHistory(this.plugin.History);
    }

    private void DrawMitigationTab()
    {
        ImGui.TextWrapped("Marks damage you took just after mitigation you used ended.");
        this.Checkbox("Enabled", this.Config.MitigationEnabled, v => this.Config.MitigationEnabled = v);
        this.Slider("Seconds after mitigation ends", this.Config.MitigationWindowSeconds, 0.1f, 15f, "%.1f", v => this.Config.MitigationWindowSeconds = v);
        this.Checkbox("Include enemy auto-attacks", this.Config.MitigationIncludeAutoAttacks, v => this.Config.MitigationIncludeAutoAttacks = v);
        if (ImGui.Button("Show example"))
            this.plugin.ShowMitigationExample();

        this.DrawBuffs("Tank", MitigationCatalog.All, BuffKind.Tank);
        this.DrawBuffs("Healer", MitigationCatalog.All, BuffKind.Healer);
        this.DrawBuffs("DPS", MitigationCatalog.All, BuffKind.Dps);
        DrawHistory(this.plugin.MitigationHistory);
    }

    private static void DrawHistory(List<string> history)
    {
        if (!ImGui.CollapsingHeader("Recent misses", ImGuiTreeNodeFlags.DefaultOpen))
            return;
        if (history.Count == 0)
            ImGui.TextUnformatted("None yet.");
        foreach (var line in history)
            ImGui.TextUnformatted(line);
    }

    private void DrawBuffs(string header, BuffDef[] buffs, BuffKind kind)
    {
        if (!ImGui.CollapsingHeader(header))
            return;
        foreach (var buff in buffs)
        {
            if (buff.Kind == kind)
                this.Checkbox(buff.Name, this.Config.IsTracked(buff), v => this.Config.BuffOverrides[buff.Name] = v);
        }
    }

    private void Checkbox(string label, bool value, Action<bool> set)
    {
        if (!ImGui.Checkbox(label, ref value))
            return;
        set(value);
        this.Config.Save();
    }

    private void Slider(string label, float value, float min, float max, string format, Action<float> set)
    {
        if (ImGui.SliderFloat(label, ref value, min, max, format))
            set(Math.Clamp(value, min, max));
        if (ImGui.IsItemDeactivatedAfterEdit())
            this.Config.Save();
    }
}
