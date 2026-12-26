using System.Numerics;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;

namespace SnapshotCheck;

internal static class IconTextures
{
    /// <summary>Gets a game icon and its size at the given height: status icons are 3:4, action icons are square.</summary>
    public static IDalamudTextureWrap GetIcon(this ITextureProvider textures, uint icon, float height, out Vector2 size)
    {
        var texture = textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty();
        size = new Vector2(height * texture.Width / texture.Height, height);
        return texture;
    }
}
