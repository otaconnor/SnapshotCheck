using System;
using System.Linq;
using SnapshotCheck;

var failures = 0;
void Check(string name, bool ok)
{
    Console.WriteLine($"{(ok ? "pass" : "FAIL")}  {name}");
    if (!ok) failures++;
}

// Buff 0 is up until t=10, observed every 0.1s.
BuffTracker Expired()
{
    var t = new BuffTracker();
    for (var i = 95; i < 100; i++) t.Observe(1, 1, i / 10.0);
    t.Observe(1, 0, 10);
    return t;
}

var active = new BuffTracker();
active.Observe(1, 1, 9.9);
Check("hit while buff is up is not a miss", active.RecentlyLost(1, 10, 1).Count == 0);

var late = Expired().RecentlyLost(1, 10.4, 1);
Check("hit 0.4s after expiry is a miss", late.Count == 1 && late[0].Buff == 0 && Math.Abs(late[0].Late - 0.4) < 1e-6);
Check("hit exactly at the window edge is a miss", Expired().RecentlyLost(1, 11, 1).Count == 1);
Check("hit after the window is not a miss", Expired().RecentlyLost(1, 11.01, 1).Count == 0);
Check("other actors are unaffected", Expired().RecentlyLost(2, 10.4, 1).Count == 0);

var refreshed = Expired();
refreshed.Observe(1, 1, 10.2);
Check("reapplied buff is not a miss", refreshed.RecentlyLost(1, 10.4, 1).Count == 0);

var never = new BuffTracker();
never.Observe(1, 0, 0.3);
never.Observe(1, 0, 0.4);
Check("buff never seen is not a miss", never.RecentlyLost(1, 0.5, 1).Count == 0);

var gap = new BuffTracker();
gap.Observe(1, 1, 5);
gap.Observe(1, 0, 10);
Check("loss during an unobserved gap is not guessed", gap.RecentlyLost(1, 10.1, 1).Count == 0);

var several = new BuffTracker();
several.Observe(1, 0b1011 | (1UL << 63), 9.9);
several.Observe(1, 0b0010, 10);
Check("several buffs including bit 63", several.RecentlyLost(1, 10.1, 1).Select(l => l.Buff).SequenceEqual([0, 3, 63]));

var across = Expired();
across.Observe(2, 1, 10);
Check("buff still up on another enemy is not a miss", across.RecentlyLostAcross([1, 2], 10.2, 1).Count == 0);
across.Observe(2, 0, 10.3);
var both = across.RecentlyLostAcross([1, 2], 10.4, 1);
Check("buff lost on both enemies is one miss, timed from the last loss",
    both.Count == 1 && Math.Abs(both[0].Late - 0.1) < 1e-6);
var vanished = Expired();
vanished.Observe(2, 1, 9.5);
Check("an enemy that vanished with the buff does not hide a miss", vanished.RecentlyLostAcross([1, 2], 10.4, 1).Count == 1);

var up = new BuffTracker();
up.Observe(1, 0b001, 10);
up.Observe(2, 0b110, 10);
up.Observe(3, 0b1000, 9);
Check("active buffs come only from the given actors", up.ActiveAcross([1], 10) == 0b001);
Check("active buffs combine across actors, skipping unobserved ones", up.ActiveAcross([1, 2, 3], 10) == 0b111);
Check("a buff that ended is not active", Expired().ActiveAcross([1], 10) == 0);

int Mitigation(string name) => Array.FindIndex(MitigationCatalog.All, b => b.Name == name);
var (kera, tauro) = (Mitigation("Kerachole"), Mitigation("Taurochole"));
foreach (var (from, to) in new[] { (kera, tauro), (tauro, kera) })
{
    var swapped = new BuffTracker(MitigationCatalog.All);
    swapped.Observe(1, 1UL << from, 9.9);
    swapped.Observe(1, 1UL << to, 10);
    var name = MitigationCatalog.All[from].Name;
    Check($"{name} being replaced is not a miss", swapped.RecentlyLostAcross([1], 10.1, 3).Count == 0);

    var ended = new BuffTracker(MitigationCatalog.All);
    ended.Observe(1, 1UL << from, 9.9);
    ended.Observe(1, 1UL << Mitigation("Holos"), 10);
    Check($"{name} ending is a miss for it alone",
        ended.RecentlyLostAcross([1], 10.1, 3) is [var l] && l.Buff == from);
}

var slots = new BuffTracker(MitigationCatalog.All);
var (rampart, reprisal) = (Mitigation("Rampart"), Mitigation("Reprisal"));
Check("mitigation that went up after the snapshot is late",
    slots.Gained(1UL << rampart, (1UL << rampart) | (1UL << reprisal)) == 1UL << reprisal);
Check("mitigation up at the snapshot is not late, even if it ended since",
    slots.Gained(1UL << rampart, 1UL << rampart) == 0 && slots.Gained(1UL << rampart, 0) == 0);
Check("replacing mitigation that was up at the snapshot is not late", slots.Gained(1UL << kera, 1UL << tauro) == 0);
Check("either Sage mitigation can be late on its own", slots.Gained(0, 1UL << tauro) == 1UL << tauro);

var pruned = Expired();
pruned.Prune(30, 10);
Check("stale actors are pruned", pruned.RecentlyLost(1, 10.4, 1).Count == 0);

var p = new PendingIcons();
p.Add(5000, "Fester", new(new([0, 3], [7])), 0);
Check("different damage does not match", p.Take(5001, "Fester", 1) == null);
Check("different action does not match", p.Take(5000, "Ruin III", 1) == null);
Check("matching flying text gets all missed and applied buffs", p.Take(5000, "Fester", 1) is { Icons: { Missed: [0, 3], Applied: [7] } });
Check("a miss is used once", p.Take(5000, "Fester", 1) == null);
p.Add(5000, "Fester", new(new([0, 3], [7])), 0);
Check("old misses expire", p.Take(5000, "Fester", 6) == null);

p.Add(0, "Fester", new(new([], [7])), 0);
Check("a fully absorbed hit matches a 0", p.Take(0, "Fester", 1) is { Icons: { Missed: [], Applied: [7] } });

byte[] Utf8(string s) => System.Text.Encoding.UTF8.GetBytes(s);
HitIcons Applied(params uint[] icons) => new([], icons);
var m = new IconMarkers();
var texts = Enumerable.Range(0, 256).Select(i => m.Create(Applied((uint)i), 0)).ToArray();
Check("all 256 markers are distinct and round-trip",
    texts.Select((s, i) => m.Read(Utf8(s), out var other) is { Applied: [var b] } && b == i && other == 0).All(ok => ok));
Check("markers are only whitespace", texts.All(string.IsNullOrWhiteSpace));
Check("text before the marker is measured without it",
    texts.Select((s, i) => m.Read(Utf8("Missed" + s), out var length) is { Applied: [var b] } && b == i && length == 6).All(ok => ok));
Check("non-ASCII text before the marker", m.Read(Utf8("ミス Missed" + texts[37]), out var bytes) is { Applied: [37] } && bytes == 13);
Check("custom text ending in spaces keeps its marker",
    texts.Select((s, i) => m.Read(Utf8("Oops \u3000 " + s), out var length) is { Applied: [var b] } && b == i && length == 9).All(ok => ok));
Check("terminating zero is ignored", m.Read(Utf8(texts[200] + "\0"), out _) is { Applied: [200] });
Check("ordinary text is not a marker", m.Read(Utf8("Example Attack"), out _) == null && m.Read([], out _) == null);
Check("same icons share a marker", m.Create(Applied(37), 0) == texts[37]);
Check("IDs wrap around", m.Create(Applied(999), 5) == texts[0] && m.Read(Utf8(texts[0]), out _) is { Applied: [999] });
m.Prune(12);
Check("old markers expire, newer ones stay", m.Read(Utf8(texts[1]), out _) == null && m.Read(Utf8(texts[0]), out _) is { Applied: [999] });
Check("missed and applied icons are told apart",
    m.Read(Utf8(m.Create(new([999], []), 5)), out _) is { Missed: [999], Applied: [] });

foreach (var (label, defs) in new[] { ("damage", BuffCatalog.All), ("mitigation", MitigationCatalog.All) })
{
    Check($"{label} catalog fits in 64 bits", defs.Length <= 64);
    Check($"{label} status IDs are unique", defs.SelectMany(b => b.StatusIds).GroupBy(i => i).All(g => g.Count() == 1));
    var headings = defs.Select(b => (b.Kind, b.Job)).ToArray();
    Check($"{label} jobs each get one heading",
        headings.Where((h, i) => i == 0 || h != headings[i - 1]).Count() == headings.Distinct().Count());
}

Check("names are unique across catalogs, which share saved settings",
    BuffCatalog.All.Concat(MitigationCatalog.All).GroupBy(b => b.Name).All(g => g.Count() == 1));
Check("allies' mitigation counts", MitigationCatalog.All.All(b => !b.OwnOnly));

Console.WriteLine(failures == 0 ? "All passed" : $"{failures} failed");
return failures;
