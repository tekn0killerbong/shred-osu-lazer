to install the ruleset, place .dll file in rulesets folder of your osu!lazer folder. You can find it using the in-game button "Open osu! folder".

# shred for osu!lazer

## Welcome to shred !

shred is a custom ruleset made for the lazer installation of osu!, with the objective of optimizing, further developing and make available the concepts found within the Guitar Hero series on this platform. The project was vibe-coded with ChatGPT, so I have no idea how well or disastrously the code was constructed. But don't get disheartened too soon, as the ruleset seems to work pretty well and the vision and design is pretty much all human-inspired.

## Sharing and importing maps

Shred maps still use `.osz`, `.olz` and `.osu`. Exports from v0.3.0 now identify Shred directly; no conversion script or standard/mania transport is needed. Install the current Shred DLL and restart lazer to its main menu before importing. Use `.osz` or `.olz` to include the song and other resources. A standalone `.osu` can also be imported without its audio: its notes and metadata are retained, but the song remains unavailable. Referenced audio and backgrounds are included automatically when present alongside the `.osu`.

Older Shred exports remain readable. Re-export them with this version to share the new native format. Lazer without Shred rejects native archives through its normal import error handling, without creating an empty standard map. A raw `.osu` is ignored by stock lazer. Maps for the built-in modes remain in their original rulesets, including any genuine empty standard difficulty already present in a set.

## How to play

### Frets and fingerpicks

You get 2 rows of 5 fret keys each for the left hand and 4 fingerpick keys each for the right hand. An inverted mod was made for the left-handed aspiring shredders.

Notes come from the top and bottom of the screen. Keys on the top row play notes arriving from the top, keys on the bottom row play notes arriving from the bottom.

### Fingerpicking

You can hold frets in preparation of incoming notes. When notes reach the frets at the center of the playfield, you have to pluck them using the good frets and the fingerpick keys of the corresponding row. Any fingerpick keys can be used to hit notes.

To play chords (multiple notes), you need the same number of fingerpick keys as the number of notes you're playing with the frets. For example, single notes need one fingerpick key but a 3-note chord would need 3, let's say 2 on the top row and one on the bottom row.

You'll also encounter long notes. Simply hold the fret keys til you reach the end of the long notes' tails.

Open long notes have a translucent white extension between the second and fourth column lines, behind the other notes. Hold at least one fingerpick key in their row until the end. You can change picks or hold several at once, as long as that row always has a pick held; fret keys are free to play other notes during the sustain.

It is allowed to hold any number of frets on either side of hit notes. You can also hold frets that are in between multiple notes that are apart from each other.

### Hammer-pulls

Glowing notes can be played without fingerpicking. Press a required fret for a hammer-on, or release another fret on either row while keeping the target frets held for a pull-off. The gesture must happen within the hit window; holding frets alone does not play notes. You can prepare those frets in advance, even before the first note of a map.

A hammer-pull attack played with a fingerpick earns half of its normal points. It still succeeds, adds combo and restores HP. A fret release on either row can play a whole eligible hammer-pull chord on one or both rows. Regular members of a mixed chord still need their picks; pressing the missing fret can also complete a chord whose other frets were already held.

When an Open and hammer-pulls share the same timing and row, pick the Open and play the hammer-pulls with a fret gesture. The Open's picks do not turn those hammer-pulls into half-value picked hits, regardless of which input arrives first. Holding the frets alone is not a hammer-pull gesture.

### Shredding

When notes arrive at fast speeds, you can emulate fast guitar picking. This is done by keeping a fingerpick key down, then alternating between pressing and releasing another fingerpick key. Each press and release will hit notes if you keep holding that first key.

This also can be done for fast chords. The way this mechanic works is that you have to hold no more than a single note and press and release the rest of what you would need to fully hit the chord. You can also carry releases on any number of chord notes but your presses have to match them.

Open LNs also support shredding: releasing the other pick while keeping one held can start the next Open LN. Picks pressed together for an Open count as one group; release the group down to one held pick for the next attack.

To start chord shredding, you can add a new pick to picks already held, including after Open LNs. The total must match the chord's note count in each row, with the correct frets held. For example, hold L and K, then press a third pick for a three-note chord. Continue by keeping one pick down and alternating the remaining picks as usual.

## Step Recorder

Choose the note type, then press fret keys to place notes. Releasing the last key of a short-note gesture advances one step.

Holding a fret for 666 ms automatically advances one grid step and starts its LN. Every further 666 ms extends the frets still held. Pressing another fret restarts this timer; releasing a fret does not. Notes released before the first automatic step remain short.

**Forward step** (formerly Empty step) and the mouse wheel remain available. Using either switches the current held gesture to manual control until every fret is released. Forward navigation extends LNs; backward wheel navigation shortens them. Releasing the last LN key leaves the grid at its tail.

To create an Open LN, click and drag in an Open lane. It uses the normal LN editing tools, including the final 3/16-beat resize area. It can end exactly on another Open note in the same row but cannot extend beyond it. Placing or pasting an Open inside its extension shortens it to that position; fretted notes and the other row's Open notes do not cut it.

Return on pause uses the last navigation position. Ctrl+Space provides the alternate pause/resume behaviour while Return on pause is enabled.

For the snap toggle, it's not related to the step recorder but only for selections you paste on different BPM sections.

---
Make many maps my friends, hope you enjoy, and I'll see you on the shreds.


## Developer documentation

- [Build the official DLL or the development client](docs/development/BUILDING.md)
- [Source layout and contribution workflow](docs/development/CONTRIBUTING.md)
- [Tests](docs/development/TESTING.md)
- [Documentation index](docs/README.md)

## Scoring and health

Great uses a fixed ±100 ms window. The early miss limit is −165 ms; unplayed notes expire after +100 ms. Accuracy difficulty is no longer adjustable.

Successive combo judgements earn ×1 for 1–9, ×2 for 10–19, ×3 for 20–29 and ×4 from 30 onward. The weighted total is normalised to 1,000,000 for a perfect play before mod multipliers. Extra fingerpick presses break combo and drain health without adding to the Miss count. Health starts halfway full. At HP 5, a successful judgement gains 1/100 and a miss or overstrum loses 3/100.

See [v0.3.0 import and metadata fixes](docs/releases/v0.3.0.md), [v0.2.1 changes](docs/releases/v0.2.1.md) and [v0.2.0 changes and the full HP table](docs/releases/v0.2.0.md).
