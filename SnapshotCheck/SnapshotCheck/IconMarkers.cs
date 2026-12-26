using System;
using System.Collections.Generic;
using System.Linq;

namespace SnapshotCheck;

/// <summary>
/// The game's flying text can't contain status icons, so the subtitle gets a run of invisible characters
/// that identifies what to draw there.
/// </summary>
public sealed class IconMarkers
{
    private const double Lifetime = 10;

    // An ID is eight bits, written with two different widths of space.
    private const int Bits = 8;
    private const char Zero = ' ';
    private const char One = '\u3000';

    private readonly Dictionary<int, (HitIcons Icons, double Expires)> markers = [];
    private int nextId;

    public bool IsEmpty => this.markers.Count == 0;

    private static ReadOnlySpan<byte> Utf8Zero => " "u8;

    private static ReadOnlySpan<byte> Utf8One => "\u3000"u8;

    public string Create(HitIcons icons, double now)
    {
        // Hits on many enemies usually show the same icons. Sharing a marker keeps IDs from running out.
        var id = this.markers
            .Where(m => m.Value.Icons.Missed.SequenceEqual(icons.Missed) && m.Value.Icons.Applied.SequenceEqual(icons.Applied))
            .Select(m => m.Key).FirstOrDefault(-1);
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
    public HitIcons? Read(ReadOnlySpan<byte> utf8, out int prefixLength)
    {
        prefixLength = 0;
        utf8 = utf8.TrimEnd((byte)0);

        // Runs for every visible flying text on every frame, so work on the bytes from the end and stop early.
        var id = 0;
        for (var i = Bits - 1; i >= 0; i--)
        {
            if (utf8.EndsWith(Utf8One))
            {
                id |= 1 << i;
                utf8 = utf8[..^Utf8One.Length];
            }
            else if (utf8.EndsWith(Utf8Zero))
            {
                utf8 = utf8[..^Utf8Zero.Length];
            }
            else
            {
                return null;
            }
        }

        prefixLength = utf8.Length;
        return this.markers.TryGetValue(id, out var marker) ? marker.Icons : null;
    }

    public void Prune(double now)
    {
        foreach (var (id, marker) in this.markers)
        {
            if (marker.Expires < now)
                this.markers.Remove(id);
        }
    }

    public void Clear() => this.markers.Clear();
}
