using System;
using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace SnapshotCheck;

/// <summary>Draws text and icons over the marked subtitles, following each one as it moves, scales and fades.</summary>
public sealed unsafe class IconOverlay(
    IGameGui gameGui, ITextureProvider textures, IFontAtlas fonts, IconMarkers markers, Configuration config) : IDisposable
{
    private const int MaxDepth = 16;
    private const float TextGap = 4;
    private const float GroupGap = 8;

    /// <summary>The font the game uses for these subtitles.</summary>
    private readonly IFontHandle font = fonts.NewGameFontHandle(new GameFontStyle(GameFontFamilyAndSize.Axis18));

    public void Dispose() => this.font.Dispose();

    public void Draw()
    {
        if (markers.IsEmpty)
            return;

        var addon = (AtkUnitBase*)gameGui.GetAddonByName("_FlyText").Address;
        if (addon == null || !addon->IsVisible || addon->RootNode == null)
            return;

        using (this.font.Push())
            this.Visit(addon->RootNode, 1, 1, 0);
    }

    private void Visit(AtkResNode* node, float parentScale, float parentAlpha, int depth)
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
                this.DrawSubtitle((AtkTextNode*)node, scale, alpha);

            // A component's nodes hang off its own manager, not off ChildNode.
            if ((ushort)node->Type >= 1000)
            {
                var component = ((AtkComponentNode*)node)->Component;
                if (component != null)
                    this.Visit(component->UldManager.RootNode, scale, alpha, depth + 1);
            }
            else
            {
                this.Visit(node->ChildNode, scale, alpha, depth + 1);
            }
        }
    }

    private void DrawSubtitle(AtkTextNode* node, float scale, float alpha)
    {
        var text = node->NodeText.AsSpan();
        if (markers.Read(text, out var prefixLength) is not { } icons)
            return;

        // Whatever the game itself put in the subtitle comes first.
        var x = node->ScreenX;
        if (prefixLength > 0)
            x += (MeasureWidth(node, text[..prefixLength]) + TextGap) * scale;

        // Icons are centered on the subtitle up to the default size. Larger ones only grow downwards, because the
        // damage number is right above.
        var centeredHeight = Math.Min(config.IconHeight, Configuration.DefaultIconHeight);
        var position = ImGuiHelpers.MainViewport.Pos +
                       new Vector2(x, node->ScreenY + ((node->Height - centeredHeight) * scale / 2));

        this.DrawGroup(node, config.MissText, config.MissColor, icons.Missed, ref position, scale, alpha);
        this.DrawGroup(node, config.HitText, config.HitColor, icons.Applied, ref position, scale, alpha);
    }

    /// <summary>Draws text followed by icons, and moves <paramref name="position"/> past them.</summary>
    private void DrawGroup(
        AtkTextNode* node, string text, uint? color, uint[] icons, ref Vector2 position, float scale, float alpha)
    {
        if (icons.Length == 0)
            return;

        var drawList = ImGui.GetBackgroundDrawList(ImGuiHelpers.MainViewport);
        var height = config.IconHeight * scale;
        if (!string.IsNullOrWhiteSpace(text))
        {
            // Match the size the game would draw it at.
            var width = MeasureWidth(node, Encoding.UTF8.GetBytes(text)) * scale;
            var unscaled = ImGui.CalcTextSize(text);
            var ratio = width / unscaled.X;
            var fill = color is { } custom ? ImGui.ColorConvertU32ToFloat4(custom) : ToVector(node->TextColor);
            var edge = color == null ? ToVector(node->EdgeColor) : new Vector4(0, 0, 0, 1);
            DrawOutlined(
                drawList, text, position + new Vector2(0, (height - (unscaled.Y * ratio)) / 2),
                ImGui.GetFontSize() * ratio, scale, Fade(fill, alpha), Fade(edge, alpha));
            position.X += width + (TextGap * scale);
        }

        var tint = Fade(Vector4.One, alpha);
        foreach (var icon in icons)
        {
            var texture = textures.GetIcon(icon, height, out var size);
            drawList.AddImage(texture.Handle, position, position + size, Vector2.Zero, Vector2.One, tint);
            position.X += size.X + (2 * scale);
        }

        position.X += GroupGap * scale;
    }

    private static void DrawOutlined(
        ImDrawListPtr drawList, string text, Vector2 position, float fontSize, float thickness, uint fill, uint edge)
    {
        var font = ImGui.GetFont();
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                if (x != 0 || y != 0)
                    drawList.AddText(font, fontSize, position + (new Vector2(x, y) * thickness), edge, text);
            }
        }

        drawList.AddText(font, fontSize, position, fill, text);
    }

    /// <summary>How wide the game would draw this text, before scaling.</summary>
    private static float MeasureWidth(AtkTextNode* node, ReadOnlySpan<byte> utf8)
    {
        var terminated = new byte[utf8.Length + 1];
        utf8.CopyTo(terminated);
        ushort width = 0, unused = 0;
        fixed (byte* pointer = terminated)
            node->GetTextDrawSize(&width, &unused, pointer, 0, -1, false);
        return width;
    }

    private static Vector4 ToVector(ByteColor color) => new Vector4(color.R, color.G, color.B, color.A) / 255f;

    private static uint Fade(Vector4 color, float alpha) =>
        ImGui.ColorConvertFloat4ToU32(color with { W = color.W * alpha });
}
