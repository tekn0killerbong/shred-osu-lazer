using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Input;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Rulesets.Shred.Objects.Drawables;
using osu.Game.Rulesets.Shred.Replays;

namespace osu.Game.Rulesets.Shred.UI
{
    public partial class ShredPlayfield
    {
        private readonly Dictionary<DrawableShredHitObject, (double time, bool picked)> chordInputs = new();
        private double completedPressTime = double.NegativeInfinity;
        private double completedPressWindow;
        private int completedPressKeys;
        private int completedOpenRows;
        private double completedChordTime;
        private int fullMembers;
        private int fullAnchor;
        private int fullPressMask;
        private bool fullReturning;
        private bool completingFullStrum;
        private double fullPickTime;
        private DrawableShredHitObject[] fullTarget;
        private int heldPickMask => strings[0].PickMask | (strings[1].PickMask << 4);

        private bool freeHammerPull(DrawableShredHitObject note)
            => chordInputs.TryGetValue(note, out var input) && !input.picked;

        // This is a row-local chord shape: picks play its OPEN while the
        // superimposed HPs keep their independent fret gestures and full score.
        // A fretted Pick member still needs the ordinary counted-pick path.
        private static bool usesOpenPicking(IEnumerable<DrawableShredHitObject> chord)
            => chord.Any(n => n.HitObject.IsOpen)
                && chord.All(n => n.HitObject.IsOpen || n.HitObject.Articulation == ShredPracticeArticulation.HammerPull);

        private static bool supportsFullStrum(IEnumerable<DrawableShredHitObject> chord)
            => chord.GroupBy(n => n.HitObject.Row).All(row => usesOpenPicking(row)
                || row.All(n => n.HitObject.Articulation == ShredPracticeArticulation.Pick));

        private static int fullStrumPickCount(IEnumerable<DrawableShredHitObject> chord)
            => chord.GroupBy(n => n.HitObject.Row).Sum(row => usesOpenPicking(row) ? 1 : row.Count());

        private DrawableShredHitObject[] chordAt(DrawableShredHitObject note)
            => AllHitObjects.OfType<DrawableShredHitObject>()
                .Where(n => !n.HitObject.IsWham && ShredChordRules.SameChordTime(n.HitObject.StartTime, note.HitObject.StartTime))
                .OrderBy(n => n.HitObject.StartTime).ThenBy(n => n.HitObject.Column).ToArray();

        private DrawableShredHitObject targetNote(IEnumerable<DrawableShredHitObject> source)
        {
            var pending = source.Where(n => !n.HitObject.IsWham && !n.HeadJudged)
                .OrderBy(n => n.HitObject.StartTime).ToArray();
            // An unrecoverable head awaiting its automatic miss must not lock
            // the following playable chord. Inputs in either outer band miss.
            return pending.FirstOrDefault(n => n.HitObject.TimingWindows.ResultFor(n.HeadOffset).IsHit())
                ?? pending.FirstOrDefault(n => ShredInputJudgement.IsWrongPickInWindow(n.HitObject.TimingWindows, n.HeadOffset));
        }

        public bool RequestChordHit(DrawableShredHitObject note, double time, bool picked)
        {
            if (note.HeadJudged || !note.HitObject.TimingWindows.ResultFor(time - note.HitObject.StartTime).IsHit()) return false;
            bool fresh = !chordInputs.TryGetValue(note, out var existing);
            if (fresh || !picked) chordInputs[note] = (time, picked);
            var chord = chordAt(note);
            if (chord.Any(n => n.HeadJudged && !n.HeadHit)) return false;
            if (chord.Any(n => !n.HeadJudged && !chordInputs.ContainsKey(n))) return fresh;
            // Ordinary Open sustains need their row's contact. A paired LN
            // return may instead use its still-held full-strum anchor.
            if (chord.Any(n => n.HitObject.IsOpenLong && !hasOpenSustainContact(n))) return fresh;
            double judgementTime = chord.Where(chordInputs.ContainsKey).Max(n => chordInputs[n].time);
            if (chord.Any(n => !n.HitObject.TimingWindows.ResultFor(judgementTime - n.HitObject.StartTime).IsHit())) return fresh;
            rememberCompletedChord(chord);
            // Commit only after every member, including the other row, is ready.
            foreach (var member in chord.Where(n => !n.HeadJudged))
            {
                member.CommitHead(judgementTime, chordInputs[member].picked, canCommitSharedOpenSustain(member));
                recordFullStrumState(member);
            }
            for (int row = 0; row < 2; row++)
            {
                if (armed[row]?.Intersect(chord).Any() != true) continue;
                armed[row] = null;
                armedPickCount[row] = 0;
            }
            foreach (var member in chord)
            {
                chordInputs.Remove(member);
                pendingSharedOpenSustains.Remove(member);
            }
            return fresh;
        }

        private double chordGestureWindow(DrawableShredHitObject[] chord)
        {
            double gap = AllHitObjects.OfType<DrawableShredHitObject>().Where(n => !n.HitObject.IsWham)
                .Select(n => Math.Abs(n.HitObject.StartTime - chord[0].HitObject.StartTime))
                .Where(g => g >= ShredChordRules.ChordTolerance).DefaultIfEmpty(double.PositiveInfinity).Min();
            return ShredPickBuffer<BufferedRowPick[]>.WindowFor(gap, Clock?.Rate ?? 1);
        }
        private void fencePhysicalChord(DrawableShredHitObject[] chord, int keys)
        {
            if (keys == 0) return;
            completedPressTime = Time.Current;
            completedPressWindow = chordGestureWindow(chord);
            completedPressKeys = keys;
            completedChordTime = chord[0].HitObject.StartTime;
            completedOpenRows = 0;
            foreach (var row in chord.GroupBy(n => n.HitObject.Row))
                if (usesOpenPicking(row)) completedOpenRows |= 1 << row.Key;
        }
        private bool isExcessChordPress(int bit)
        {
            if (Time.Current < completedPressTime || Time.Current - completedPressTime > completedPressWindow
                || (completedPressKeys & bit) != 0) return false;
            completedPressKeys |= bit;
            return true;
        }
        private void rememberCompletedChord(DrawableShredHitObject[] chord)
        {
            bool regular = chord.All(n => n.HitObject.Fret > 0 && n.HitObject.Articulation == ShredPracticeArticulation.Pick);
            int physical = 0;
            for (int row = 0; row < 2; row++)
            {
                var members = chord.Where(n => n.HitObject.Row == row).ToArray();
                if (members.Length == 0 || armed[row]?.Intersect(members).Any() != true || armedReturn[row]) continue;
                physical |= armedPhysicalPicks[row];
                if (!regular) continue;
                int required = members.Aggregate(0, (mask, n) => mask | ShredChordRules.MaskFor(n.HitObject.Fret));
                int picks = pickCountForRow(armedPhysicalPicks[row], row);
                if (strumCapacity(row, members, picks, armedGesture[row], armedPartner[row], false) < members.Length) continue;
                strumHistory.Remember(row, required);
                pickSequence.RememberFrets(row, required, members[0].HitObject.StartTime, armedPhysicalPicks[row]);
                physical |= armedPhysicalPicks[row];
            }
            if (!completingFullStrum) fencePhysicalChord(chord, physical);
            bool twoRowOpen = chord.Any(n => n.HitObject.Row == 0) && chord.Any(n => n.HitObject.Row == 1)
                && chord.GroupBy(n => n.HitObject.Row).All(row => usesOpenPicking(row)
                    && row.Any(n => n.HitObject.IsOpen && n.HitObject.Articulation == ShredPracticeArticulation.Pick));
            if ((!regular && !twoRowOpen) || completingFullStrum || fullMembers != 0 || chord.Length < 2
                || heldPickMask != physical) return;
            if (regular && BitOperations.PopCount((uint)physical) != chord.Length) return;
            // A paired OPEN attack has paid both rows. Its return uses the
            // whole gesture, just like a fretted chord, regardless of which
            // row contains the single pick left held.
            if (twoRowOpen && (pickCountForRow(physical, 0) == 0 || pickCountForRow(physical, 1) == 0)) return;
            fullMembers = physical;
            fullAnchor = 0;
            fullReturning = false;
        }

        public void ExpireChord(ShredHitObject note)
        {
            var drawable = AllHitObjects.OfType<DrawableShredHitObject>().FirstOrDefault(n => n.HitObject == note);
            if (drawable != null) ExpireChord(drawable);
        }
        public void ExpireChord(DrawableShredHitObject note)
        {
            var chord = chordAt(note);
            if (chord.Any(HasPendingPick)) return;
            if (chord.Any(n => !n.HeadJudged && !ShredInputJudgement.IsExpired(n.HitObject.TimingWindows, n.HeadOffset))) return;
            missChord(chord, Time.Current);
        }
        private void missChord(DrawableShredHitObject[] chord, double time)
        {
            if (chord.Length > 0) chord = chordAt(chord[0]);
            foreach (var note in chord)
            {
                note.MissHead(time);
                chordInputs.Remove(note);
                pendingSharedOpenSustains.Remove(note);
            }
            for (int row = 0; row < 2; row++)
                if (armed[row]?.Intersect(chord).Any() == true) { armed[row] = null; armedPickCount[row] = 0; }
        }

        private void resetFullStrum()
        {
            fullMembers = fullAnchor = fullPressMask = 0;
            fullReturning = false;
            fullTarget = null;
        }

        private void recordFullStrumState(DrawableShredHitObject note)
        {
            if (!note.HeadHit || note.HeadResult == null) return;
            note.HeadResult.FullStrumMembers = fullMembers;
            note.HeadResult.FullStrumAnchor = fullAnchor;
            note.HeadResult.FullStrumReturning = fullReturning;
            note.HeadResult.FullStrumStateTime = Time.Current;
            note.HeadResult.FullStrumFrame = drawableRuleset.ShredReplayInput?.CurrentFrame;
        }

        private void restoreCompletedReplayStrum()
        {
            // A replay seek need not replay an attack whose head stays judged.
            // Recover only a completed, still-matching phase; held keys alone
            // never grant a new strum or credit an unfinished physical attack.
            var last = AllHitObjects.OfType<DrawableShredHitObject>()
                .Where(n => !n.HitObject.IsWham && n.HeadHit && n.HeadResult != null
                    && n.HeadResult.TimeAbsolute <= Time.Current)
                .OrderByDescending(n => n.HeadResult.TimeAbsolute).FirstOrDefault()?.HeadResult;
            if (last == null || last.FullStrumMembers == 0 || last.FullStrumStateTime > Time.Current) return;
            if (last.FullStrumReturning)
            {
                if (heldPickMask != last.FullStrumAnchor || last.FullStrumAnchor == 0) return;
            }
            else if (heldPickMask != last.FullStrumMembers) return;
            if (!hasContinuousReplayPicks(last.FullStrumFrame, heldPickMask)) return;
            fullMembers = last.FullStrumMembers;
            fullAnchor = last.FullStrumAnchor;
            fullReturning = last.FullStrumReturning;
        }

        private bool hasContinuousReplayPicks(ShredReplayFrame since, int expected)
        {
            var frames = drawableRuleset.ReplayScore?.Replay?.Frames;
            var current = drawableRuleset.ShredReplayInput?.CurrentFrame;
            if (frames == null || since == null || current == null) return false;
            // Use frame identity as several physical edges can share a time.
            // A release/repress in the intervening empty interval must not
            // revive an old strum merely because the same keys are held now.
            int first = frames.IndexOf(since);
            int last = frames.IndexOf(current);
            if (first < 0 || last < first) return false;
            // Input handlers call this before applying the current edge.
            if (current.Time == Time.Current && last > first) last--;
            for (int i = first; i <= last; i++)
            {
                if (frames[i] is not ShredReplayFrame frame) return false;
                int mask = 0;
                foreach (var action in frame.Actions)
                    if (ShredBindingProfile.TryDecode(action, out int row, out int key) && key >= 5)
                        mask |= 1 << (row * 4 + key - 5);
                if (mask != expected) return false;
            }
            return true;
        }
        private void resetChordInput()
        {
            chordInputs.Clear();
            pendingSharedOpenSustains.Clear();
            completedPressTime = double.NegativeInfinity;
            completedPressKeys = 0;
            completedOpenRows = 0;
            completedChordTime = 0;
            resetFullStrum();
            Array.Clear(armed, 0, armed.Length);
            Array.Clear(armedPickCount, 0, armedPickCount.Length);
        }

        private void tryBeginAnchoredStrum()
        {
            if (fullMembers != 0) return;
            var next = targetNote(AllHitObjects.OfType<DrawableShredHitObject>());
            if (next == null || !next.HitObject.TimingWindows.ResultFor(next.HeadOffset).IsHit()) return;
            var chord = chordAt(next);
            if (chord.Length < 2 || chord.Any(n => n.HeadJudged || n.HitObject.Fret == 0
                || n.HitObject.Articulation != ShredPracticeArticulation.Pick)) return;

            // Keep ordinary attacks and split-chord shredding as the primary
            // path. Held contacts may complete a new physical attack, but at
            // least one fresh pick must target this chord in its Great window.
            int held = heldPickMask;
            if (BitOperations.PopCount((uint)held) != chord.Length) return;
            int fresh = 0;
            double pickTime = double.NegativeInfinity;
            for (int row = 0; row < 2; row++)
            {
                if (GuitarHero && row == 0) continue;
                int required = chord.Count(n => n.HitObject.Row == row);
                if (pickCountForRow(held, row) != required) return;
                if (armed[row]?.Intersect(chord).Any() != true || armedReturn[row]
                    || !next.HitObject.TimingWindows.ResultFor(armedPickTime[row] - next.HitObject.StartTime).IsHit()) continue;
                fresh |= armedPhysicalPicks[row];
                pickTime = Math.Max(pickTime, armedPickTime[row]);
            }
            fresh &= held;
            int anchor = held & ~fresh;
            if (fresh == 0 || anchor == 0
                || eligibleFullChord(chord).Length != chord.Length) return;

            for (int row = 0; row < 2; row++)
            {
                int other = pickSequence.FretsForHeldPicks(row, anchor);
                int required = chord.Where(n => n.HitObject.Row == row)
                    .Aggregate(0, (mask, n) => mask | ShredChordRules.MaskFor(n.HitObject.Fret));
                // A pick assigned to a distinct, still-held fret group belongs
                // to the existing split-chord technique. Do not turn its first
                // mobile pick into an early full-chord attack.
                if (other != 0 && (other & required) == 0) return;
            }

            // Promote only a complete, playable gesture. An incomplete or
            // ineligible attempt continues through the normal input path,
            // including late fret correction within the Great window.
            // Old contacts help complete this attack; they do not dictate
            // which participating pick must remain held on its first return.
            fullAnchor = 0;
            fullMembers = held;
            fullPressMask = fresh;
            fullPickTime = pickTime;
            fullTarget = null;
            fullReturning = false;
            commitFullStrumChord(chord, pickTime);
        }

        private bool fullStrumRelease(int released, int held)
        {
            if (fullMembers == 0) return false;
            if (!CanJudgeInput || (fullAnchor & released) != 0 || (held & fullMembers) == 0)
            {
                resetFullStrum();
                return true;
            }
            if (fullReturning)
            {
                // An incomplete mobile group cannot acquire a free return.
                fullPressMask &= ~released;
                return true;
            }
            if ((released & fullMembers) == 0) return false;
            // A complete physical attack can miss its frets without invalidating
            // the next release. Do not carry its unfinished target into that release.
            fullTarget = null;
            int remaining = held & fullMembers;
            if (BitOperations.PopCount((uint)remaining) != 1) return true;
            if (fullAnchor == 0) fullAnchor = remaining;
            if (remaining != fullAnchor) return true;
            fullReturning = true;
            fullPressMask = 0;
            fullTarget = null;
            queueFullStrumReturn();
            return true;
        }

        private bool tryFullStrumPress(int bit)
        {
            if (fullMembers == 0) return false;
            if (!fullReturning || (heldPickMask & fullAnchor) == 0)
            {
                resetFullStrum();
                return false;
            }
            var candidate = targetNote(AllHitObjects.OfType<DrawableShredHitObject>());
            if (fullTarget != null && (fullTarget.All(n => n.HeadJudged)
                || (candidate != null && !fullTarget.Contains(candidate)
                    && fullTarget.All(n => n.HeadOffset > n.HitObject.TimingWindows.WindowFor(HitResult.Great)))))
            {
                fullTarget = null;
                fullPressMask = 0;
            }
            if (fullTarget == null)
            {
                var next = candidate;
                if (next != null)
                {
                    fullTarget = chordAt(next);
                    fullPressMask = 0;
                }
            }
            fullPressMask |= bit;
            fullPickTime = Time.Current;
            if (fullTarget == null)
            {
                overstrum(GuitarHero || (bit & 0xf0) != 0 ? 1 : 0);
                // Keep the physical strum phase even when an attack falls
                // outside every judgement window. It cannot fund a later attack.
                if (BitOperations.PopCount((uint)fullPressMask) >= Math.Max(1, BitOperations.PopCount((uint)fullMembers) - 1))
                {
                    fullMembers = fullAnchor | fullPressMask;
                    fullReturning = false;
                    fullAnchor = 0;
                }
                return true;
            }
            if (!supportsFullStrum(fullTarget))
            {
                resetFullStrum();
                return false;
            }
            completeFullStrumPress();
            return true;
        }

        private DrawableShredHitObject[] eligibleFullChord(DrawableShredHitObject[] chord)
            => Enumerable.Range(0, 2).SelectMany(row => eligibleChordMembers(row, chord.Where(n => n.HitObject.Row == row).ToArray()))
                .ToArray();

        private void completeFullStrumPress()
        {
            if (fullTarget == null || fullTarget.Any(n => n.HeadJudged)) return;
            int needed = Math.Max(1, fullStrumPickCount(fullTarget) - 1);
            if (BitOperations.PopCount((uint)fullPressMask) < needed || (heldPickMask & fullPressMask) != fullPressMask) return;
            // A physical strum across both rows needs contact in both rows.
            // The retained pick counts, including while waiting for late frets;
            // only a shred return may play both rows from one remaining pick.
            int participatingPicks = fullMembers;
            if (fullReturning) participatingPicks = fullAnchor | fullPressMask;
            participatingPicks &= heldPickMask;
            if (fullTarget.Any(n => n.HitObject.Row == 0) && fullTarget.Any(n => n.HitObject.Row == 1)
                && (pickCountForRow(participatingPicks, 0) == 0 || pickCountForRow(participatingPicks, 1) == 0)) return;
            if (fullReturning)
            {
                fullMembers = fullAnchor | fullPressMask;
                fullReturning = false;
                // Keep the old anchor while assembling an attack, then let
                // its next complete return choose any participating pick.
                fullAnchor = 0;
            }
            if (fullTarget.Any(n => n.HitObject.TimingWindows.ResultFor(n.HeadOffset) == HitResult.Miss))
            {
                missChord(fullTarget, Time.Current);
                fullTarget = null;
                return;
            }
            if (eligibleFullChord(fullTarget).Length != fullTarget.Length) return;
            var chord = fullTarget;
            fullTarget = null;
            commitFullStrumChord(chord, fullPickTime);
        }

        private void commitFullStrumChord(DrawableShredHitObject[] chord, double pickTime)
        {
            fencePhysicalChord(chord, fullMembers);
            completingFullStrum = true;
            try
            {
                foreach (var row in chord.GroupBy(n => n.HitObject.Row))
                {
                    bool openPicking = usesOpenPicking(row);
                    foreach (var note in row)
                    {
                        // OPEN picks cannot replace a superimposed HP's fret
                        // gesture, including on a complete shred press.
                        if (openPicking && !note.HitObject.IsOpen) continue;
                        note.TryHit(pickTime, picked: true);
                    }
                }
            }
            finally { completingFullStrum = false; }
        }

        private void queueFullStrumReturn()
        {
            var notes = AllHitObjects.OfType<DrawableShredHitObject>().Where(n => !n.HitObject.IsWham).ToArray();
            foreach (var note in notes) note.CheckExpiry();
            var next = targetNote(notes);
            // Like an ordinary shred return, releasing a held chord may only
            // target a hittable head. Stopping a chord/LN in the next head's
            // early miss band must not spend an involuntary attack on it.
            if (next == null || !next.HitObject.TimingWindows.ResultFor(next.HeadOffset).IsHit()) return;
            var chord = chordAt(next);
            if (!supportsFullStrum(chord)) return;
            var rows = new List<BufferedRowPick>();
            for (int row = 0; row < 2; row++)
            {
                var members = chord.Where(n => n.HitObject.Row == row).ToArray();
                if (members.Length == 0) continue;
                var gesture = new BufferedRowPick
                {
                    Row = row, Chord = members, Count = members.Length,
                    AnchorMask = fullAnchor, FullStrumReturn = true,
                };
                captureFrets(gesture);
                rows.Add(gesture);
            }
            double gap = notes.Select(n => Math.Abs(n.HitObject.StartTime - next.HitObject.StartTime))
                .Where(g => g >= ShredChordRules.ChordTolerance).DefaultIfEmpty(double.PositiveInfinity).Min();
            pickBuffer.Queue(Time.Current, ShredPickBuffer<BufferedRowPick[]>.WindowFor(gap, Clock?.Rate ?? 1), rows.ToArray());
        }
    }
}
