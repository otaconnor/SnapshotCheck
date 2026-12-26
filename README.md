# Will it Kill? - Snapshot Checker

A [Dalamud](https://github.com/goatcorp/Dalamud) plugin for FFXIV that shows which damage buffs and mitigation each hit caught, or just missed.

The game decides which buffs apply to a hit at one instant, the snapshot, which is often earlier than when the damage number appears. Will it Kill? - Snapshot Checker adds icons under the damage number, so you can see what counted.

- **Check for Misses:** marks attacks that landed just after a damage buff ended, and hits you took just after mitigation ended or just before it went up.
- **Check for Hits:** shows every tracked buff that applied to your attack, and all mitigation that applied to a hit you took.

Each check can be turned on or off separately for damage buffs and mitigation, and both can be on at once.

Mitigation counts whether you or an ally used it. You can choose which abilities to track, how recently a buff must have ended, the icon size, and the text and its color before the icons.

## Install

You need [XIVLauncher](https://goatcorp.github.io/) with Dalamud enabled.

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, paste this address, click **+**, then save:

   ```
   https://github.com/otaconnor/SnapshotCheck/releases/latest/download/repo.json
   ```

3. Type `/xlplugins`, search for **Will it Kill? - Snapshot Checker**, and install it.
4. Type `/snapshotcheck` to open the settings. **Show example** previews the icons.

If you added the older address below and Dalamud often says "Download failed" for it, replace it with the one above, then delete and reinstall the plugin. Dalamud gets updates from the address a plugin was installed from.

```
https://raw.githubusercontent.com/otaconnor/SnapshotCheck/main/repo.json
```

Your own damage flying text must be turned on in the game's settings.

## Not covered

- Pet damage and damage over time
- Shields such as The Blackest Night or Divine Veil
- Hits that show "INVULNERABLE" instead of a number
- PvP

The plugin works from what your game client is told, so treat close calls as a strong hint rather than proof. This is a custom repository plugin and hasn't been reviewed by the Dalamud team. Square Enix doesn't allow third-party tools, so use it at your own risk.

## Build

Install the .NET 10 SDK and run the game through XIVLauncher once, so Dalamud's files are present. Then:

```
dotnet build SnapshotCheck/SnapshotCheck -c Release
dotnet run --project SnapshotCheck/SnapshotCheck.Tests
```

To publish a new version, raise `Version` in `SnapshotCheck.csproj`, commit, and run `powershell -ExecutionPolicy Bypass -File release.ps1`.

## License

[AGPL-3.0](LICENSE)
