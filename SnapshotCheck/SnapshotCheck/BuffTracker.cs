using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace SnapshotCheck;

/// <summary>Remembers when each buff was last lost, per actor. Buffs are bit positions; times are seconds.</summary>
public sealed class BuffTracker
{
    // If an actor went unobserved for longer than this, we can't say when a buff ended, so we don't guess.
    private const double MaxGap = 0.5;

    private sealed class ActorState
    {
        public ulong Active;
        public double LastSeen;
        public readonly double[] LostAt = Enumerable.Repeat(double.NegativeInfinity, 64).ToArray();
    }

    private readonly Dictionary<ulong, ActorState> actors = [];

    /// <summary>For each buff, itself and the buffs that replace it, as bits.</summary>
    private readonly ulong[] sameSlot = Enumerable.Range(0, 64).Select(i => 1UL << i).ToArray();

    public BuffTracker(params BuffDef[] defs)
    {
        for (var i = 0; i < defs.Length; i++)
        {
            for (var j = 0; j < defs.Length; j++)
            {
                if (defs[i].Slot != null && defs[i].Slot == defs[j].Slot)
                    this.sameSlot[i] |= 1UL << j;
            }
        }
    }

    public void Observe(ulong actorId, ulong active, double now)
    {
        if (!this.actors.TryGetValue(actorId, out var state))
        {
            state = new ActorState();
            this.actors[actorId] = state;
        }
        else if (now - state.LastSeen <= MaxGap)
        {
            for (var lost = state.Active & ~active; lost != 0; lost &= lost - 1)
                state.LostAt[BitOperations.TrailingZeroCount(lost)] = now;
        }

        state.Active = active;
        state.LastSeen = now;
    }

    /// <summary>Buffs that are down now but were lost no more than <paramref name="window"/> seconds ago.</summary>
    public List<(int Buff, double Late)> RecentlyLost(ulong actorId, double now, double window)
    {
        var result = new List<(int, double)>();
        if (!this.actors.TryGetValue(actorId, out var state))
            return result;

        for (var i = 0; i < 64; i++)
        {
            var late = now - state.LostAt[i];
            if ((state.Active & (1UL << i)) == 0 && late <= window)
                result.Add((i, late));
        }

        return result;
    }

    /// <summary>Buffs that are up now on at least one of the actors, as bits.</summary>
    public ulong ActiveAcross(IReadOnlyCollection<ulong> actorIds, double now)
    {
        var active = 0UL;
        foreach (var id in actorIds)
        {
            // Skip actors that are no longer being observed, such as a defeated enemy.
            if (this.actors.TryGetValue(id, out var state) && now - state.LastSeen <= MaxGap)
                active |= state.Active;
        }

        return active;
    }

    /// <summary>
    /// <see cref="RecentlyLost"/> when any of several actors could have carried the buff: it must be down on all of them,
    /// and not replaced by another buff.
    /// </summary>
    public List<(int Buff, double Late)> RecentlyLostAcross(IReadOnlyCollection<ulong> actorIds, double now, double window)
    {
        var active = this.ActiveAcross(actorIds, now);
        return actorIds.SelectMany(id => this.RecentlyLost(id, now, window))
            .Where(l => (active & this.sameSlot[l.Buff]) == 0)
            .GroupBy(l => l.Buff)
            .Select(g => (g.Key, g.Min(l => l.Late)))
            .ToList();
    }

    /// <summary>
    /// Buffs in <paramref name="current"/> that were not in <paramref name="before"/>, as bits. One that replaced a
    /// buff in <paramref name="before"/> is left out.
    /// </summary>
    public ulong Gained(ulong before, ulong current)
    {
        var gained = 0UL;
        for (var added = current & ~before; added != 0; added &= added - 1)
        {
            var buff = BitOperations.TrailingZeroCount(added);
            if ((before & this.sameSlot[buff]) == 0)
                gained |= 1UL << buff;
        }

        return gained;
    }

    public void Prune(double now, double maxAge)
    {
        foreach (var (id, state) in this.actors)
        {
            if (now - state.LastSeen > maxAge)
                this.actors.Remove(id);
        }
    }

    public void Clear() => this.actors.Clear();
}
