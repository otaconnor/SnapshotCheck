using System;
using System.Collections.Generic;

namespace SnapshotCheck;

/// <summary>
/// Holds the icons, and the text before them, for a hit until its damage number appears. The server result arrives before the
/// flying text, which waits for the attack animation to connect.
/// </summary>
public sealed class PendingIcons
{
    private const double Lifetime = 5;

    private readonly List<(int Damage, string Action, string Text, uint[] Icons, double Expires)> pending = [];

    public bool IsEmpty => this.pending.Count == 0;

    public void Add(int damage, string action, string text, uint[] icons, double now) =>
        this.pending.Add((damage, action, text, icons, now + Lifetime));

    /// <summary>Returns and removes the text and icons for the oldest hit matching this damage number, or null.</summary>
    public (string Text, uint[] Icons)? Take(int damage, string flyTextName, double now)
    {
        this.pending.RemoveAll(p => p.Expires < now);
        var index = this.pending.FindIndex(p =>
            p.Damage == damage &&
            (flyTextName.Length == 0 || flyTextName.Contains(p.Action, StringComparison.OrdinalIgnoreCase)));
        if (index < 0)
            return null;

        var hit = this.pending[index];
        this.pending.RemoveAt(index);
        return (hit.Text, hit.Icons);
    }

    public void Clear() => this.pending.Clear();
}
