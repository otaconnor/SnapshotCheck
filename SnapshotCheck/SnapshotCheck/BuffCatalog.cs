namespace SnapshotCheck;

public enum BuffKind { Party, Personal, Tank, Healer, Dps }

/// <param name="Job">Heading in the settings. Entries with the same kind and job must be next to each other.</param>
/// <param name="StatusIds">Any of these statuses counts as the buff being up.</param>
/// <param name="OnTarget">The status sits on the enemy rather than on the player.</param>
/// <param name="OwnOnly">Only counts when the local player applied it, for debuffs that only help whoever applied them.</param>
/// <param name="IconAction">Show the icon of this action; 0 shows the icon of the first status.</param>
/// <param name="Slot">Buffs with the same slot replace each other, so losing one to another is not a miss.</param>
public sealed record BuffDef(
    string Name, BuffKind Kind, string Job, uint[] StatusIds, bool OnTarget = false, bool OwnOnly = false,
    uint IconAction = 0, string? Slot = null);

public static class BuffCatalog
{
    // Status row IDs checked against game version 2026.11.25. PvP variants are left out.
    // Buffs that are consumed by an attack (Life Surge, Inner Release) are also left out:
    // they disappear because they were used, which would look like a miss.
    // At most 64 entries: the tracker stores them as bits of a ulong.
    public static readonly BuffDef[] All =
    [
        new("Chain Stratagem", BuffKind.Party, "Scholar", [1221], OnTarget: true),
        new("Divination", BuffKind.Party, "Astrologian", [1878]),
        new("The Balance", BuffKind.Party, "Astrologian", [3887]),
        new("The Spear", BuffKind.Party, "Astrologian", [3889]),
        new("Brotherhood", BuffKind.Party, "Monk", [1185]),
        new("Battle Litany", BuffKind.Party, "Dragoon", [786]),
        new("Dokumori", BuffKind.Party, "Ninja", [3849], OnTarget: true),
        new("Arcane Circle", BuffKind.Party, "Reaper", [2599]),
        new("Battle Voice", BuffKind.Party, "Bard", [141]),
        new("Radiant Finale", BuffKind.Party, "Bard", [2964]),
        new("Standard Finish", BuffKind.Party, "Dancer", [1821, 2105]),
        new("Technical Finish", BuffKind.Party, "Dancer", [1822]),
        new("Devilment", BuffKind.Party, "Dancer", [1825]),
        new("Searing Light", BuffKind.Party, "Summoner", [2703]),
        new("Embolden", BuffKind.Party, "Red Mage", [1239, 1297]),
        new("Starry Muse", BuffKind.Party, "Pictomancer", [3685]),

        new("Medicated", BuffKind.Personal, "All Jobs", [49]),
        new("Fight or Flight", BuffKind.Personal, "Paladin", [76]),
        new("Surging Tempest", BuffKind.Personal, "Warrior", [2677]),
        new("No Mercy", BuffKind.Personal, "Gunbreaker", [1831]),
        new("Riddle of Fire", BuffKind.Personal, "Monk", [1181]),
        new("Lance Charge", BuffKind.Personal, "Dragoon", [1864]),
        new("Trick Attack", BuffKind.Personal, "Ninja", [3254], OnTarget: true, OwnOnly: true),
        new("Kunai's Bane", BuffKind.Personal, "Ninja", [3906], OnTarget: true, OwnOnly: true),
        new("Raging Strikes", BuffKind.Personal, "Bard", [125]),
    ];
}
