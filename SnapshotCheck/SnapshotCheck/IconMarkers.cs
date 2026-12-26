using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SnapshotCheck;

/// <summary>
/// The game's flying text can't contain status icons, so the subtitle gets a run of invisible characters
/// that both leaves room for the icons and identifies which icons to draw there.
/// </summary>
public sealed class IconMarkers
{
    public const double Lifetime = 10;

    // An ID is eight bits, written with two different widths of space.
    private const int Bits = 8;
    private const char Zero = ' ';
    private const char One = '\u3000';

    private readonly Dictionary<int, (uint[] Icons, double Expires)> markers = [];
    private int nextId;

    public bool IsEmpty => this.markers.Count == 0;

    public string Create(uint[] icons, double now)
    {
        // Hits on many enemies usually show the same icons. Sharing a marker keeps IDs from running out.
        var id = this.markers.Where(m => m.Value.Icons.SequenceEqual(icons)).Select(m => m.Key).FirstOrDefault(-1);
        if (id < 0)
        {
            id = this.nextId;
            this.nextId = (id + 1) % (1 << Bits);
        }

        this.markers[id] = (icons, now + Lifetime);
        return string.Create(Bits, id, (chars, value) =>
        {
            for (var i = 0; i < chars.Length; i++)
                chars[i] = (value & (1 << i)) == 0 ? Zero : One;
        });
    }

    /// <summary>
    /// Finds the icons for text ending in a marker. <paramref name="prefixLength"/> is the byte length of the
    /// visible text before it.
    /// </summary>
    public uint[]? Read(ReadOnlySpan<byte> utf8, out int prefixLength)
    {
        prefixLength = 0;
        utf8 = utf8.TrimEnd((byte)0);
        if (utf8.Length < Bits)
            return null;

        var text = Encoding.UTF8.GetString(utf8);
        if (text.Length < Bits)
            return null;

        var id = 0;
        for (var i = 0; i < Bits; i++)
        {
            var c = text[text.Length - Bits + i];
            if (c == One)
                id |= 1 << i;
            else if (c != Zero)
                return null;
        }

        prefixLength = utf8.Length - Encoding.UTF8.GetByteCount(text.AsSpan(text.Length - Bits));
        return this.markers.TryGetValue(id, out var marker) ? marker.Icons : null;
    }

    public void Prune(double now)
    {
        foreach (var id in this.markers.Where(m => m.Value.Expires < now).Select(m => m.Key).ToArray())
            this.markers.Remove(id);
    }

    public void Clear() => this.markers.Clear();
}
