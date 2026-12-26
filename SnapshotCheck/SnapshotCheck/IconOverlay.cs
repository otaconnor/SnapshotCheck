using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace SnapshotCheck;

/// <summary>Draws icons over the marked subtitles, following each one as it moves, scales and fades.</summary>
public sealed unsafe class IconOverlay(IGameGui gameGui, ITextureProvider textures, IconMarkers markers)
{
    private const int MaxDepth = 16;
    private const float TextGap = 4;

    public void Draw(float iconHeight)
    {
        if (markers.IsEmpty)
            return;

        var addon = (AtkUnitBase*)gameGui.GetAddonByName("_FlyText").Address;
        if (addon != null && addon->IsVisible && addon->RootNode != null)
            this.Visit(addon->RootNode, 1, 1, iconHeight, 0);
    }

    private void Visit(AtkResNode* node, float parentScale, float parentAlpha, float iconHeight, int depth)
    {
        if (depth > MaxDepth)
            return;

        // Siblings are linked from last to first.
        for (; node != null; node = node->PrevSiblingNode)
        {
            if (!node->IsVisible())
                continue;

            var scale = parentScale * node->ScaleX;
            var alpha = parentAlpha * (node->Color.A / 255f);

            if (node->Type == NodeType.Text)
                this.DrawIcons((AtkTextNode*)node, scale, alpha, iconHeight);

            // A component's nodes hang off its own manager, not off ChildNode.
            if ((ushort)node->Type >= 1000)
            {
                var component = ((AtkComponentNode*)node)->Component;
                if (component != null)
                    this.Visit(component->UldManager.RootNode, scale, alpha, iconHeight, depth + 1);
            }
            else
            {
                this.Visit(node->ChildNode, scale, alpha, iconHeight, depth + 1);
            }
        }
    }

    private void DrawIcons(AtkTextNode* node, float scale, float alpha, float iconHeight)
    {
        var text = node->NodeText.AsSpan();
        if (markers.Read(text, out var prefixLength) is not { } icons)
            return;

        var x = node->ScreenX;
        if (prefixLength > 0)
        {
            // Measure only the visible text: the marker's own width varies with its ID.
            var prefix = new byte[prefixLength + 1];
            text[..prefixLength].CopyTo(prefix);
            ushort width = 0, unused = 0;
            fixed (byte* prefixPtr = prefix)
                node->GetTextDrawSize(&width, &unused, prefixPtr, 0, -1, false);
            x += (width + TextGap) * scale;
        }

        // Icons are centered on the subtitle up to the default size. Larger ones only grow downwards, because the
        // damage number is right above.
        var height = iconHeight * scale;
        var centeredHeight = Math.Min(iconHeight, Configuration.DefaultIconHeight);
        var position = ImGuiHelpers.MainViewport.Pos +
                       new Vector2(x, node->ScreenY + ((node->Height - centeredHeight) * scale / 2));
        var tint = ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, alpha));
        var drawList = ImGui.GetBackgroundDrawList(ImGuiHelpers.MainViewport);

        foreach (var icon in icons)
        {
            var texture = textures.GetIcon(icon, height, out var size);
            drawList.AddImage(texture.Handle, position, position + size, Vector2.Zero, Vector2.One, tint);
            position.X += size.X + (2 * scale);
        }
    }
}
