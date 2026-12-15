# Resin Grove

A C# tree tapping mod for **Vintage Story 1.22.0 and later 1.22.x patches / .NET 10**. Install on both the client and server.

**Release 1.2.1** · [GitHub](https://github.com/real-felix/vs-resin-grove) · [Report a bug](https://github.com/real-felix/vs-resin-grove/issues)

<img src="modicon.png" alt="A copper tree tap and wooden bucket on a tree trunk" width="240" />

## Play

1. Smith one ingot into **two tree taps**. Copper, the three bronzes, silver, gold, iron, meteoric iron, and steel are supported.
2. Right-click a vertical face of a naturally grown **pine or acacia trunk** with a tap. The trunk may step diagonally on its way down to the ground. Leave the neighboring space empty. The tap attaches beside the log without replacing it, so tree appearance and felling behavior are preserved.
3. Right-click the tap with an **empty vanilla wooden bucket**. The bucket hangs in the neighboring block and fills with vanilla resin over game time.
4. Right-click the bucket to collect complete resin items. **Shift + right-click** returns the empty bucket and all complete resin items. Items that do not fit your inventory drop beside the bucket.

Right-click the tap with a crowbar to pry it out without breaking the tree. The tap, any hanging bucket, and complete resin drop to the ground. Breaking the tap or its support also drops those items. Removing just the bucket leaves the tap installed. For older taps, use the crowbar on the tapped log; this restores the original type and orientation of the grown log. The installed stem extends into the trunk so it can meet thinner rendered logs without needing a tree-rendering mod.

The first server launch creates `ModConfig/resingrove.json`:

```json
{
  "HoursPerResin": null,
  "BucketCapacity": 8
}
```

`HoursPerResin: null` follows each tree species' vanilla resin regrowth interval, read from the resolved `game:log-resinharvested-{wood}-ud` block's `transientProps.inGameHours`. The installed 1.22.7 assets specify 168 hours (seven standard in-game days). Changes to that property by other mods also apply. Set a positive number to override the interval; invalid numbers revert to following vanilla.

Existing numeric settings are preserved. Change `HoursPerResin` to `null` in `ModConfig/resingrove.json` to follow vanilla.

Restart the server after changing the config. Capacity is limited to 1–32 vanilla resin items. Filling stops at capacity; extra elapsed time is not banked. Fractional progress survives ordinary collection and world reloads. Removing a bucket discards progress toward the next whole item. Production uses the world's calendar, including time skipped by sleeping, and catches up when a still-valid tree's chunk reloads. It does not advance while the game server is stopped.

## Tree validation and persistence

- Only vanilla `game:log-grown-*` pine and acacia logs, plus this mod's tapped logs, connect the tree. Placed logs do not connect it.
- Root ownership follows matching logs strictly downward, preferring a log directly below and otherwise allowing diagonal steps one level down. Paths leading to different roots are refused: place the tap lower on one trunk. Arbitrary horizontal branches do not provide a path to the base.
- A valid tree needs at least three trunk logs, a height of at least three blocks, at least two nearby matching foliage blocks above the base, and a log rooted on solid soil, sand, gravel, or stone. Foliage is sampled locally; leaves are never traversed. This is a practical living-tree heuristic, not a reconstruction of world generation history.
- The lowest log in a joined, grounded trunk base is the canonical root, with X/Z used to break ties. Its chunk stores the tap's position. The attachment stores the root, original tap, and any bucket, resin, and production clock. Older installations retain their original storage.
- A tap on the same rooted trunk prevents another, even above or below diagonal steps. Separately rooted trees may have touching branches or leaves without sharing a tap limit. Directly joined ground-level bases still count as one base, supporting wide and stepped trunks.
- Existing taps repair their old base reservations when an unambiguous trunk can be found. Buckets and resin are preserved. Unloaded, ambiguous, or conflicting reservations are kept until they can be resolved safely.
- Searches stop at 512 logs, 32 blocks horizontally, or 64 vertically from the clicked log. Unloaded boundaries fail closed. Huge or connected forest structures can therefore be refused.
- Trees with hanging buckets are rechecked every 30 seconds and at collection time. Bare, disconnected, or unloaded trees produce no resin during that interval.
- Placement and interaction honor land claims. A bucket needs a free neighboring block with no fluid.

## Build

Install a **.NET 10 SDK** and Vintage Story 1.22.0 or a later 1.22.x patch. Use 1.22.0 to reproduce the release's build baseline. On macOS, the default game path is `/Applications/Vintage Story.app`. Elsewhere, set `VINTAGE_STORY` to the directory containing `VintagestoryAPI.dll` and `Mods/`.

```sh
export VINTAGE_STORY="/path/to/Vintage Story"
bash scripts/build.sh
```

`DOTNET` can select a particular SDK executable. The build uses the installed game's assemblies; it downloads no game libraries or NuGet packages. It runs the logic checks, then creates `artifacts/resingrove-1.2.1.zip`. Copy that ZIP into the game's data-directory `Mods/` folder. Do not install the integration-check mod.

## Publishing

GitHub Actions runs on pushes, pull requests, and manual dispatch. It downloads the official **server-only** 1.22.0 archive, verifies its pinned SHA-256, runs the logic checks, builds the mod, validates the ZIP, and uploads it as a downloadable artifact. Tag builds also run the server integration checks on 1.22.0 before uploading. No game account credentials or repository secrets are required. The game assemblies are build inputs and are excluded from the release ZIP.

Pushing a version tag also creates a **draft GitHub release** with the ZIP attached. Use `v1.2.1` for this version, matching `modinfo.json` and the project's `<Version>`. The first release's `v1` tag remains valid for its `1.0.0` metadata. GitHub releases are optional; players can download exclusively from Mod DB. A rerun leaves an existing release unchanged.

For the first release:

1. The MIT license is included as `LICENSE`. Confirm the author name in `modinfo.json` and copyright holder in `LICENSE`.
2. The root-level `modicon.png` is a **480×480 PNG** exported from the supplied image. It works for both the in-game icon and the Mod DB's square logo. The Mod DB also accepts **480×320** logos. Keep a larger screenshot for its gallery.
3. Push the code to [the GitHub repository](https://github.com/real-felix/vs-resin-grove). Its URL is configured as `website` in `modinfo.json`; enable Issues if you want bug reports there.
4. Confirm the **Build mod** action succeeds. Record release notes in `CHANGELOG.md`.
5. Tag the release commit and push the tag:

   ```sh
   git tag -a v1.2.1 -m "Resin Grove 1.2.1"
   git push origin v1.2.1
   ```

6. Use the built `resingrove-1.2.1.zip` for distribution, from the workflow artifact or optional draft release. GitHub's automatically generated source archives are for source code.
7. Sign in to the [Vintage Story Mod DB](https://mods.vintagestory.at/), create a **Game Mod** entry for Resin Grove, and add its description, logo/gallery, source repository, issue tracker, and license. Set its side to **Universal** and explain that both client and server need it.
8. Add a release, upload the built ZIP, select the tested game versions starting at **Vintage Story 1.22.0**, add the changelog, and set the mod's status to **Published**. Keep the mod ID `resingrove` stable for future updates.

Suggested short summary: “Smith tree taps and hang buckets to collect resin from living pine and acacia trees.” The Play and configuration sections above can form the mod page description.

Before later releases, update the version in both metadata files and add changelog notes. When changing the target game version, update the dependencies and the workflow's `VS_VERSION` and server-archive checksum together. The existing local server integration check is available through `python3 scripts/integration.py`; GitHub CI runs the game-independent checks and packaging validation.

Icon references: [official packaging documentation](https://wiki.vintagestory.at/Modding:Mod_Packaging) and [Mod DB logo size requirements](https://github.com/anegostudios/vsmoddb/blob/master/templates/edit-mod.tpl).

## Verification

```sh
dotnet run --project tests/ResinGrove.Tests -c Release
python3 scripts/integration.py
```

The first command checks tree identity, invalid trees, diagonal branches, duplicate taps, traversal bounds, production caps, save/restore, and calendar edge cases. The second builds and starts an isolated localhost server three times, verifies the actual registered recipes and blocks, production and drops, save/restart persistence, and removal cleanup, then deletes its disposable world. Logs go to `artifacts/integration-logs/`. It never uses your normal worlds or mod folder. Pass `--previous path/to/resingrove-1.0.2.zip` to run the first phase with the previous release and verify an actual upgrade.

Client playtest checklist:

- Smith two taps from one ingot and confirm the recipe fits a single ingot's voxel budget.
- Hold a hot tap with wooden and metal tongs in first and third person; confirm the jaws grip the spout. Let it cool and confirm the normal hand pose returns.
- Tap pine and acacia from different heights and faces; confirm a second tap is refused without consuming the item.
- Reject placed logs, stumps, floating trunks, unsupported wood, and occupied tap faces.
- Hang an empty bucket; reject a bucket containing liquid.
- Accelerate the calendar to check the bucket's resin surface, collection, capacity, and all four orientations.
- Collect repeatedly with a full inventory; remove the bucket and break the supporting log; confirm no loss or duplication of complete items.
- Save/reload with a partially filled bucket and check that vanilla axe tree felling still crosses the tapped log.

## Source map

- `src/ResinGrove/Core/`: game-independent validation and production logic.
- `src/ResinGrove/`: game registration, item interaction, custom blocks, block entities, rendering, and root-chunk reservations.
- `assets/resingrove/`: item/block definitions, smithing recipe, tap geometry, resin surface, and English text. Vanilla textures and bucket geometry are referenced from the installed game.
- `tests/ResinGrove.Integration/`: disposable server-only test mod; excluded from the release package.

API references: [official survival-mod source](https://github.com/anegostudios/vssurvivalmod), [smithing recipe documentation](https://wiki.vintagestory.at/Modding:Asset_Type_-_Recipes_(Smithing)).

## License

[MIT](LICENSE).
