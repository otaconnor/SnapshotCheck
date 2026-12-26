namespace SnapshotCheck;

public static class MitigationCatalog
{
    // Status and action row IDs checked against game version 2026.11.25.
    // Counts whoever applied it, since allies' mitigation protects the player just the same.
    // Left out on purpose:
    //  - Pure shields (The Blackest Night, Shake It Off, Divine Veil...): they vanish because damage used them up,
    //    which would look like a miss.
    //  - Short bonus effects that two abilities share: Knight's Resolve (Holy Sheltron, Intervention) and
    //    Stem the Flow (Bloodwhetting, Nascent Flash). They can't be told apart, and never outlast the main effect.
    // Some abilities list several statuses because levels or traits change which one is applied, or because a short
    // bonus effect rides along; the ability only counts as gone once all of them are.
    // At most 64 entries, as in BuffCatalog.
    public static readonly BuffDef[] All =
    [
        Mit("Rampart", BuffKind.Tank, "Role Actions", 7531, [1191, 71, 1978, 4168]),
        Mit("Reprisal", BuffKind.Tank, "Role Actions", 7535, [1193, 753, 2101], onTarget: true),
        Mit("Sentinel", BuffKind.Tank, "Paladin", 17, [74]),
        Mit("Guardian", BuffKind.Tank, "Paladin", 36920, [3829]),
        Mit("Bulwark", BuffKind.Tank, "Paladin", 22, [77]),
        Mit("Sheltron", BuffKind.Tank, "Paladin", 3542, [1856, 728]),
        Mit("Holy Sheltron", BuffKind.Tank, "Paladin", 25746, [2674]),
        Mit("Intervention", BuffKind.Tank, "Paladin", 7382, [1174, 2020]),
        Mit("Passage of Arms", BuffKind.Tank, "Paladin", 7385, [1175, 1176]),
        Mit("Hallowed Ground", BuffKind.Tank, "Paladin", 30, [82, 1302]),
        Mit("Vengeance", BuffKind.Tank, "Warrior", 44, [89]),
        Mit("Damnation", BuffKind.Tank, "Warrior", 36923, [3832]),
        Mit("Raw Intuition", BuffKind.Tank, "Warrior", 3551, [735]),
        Mit("Bloodwhetting", BuffKind.Tank, "Warrior", 25751, [2678]),
        // The status on the ally it protects is called Nascent Glint.
        Mit("Nascent Flash", BuffKind.Tank, "Warrior", 16464, [1858, 2062]),
        Mit("Thrill of Battle", BuffKind.Tank, "Warrior", 40, [87, 3185]),
        Mit("Holmgang", BuffKind.Tank, "Warrior", 43, [409]),
        Mit("Shadow Wall", BuffKind.Tank, "Dark Knight", 3636, [747]),
        Mit("Shadowed Vigil", BuffKind.Tank, "Dark Knight", 36927, [3835]),
        Mit("Dark Mind", BuffKind.Tank, "Dark Knight", 3634, [746]),
        Mit("Oblation", BuffKind.Tank, "Dark Knight", 25754, [2682]),
        Mit("Dark Missionary", BuffKind.Tank, "Dark Knight", 16471, [1894, 2171]),
        Mit("Nebula", BuffKind.Tank, "Gunbreaker", 16148, [1834]),
        Mit("Great Nebula", BuffKind.Tank, "Gunbreaker", 36935, [3838]),
        Mit("Camouflage", BuffKind.Tank, "Gunbreaker", 16140, [1832]),
        Mit("Heart of Stone", BuffKind.Tank, "Gunbreaker", 16161, [1840]),
        Mit("Heart of Corundum", BuffKind.Tank, "Gunbreaker", 25758, [2683, 2684, 4295]),
        Mit("Heart of Light", BuffKind.Tank, "Gunbreaker", 16160, [1839, 2000]),
        Mit("Superbolide", BuffKind.Tank, "Gunbreaker", 16152, [1836]),

        Mit("Temperance", BuffKind.Healer, "White Mage", 16536, [1873, 1872, 3985]),
        Mit("Aquaveil", BuffKind.Healer, "White Mage", 25861, [2708]),
        Mit("Sacred Soil", BuffKind.Healer, "Scholar", 188, [299, 2638]),
        Mit("Fey Illumination", BuffKind.Healer, "Scholar", 16538, [317, 1875]),
        Mit("Expedient", BuffKind.Healer, "Scholar", 25868, [2711]),
        Mit("Collective Unconscious", BuffKind.Healer, "Astrologian", 3613, [849]),
        Mit("Exaltation", BuffKind.Healer, "Astrologian", 25873, [2717]),
        Mit("The Bole", BuffKind.Healer, "Astrologian", 0, [3890]),
        Mit("Sun Sign", BuffKind.Healer, "Astrologian", 37031, [3896]),
        Mit("Kerachole", BuffKind.Healer, "Sage", 24298, [2618], slot: "Kerachole"),
        Mit("Taurochole", BuffKind.Healer, "Sage", 24303, [2619], slot: "Kerachole"),
        Mit("Holos", BuffKind.Healer, "Sage", 24310, [3003]),

        Mit("Feint", BuffKind.Dps, "Role Actions", 7549, [1195], onTarget: true),
        Mit("Addle", BuffKind.Dps, "Role Actions", 7560, [1203, 1988], onTarget: true),
        Mit("Riddle of Earth", BuffKind.Dps, "Monk", 7394, [1179, 2008]),
        Mit("Troubadour", BuffKind.Dps, "Bard", 7405, [1934]),
        Mit("Tactician", BuffKind.Dps, "Machinist", 16889, [1951, 2177]),
        Mit("Dismantle", BuffKind.Dps, "Machinist", 2887, [860], onTarget: true),
        Mit("Shield Samba", BuffKind.Dps, "Dancer", 16012, [1826]),
        Mit("Magick Barrier", BuffKind.Dps, "Red Mage", 25857, [2707, 3240]),
    ];

    private static BuffDef Mit(
        string name, BuffKind kind, string job, uint action, uint[] statuses, bool onTarget = false,
        string? slot = null) =>
        new(name, kind, job, statuses, OnTarget: onTarget, IconAction: action, Slot: slot);
}
