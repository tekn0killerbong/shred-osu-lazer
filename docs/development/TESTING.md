# Tests

From `osu-shred/`, compile the official runner first:

```powershell
dotnet build ./Shred.Official.Tests/Shred.Official.Tests.csproj -c Release -p:ShredOfficial=true
$runner = './Shred.Official.Tests/bin/Release/net10.0/Shred.Official.Tests.dll'
dotnet $runner --v72
dotnet $runner --v72-gameplay
dotnet $runner --v72-editor
dotnet $runner --v58-hammer-pulls
dotnet $runner --v69-gameplay
dotnet $runner --v70-editor
dotnet $runner --v71-lifecycle
dotnet $runner --v58-scroll
dotnet $runner --v68-gameplay
dotnet $runner --v60-gameplay
dotnet $runner --v61-gameplay
dotnet $runner --v53-gameplay
```

For changes to editor placement and timing, the runner also includes:

```powershell
dotnet $runner --v68-snap
dotnet $runner --v68-editor
dotnet $runner --v67-editor
dotnet $runner --v66-editor
dotnet $runner --v65-editor
dotnet $runner --v64-editor
```

Editor checks use a headless game host and still need the game's native dependencies. They do not replace a manual test of rendering, audio and keyboard behaviour.

For v0.1.1 (internal revision v70), `--v70-editor` checks the default/reset scroll speed of 8 and editor geometry at 1%, 50%, 100% and 200% playback, with Pitched on/off, paused/running and several native zoom levels. `--v58-scroll` checks that gameplay scroll remains independent of playback rate.

For v0.1.2 (v71), `--v71-lifecycle` loads an actual EditorPlayer and ReplayPlayer in a headless osu!lazer host. It checks mid-map Test entry, rebuilding hit-object skin transforms, forward/backward navigation while paused and running, replay key states, LN and wham holds, complete chords, and resuming autoplay at 50%, 100% and 200%. It also checks that old flashes/shakes are discarded, new hits still animate, and an early-missed sustain keeps its original fade time after a skin refresh. No account or external beatmap is required; the fixture and profile are generated locally.

Do not run the official runner without arguments as a current full-suite command: its default path contains historical checks for earlier APIs. Choose suites relevant to the change.

The other `Shred.*.Tests` projects and `osu.Game.Rulesets.Shred.Verification` remain at their original paths because they link source files by relative path. Some are historical. Scripts in `tools/legacy-tests/` are archived launchers, not the current release gate.

The separate `osu.Game.Rulesets.Shred.Tests` directory was excluded from the owner's upload. This reorganisation does not delete, recreate or validate it. Keep its source files when publishing if you intend to offer its solution; `bin/` and `obj/` do not belong in the repository.

For v0.2.0 (v72), `--v72` checks fixed hit windows, every HP level and fractional interpolation, score tiers, half-value picked HPs, short/empty maps, overstrums, failure, rewind, spectator snapshots and the 666 ms state machine. `--v72-gameplay` checks retained-fret HP chords on both rows, press/release ordering, LN heads, playback rates, mixed chord picking, overstrums and normal map completion. `--v72-editor` drives actual keyboard/wheel input in a headless editor, verifies timer/manual handoff, undo/redo, tag-free export/import, empty carrier detection, removal of Accuracy controls, and both rows' overlapping head/glow clipping geometry.

The historical HP suite releases its preparation keys outside the next HP's window: v72 intentionally allows releasing an older fret to hit an already-held target chord.

The v0.2.0 hitsound refresh updates `Revision45Checks.Files` to the current twelve supplied WAV hashes/durations. Run `--v63-audio` and `--v63-editor-audio` for the focused audio gate. Their waveform checks accept the native 16-bit or float BASS output at its quantisation precision, using the source WAV bit depth to decode its PCM. This only changes test expectations; production audio loading remains unchanged.

The v0.2.0 HP follow-up extends `--v72-gameplay` with already-held members of two-row hammer-on chords, early-release recovery/expiry, picked-member isolation, pull-off eligibility, surplus picks before/after frets, and native OK results on short notes and LN heads. `--v72` verifies OK statistics in saved scores, half-score/accuracy valuation and the HUD/results judgement list.

## v0.2.1 (v73)

`--v73-gameplay` checks cross-row fret releases on both rows, all non-empty held fret masks, all five source frets, both preparation orders, short notes and LN heads at 50%, 100% and 200%. It covers Great boundaries, ignored early releases and recovery, one-chord-per-release targeting, duplicate release rejection, mixed picked/HP chords, unchanged fret eligibility, paused inputs, regular/OPEN pick requirements, OPEN HPs on an empty destination row, retained OK results and the original LN tail judgement.

Run it alongside `--v72-gameplay`, `--v69-gameplay` and `--v58-hammer-pulls`. Their former row-local HP assertions now expect eligible cross-row pull-offs. All four suites pass for this release: 7,320 / 4,286 / 5,405 / 388 checks or scenarios respectively.

The v0.2.1 direction follow-up extends `--v73-gameplay` with ASG+C: releasing only A or S cannot trigger C while the other blocking fret remains; releasing AS, G or ASG can. It checks both rows and horizontal mirrors, all preparation/release orders at 50%, 100% and 200%, hammer-on C with ASG held, direction reversal during a sequence, unchanged same-row ASDF press-order eligibility, multi-note HP LN targets, mixed two-row chords and the sustain exemption. The added test first failed on the previous v0.2.1 before the directional source-row check was added.

## v0.3.0 (v74)

- `--v74-recovery`: catalogue reclassification from standard/mania, blank metadata/statistics recovery, preserved identities and manual classification choices, unnamed starter representatives, unchanged ordinary maps and failed-read fallback detection.
- `--v74-import`: generate a mixed-ruleset fixture, edit/save Shred notes with fractional timing, LN and hammer-pull data, and export an `.osz`. The output logs `V74_EXPORT_ARCHIVE=<path>`.
- `--v74-import "path/to/map.osz"`: import in a new profile and compare every difficulty against its original bytes before selecting it. Also import an independent map sharing the same audio, check catalogue titles/counts, notes, durations, samples and timing, and verify export ordering when an unnamed standard template is present. Run the generated archive in a second process for a complete export/import round trip.
- `--v74-metadata`: drive the real metadata button and confirmation UI across a mixed seven-difficulty set, verify saved file contents and unsaved current edits, and deliberately trigger a later save failure to check that prior successful saves cannot be reverted by a subsequent editor save. The final negative test intentionally logs one sync error.

These integration checks use the official game assemblies with isolated headless profiles; they do not claim a manual Windows playthrough.

## Native format preview (v75, included in v0.3.0)

- `--v75-native`: native codec and decoder routing, empty maps, pure/mixed archives, standalone `.osu` resources (including missing audio), `.osu`/`.osz`/`.olz` export, actual editor save and metadata sync, auxiliary colours/storyboards, direct import updates and safe rejection by the old stock importer during startup. Logs `V75_NATIVE_SOURCE`, `V75_NATIVE_EMPTY` and exported archive paths.
- Continue running the v74 recovery, metadata and supplied-archive checks. Newly exported difficulties now assert native JSON rather than an invisible carrier marker.
- `Shred.NativeImport.NoDll.Tests` runs independently without referencing or loading Shred. Pass `--native-source` with one of the generated native `.osu` or archive files. Its README documents both official package versions used. It verifies controlled rejection, unchanged catalogue/file hashes, source archive preservation and later successful standard imports.

The native JSON schema uses `shred_format: 1` and a string `beatmap_info.ruleset: "shred"`; it never deserializes runtime type names. Archives without Shred are rejected as a whole. The existing internal editor serialization bridge remains necessary for stock saves and history; native export/import tests exercise that boundary explicitly.

The missing-audio follow-up adds 25 checks to `--v75-native` (144 total): normal completed imports with missing audio, present/absent backgrounds, preserved notes/metadata/file hashes, source preservation, no unrelated or borrowed media, and ordinary mania parity. The regression fails on the previous DLL before the optional-media fix.

## Open LNs (v76, included in v0.3.0)

- `--v76-open-codec`: 18 native/development codec and official editor history checks, including fractional Open LN heads/tails, snap provenance, samples, shortening to a short note, undo/redo and reopening saved files.
- `--v76-open-ln-editor`: 173 editor/visual integration checks. Creates and resizes Open LNs in both rows, clamps exactly to the next same-row Open, tests cuts/copy/paste/duplicates, the 3/16-beat drag and marquee boundary, foreground note priority, white underlay geometry and lifecycle through seek, resize, deletion and undo. Includes narrowed body/click bounds between columns 2 and 4, full-width heads and asymmetric skin spacing. The 32 click-priority checks use real clicks to select fretted notes covering short Open heads, including selected Opens and Ctrl-click from a creation tool.
- `--v76-open-ln-gameplay`: 248 checks covering row pick groups, handoffs, row isolation, missing attacks, early releases, normal notes during an Open hold, pause/resume, HP gesture/pick ordering and OG mapping. Actual autoplay frames exercise inner 1–4-note chords, both rows and adjacent Open tails at 50%, 100% and 200% playback.
- `--v75-native`: the 144-check fixture now includes Open LNs in both rows through native import/export, actual editor saving and metadata synchronization.

Run the gameplay suite alongside `--v72-gameplay`, `--v73-gameplay` and `--v69-gameplay` for existing overstrum, hammer-pull and shredding regressions. All pass against the release DLL. Visual checks inspect the real drawable tree and clipping geometry in a headless host; a manual visual check on Windows remains useful.

## Open LN shredding follow-up (v77, included in v0.3.0)

`--v77-open-ln-shred` adds 1,182 checks for dense adjacent Open LNs, successful tails versus missing heads, joined pick groups, buffered release cancellation, row allocation, and retained-pick chord completion. It includes the two-held-picks plus one-new-pick transition after Open LNs, then release/press shredding, and generalizes across row splits and fret/pick arrival order. The first regression fails on the prior Open LN DLL and passes after the fix. The v69 test that previously forbade two retained picks now expects the newly requested chord completion; other existing gameplay checks remain unchanged.

## Open + hammer-pull follow-up (v78, included in v0.3.0)

`--v78-open-hp` passes 2,268 checks for simultaneous Open and hammer-pull chords. It covers 1–4 picks, both rows, 50/100/200% playback, short and long objects, hammer-on/pull-off gestures before or after picks, buffered returns and real autoplay frames. Held frets alone cannot replace the HP gesture, Open still requires its pick, and genuinely picked HPs without an Open at the same timestamp in that row remain OK, including over an existing Open LN extension. The previous DLL fails the extra-pick/full-score regression. Run alongside the v77, v76, v72, v73 and v69 gameplay suites and `--v76-open-ln-editor`; all pass for this follow-up.

## Open layering follow-up (v79, included in v0.3.0)

`--v76-open-ln-editor` now includes 61 additional checks for Open bars behind regular and hammer-pull heads, glows and LN bodies. It inspects actual drawable order on both rows with earlier, equal and later timestamps, reversed insertion order and selected Open notes. The fixture is saved and loaded into the real Test player to verify the same ordering in gameplay. Existing maps require no rewrite or export. The previously delivered DLL fails the first new ordering assertion; the corrected DLL passes all 173 editor checks. Also verified: `--v78-open-hp` (2,268 checks) and `--v77-open-ln-shred` (1,182 checks).

## Open shred anchor follow-up (v80, included in v0.3.0)

`--v80-open-shred-anchors` passed 472 checks for that revision. Coverage includes paired short Opens on both rows, either retained row, extra Open picks, completed Open LNs followed by short Opens, startup from partially held picks, arbitrary first anchors and anchor changes after later complete attacks, cancellation when all picks are released, and free HP gestures over both Open rows. A single-row Open gesture cannot invent a return on the other row. At v80, Open LN extensions still required their corresponding row contact; v81 adds the successful shared-release exception below. `--anchors-only` isolates the retained-pick transition regression. Both the complete suite and isolated regression failed against the previous DLL before this fix.

Run alongside `--v76-open-ln-gameplay`, `--v77-open-ln-shred`, `--v78-open-hp`, `--v69-gameplay`, `--v72-gameplay` and `--v73-gameplay`; all passed for that follow-up. No timing, scoring, map serialization or rendering files changed in v80 production.

## Shared Open LN sustain follow-up (v81, included in v0.3.0)

```powershell
dotnet $runner --v81-open-ln-shared
dotnet $runner --v81-open-ln-replay
```

`--v81-open-ln-shared` passes 202 focused gameplay checks. A valid buffered shred release can play Open LNs on both rows and sustain both with one participating pick held on either row. The tests exercise either retained row at 50%, 100% and 200% playback, continuous handoffs between picks and rows, unequal tail times, actual tail judgements, last-pick release, pause/resume and release-all cancellation during the buffer. They also cover successful Open + HP chords and rejected pending returns whose original anchor was released before the independent HP gesture. Ordinary Open LN attacks retain their row-specific contact requirements; an unrelated pick cannot create shared sustain permission.

`--v81-open-ln-replay` passes 12 integration checks using a saved fixture and an actual ReplayPlayer. Seeking back from completed tails into a valid shared hold preserves both heads and sustains. Seeking before the heads removes effective shared permission; replaying a valid return recreates it. Ordinary paired Open LNs remain row-specific across tail undo. The fixture also releases all picks after an earlier paid attack, presses the same keys again in an empty interval, then seeks before a later release: that later release cannot revive the old gesture or obtain shared heads.

Shared sustain belongs to the successful head judgement, so tail rewind preserves its provenance while an undone head cannot use it. Replay restoration covers stable, completed shred gestures only and validates uninterrupted participant contact against the replay frames. These checks do not claim reconstruction of arbitrary partial gestures at a seek boundary. No shared permission is stored in beatmap files.

Run both suites alongside the v80, v76, v77, v78, v69, v72 and v73 gameplay checks. The focused and actual-replay checks use official lazer assemblies in headless hosts; they do not replace manual Windows input testing.

## Two-row shred press coverage (v82, included in v0.3.0)

Run `dotnet $runner --v82-shred-press-rows`. Its 222 checks cover regular and Open notes, short notes and LNs, both anchor rows and 50%, 100%, 200% playback. Physical shred presses need a participating held pick in each targeted row when the chord spans both rows; the retained pick counts toward that contact and toward the total pick count. An incomplete same-row attempt can be corrected within Great by replacing its misplaced pick. Missing fret correction after the physical phase also preserves the retained contact.

The release path keeps its existing exception: one retained pick can trigger both rows, including the shared Open LN hold. Ordinary press-hit Open LNs still need contact in their own row. Existing single-row full-strum behavior is unchanged. The first new assertion fails against the previous delivered DLL; all focused checks pass after the fix. Run alongside the v81/v80/v76/v77/v78/v69/v72/v73 gameplay suites, which also pass for this follow-up.
