namespace SnapshotCheck;

public enum BuffKind { Party, Personal, Tank, Healer, Dps }

/// <param name="StatusIds">Any of these statuses counts as the buff being up.</param>
/// <param name="OnTarget">The status sits on the enemy rather than on the player.</param>
/// <param name="OwnOnly">Only counts when the local player or their pet applied it.</param>
/// <param name="IconAction">Show the icon of this action; 0 shows the icon of the first status.</param>
public sealed record BuffDef(string Name, BuffKind Kind, uint[] StatusIds, bool OnTarget = false, bool OwnOnly = false,
    uint IconAction = 0);

public static class BuffCatalog
{
    // Status row IDs checked against game version 2026.11.25. PvP variants are left out.
    // Buffs that are consumed by an attack (Life Surge, Inner Release) are also left out:
    // they disappear because they were used, which would look like a miss.
    // At most 64 entries: the tracker stores them as bits of a ulong.
    public static readonly BuffDef[] All =
    [
        new("Searing Light", BuffKind.Party, [2703]),
        new("Battle Litany", BuffKind.Party, [786]),
        new("Brotherhood", BuffKind.Party, [1185]),
        new("Arcane Circle", BuffKind.Party, [2599]),
        new("Embolden", BuffKind.Party, [1239, 1297]),
        new("Starry Muse", BuffKind.Party, [3685]),
        new("Divination", BuffKind.Party, [1878]),
        new("Battle Voice", BuffKind.Party, [141]),
        new("Radiant Finale", BuffKind.Party, [2964]),
        new("Technical Finish", BuffKind.Party, [1822]),
        new("Standard Finish", BuffKind.Party, [1821, 2105]),
        new("Devilment", BuffKind.Party, [1825]),
        new("The Balance", BuffKind.Party, [3887]),
        new("The Spear", BuffKind.Party, [3889]),
        new("Chain Stratagem", BuffKind.Party, [1221], OnTarget: true),
        new("Dokumori", BuffKind.Party, [3849], OnTarget: true),

        new("Medicated", BuffKind.Personal, [49]),
        new("Fight or Flight", BuffKind.Personal, [76]),
        new("No Mercy", BuffKind.Personal, [1831]),
        new("Raging Strikes", BuffKind.Personal, [125]),
        new("Riddle of Fire", BuffKind.Personal, [1181]),
        new("Lance Charge", BuffKind.Personal, [1864]),
        new("Surging Tempest", BuffKind.Personal, [2677]),
        new("Trick Attack", BuffKind.Personal, [3254], OnTarget: true, OwnOnly: true),
        new("Kunai's Bane", BuffKind.Personal, [3906], OnTarget: true, OwnOnly: true),
    ];
}
