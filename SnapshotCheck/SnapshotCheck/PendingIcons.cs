using System;
using System.Collections.Generic;

namespace SnapshotCheck;

/// <summary>The icons for one damage number.</summary>
public sealed record HitIcons(uint[] Missed, uint[] Applied)
{
    public bool IsEmpty => this.Missed.Length == 0 && this.Applied.Length == 0;
}

/// <param name="Late">Set when mitigation that is up by the time the damage appears should be added.</param>
public sealed record PendingHit(HitIcons Icons, LateCheck? Late = null);

/// <summary>What was known at the snapshot, to find mitigation that only went up after it.</summary>
/// <param name="Active">Mitigation that was up at the snapshot, as bits.</param>
/// <param name="Shown">Mitigation already marked as missed because it had just ended, as bits.</param>
public sealed record LateCheck(string Action, ulong PlayerId, ulong[] EnemyIds, ulong Active, ulong Shown)
{
    /// <summary>One attack can show several damage numbers, but gets one line in the history.</summary>
    public bool Logged { get; set; }
}

/// <summary>
/// Holds what to show for a hit until its damage number appears. The server result arrives before the
/// flying text, which waits for the attack animation to connect.
/// </summary>
public sealed class PendingIcons
{
    private const double Lifetime = 5;

    private readonly List<(int Damage, string Action, PendingHit Hit, double Expires)> pending = [];

    public bool IsEmpty => this.pending.Count == 0;

    public void Add(int damage, string action, PendingHit hit, double now) =>
        this.pending.Add((damage, action, hit, now + Lifetime));

    /// <summary>Returns and removes the oldest hit matching this damage number, or null.</summary>
    public PendingHit? Take(int damage, string flyTextName, double now)
    {
        this.pending.RemoveAll(p => p.Expires < now);
        var index = this.pending.FindIndex(p =>
            p.Damage == damage &&
            (flyTextName.Length == 0 || flyTextName.Contains(p.Action, StringComparison.OrdinalIgnoreCase)));
        if (index < 0)
            return null;

        var hit = this.pending[index].Hit;
        this.pending.RemoveAt(index);
        return hit;
    }

    public void Clear() => this.pending.Clear();
}
