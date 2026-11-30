using osu.Game.Beatmaps;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Shred;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Rulesets.Shred.Objects.Drawables;
using osu.Game.Rulesets.Shred.Replays;
using osu.Game.Rulesets.Shred.Scoring;

internal static partial class GameplayChecks
{
    public static void RunRevision78OpenHammerPull()
    {
        int checks = 0;
        void check(bool condition, string message)
        {
            if (!condition) throw new Exception("Open + HP: " + message);
            checks++;
        }
        HitResult headResult(TestNote note)
        {
            if (!note.HitObject.IsLong) return note.Result.Type;
            return ((DrawableShredHoldHead)typeof(DrawableShredHitObject).GetField("head", hidden)!.GetValue(note)!).Result.Type;
        }
        void scale(TestNote note, double rate)
        {
            note.HitObject.TimingWindows.SpeedMultiplier = rate;
            foreach (var head in note.HitObject.NestedHitObjects)
                ((ShredHitWindows)head.HitWindows).SpeedMultiplier = rate;
        }

        // Several picks are legal for OPEN. None of that gesture's surplus
        // picks may spend a co-timed HP before its real fret gesture arrives.
        foreach (int row in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (int picks in new[] { 1, 2, 3, 4 })
        foreach (double openDuration in new[] { 0d, 800 })
        foreach (double hpDuration in new[] { 0d, 800 })
        foreach (bool pickFirst in new[] { true, false })
        foreach (bool pullOff in new[] { false, true })
        {
            using var game = new TestSession(rate: rate);
            int key = 100 + row * 9;
            var open = game.Add(1000, row, 0, duration: openDuration);
            var hp = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull, hpDuration);
            scale(open, rate); scale(hp, rate);
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            if (pullOff) { game.Seek(500); game.Press(key); game.Press(key + 1); }
            void pick() { for (int i = 0; i < picks; i++) game.Press(key + 5 + i); }
            void fret() { if (pullOff) game.Release(key); else game.Press(key + 1); }
            game.Seek(1000);
            if (pickFirst) pick(); else fret();
            check(!open.HeadJudged && !hp.HeadJudged, "both inputs are required before the mixed chord commits");
            game.Seek(1000 + 20 * rate);
            if (pickFirst) fret(); else pick();
            string label = $"row={row}, rate={rate}, picks={picks}, openLN={openDuration}, hpLN={hpDuration}, pickFirst={pickFirst}, pullOff={pullOff}";
            check(open.HeadHit && hp.HeadHit, "both attacks succeed: " + label);
            check(headResult(open) == HitResult.Great && headResult(hp) == HitResult.Great,
                "OPEN picks never halve the separately performed HP: " + label);
            check(breaks == 0, "extra picks belonging to OPEN cause no overstrum: " + label);
            game.Seek(1800); open.CheckExpiry(); hp.CheckExpiry();
            check(open.Result.Type == HitResult.Great && hp.Result.Type == HitResult.Great,
                "short notes and both kinds of sustain retain their successful results: " + label);
        }

        foreach (double rate in new[] { .5, 1, 2 })
        foreach (int firstRow in new[] { 0, 1 })
        foreach (bool pickFirst in new[] { false, true })
        foreach (int picks in new[] { 1, 4 })
        {
            using var game = new TestSession(rate: rate);
            var opens = new[] { game.Add(1000, 0, 0), game.Add(1000, 1, 0) };
            var hps = new[] { game.Add(1000, 0, 2, ShredPracticeArticulation.HammerPull),
                game.Add(1000, 1, 3, ShredPracticeArticulation.HammerPull) };
            foreach (var note in opens.Concat(hps)) scale(note, rate);
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            game.Seek(1000);
            void pickRows()
            {
                foreach (int row in new[] { firstRow, 1 - firstRow })
                    for (int i = 0; i < picks; i++) game.Press(105 + row * 9 + i);
            }
            void fretRows()
            {
                foreach (int row in new[] { firstRow, 1 - firstRow }) game.Press(101 + row * 10);
            }
            if (pickFirst) pickRows(); else fretRows();
            check(opens.Concat(hps).All(n => !n.HeadJudged), "two-row mixed chord waits for its complementary input");
            game.Seek(1000 + 15 * rate);
            if (pickFirst) fretRows(); else pickRows();
            check(opens.Concat(hps).All(n => n.HeadHit && headResult(n) == HitResult.Great),
                "two-row OPEN + HP chord commits Great on every member");
            check(breaks == 0, "both OPEN rows retain their extra-pick exemption");
        }

        foreach (int row in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (int anchors in new[] { 1, 2, 3 })
        foreach (int fretPhase in new[] { 0, 1, 2 })
        {
            using var game = new TestSession(rate: rate);
            int key = 100 + row * 9;
            var first = game.Add(500, row, 0);
            var second = game.Add(700, row, 0);
            var open = game.Add(1000, row, 0, duration: 600);
            var hp = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull);
            foreach (var note in new[] { first, second, open, hp }) scale(note, rate);
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            game.Seek(500); for (int i = 0; i < anchors; i++) game.Press(key + 5 + i);
            game.Seek(700); game.Press(key + 5 + anchors);
            check(first.HeadHit && second.HeadHit, "buffered fixture establishes an OPEN shred");
            if (fretPhase == 0) { game.Seek(1000 - 20 * rate); game.Press(key + 1); }
            game.Seek(1000); game.Release(key + 5 + anchors);
            if (fretPhase == 1) { game.Seek(1000 + 5 * rate); game.Press(key + 1); }
            game.FlushPicks();
            if (fretPhase == 2)
            {
                check(!hp.HeadJudged, "buffered OPEN surplus leaves HP awaiting its actual gesture");
                game.Press(key + 1);
            }
            check(open.IsHolding && hp.HeadHit && headResult(hp) == HitResult.Great,
                "a shred return and free HP coexist before, during or after the buffer");
            check(breaks == 0, "buffered mixed OPEN gesture creates no overstrum");
            game.Seek(1600); open.CheckExpiry();
            check(open.Result.Type == HitResult.Great, "mixed shred attack keeps the OPEN sustain alive");
        }

        foreach (int row in new[] { 0, 1 })
        {
            int key = 100 + row * 9;
            using (var game = new TestSession())
            {
                var open = game.Add(1000, row, 0);
                var hp = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull);
                game.Seek(500); game.Press(key + 1);
                game.Seek(1000); for (int i = 0; i < 4; i++) game.Press(key + 5 + i);
                check(!open.HeadJudged && !hp.HeadJudged, "holding an HP fret beforehand is not a free HP gesture");
                game.Seek(1101); open.CheckExpiry(); hp.CheckExpiry();
                check(!open.HeadHit && !hp.HeadHit, "unperformed HP does not become automatic Great from an OPEN pick");
            }
            using (var game = new TestSession())
            {
                var open = game.Add(1000, row, 0);
                var hp = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull);
                game.Seek(1000); game.Press(key + 1);
                check(!open.HeadJudged && !hp.HeadJudged, "a hammer-on does not replace the OPEN pick");
                game.Press(105 + (1 - row) * 9);
                check(!open.HeadHit && !hp.HeadHit, "the other row's pick cannot pay the OPEN");
            }
            using (var game = new TestSession())
            {
                var open = game.Add(1000, row, 0);
                var hps = new[] { game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull),
                    game.Add(1000, row, 4, ShredPracticeArticulation.HammerPull) };
                game.Seek(500); game.Press(key + 2);
                game.Seek(1000); game.Press(key + 1); game.Press(key + 3);
                game.Press(key + 5); game.Press(key + 6); game.Press(key + 7);
                check(hps.All(n => !n.HeadJudged), "OPEN does not bypass a blocking fret inside an HP chord");
                game.Seek(1020); game.Release(key + 2);
                check(open.HeadHit && hps.All(n => n.HeadHit && headResult(n) == HitResult.Great),
                    "a valid correcting pull-off can complete the mixed HP chord");
            }
            using (var game = new TestSession())
            {
                game.Add(500, row, 0); game.Add(700, row, 0);
                var open = game.Add(1000, row, 0, duration: 600);
                var hp = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull);
                game.Seek(500); game.Press(key + 5); game.Press(key + 6);
                game.Seek(700); game.Press(key + 7);
                game.Seek(1000); game.Press(key + 1); game.Release(key + 7);
                game.Release(key + 5); game.Release(key + 6); game.FlushPicks();
                check(!open.HeadJudged && !hp.HeadJudged, "releasing every pick cancels a mixed OPEN shred return");
                game.Press(key + 5);
                check(open.IsHolding && hp.HeadHit && headResult(hp) == HitResult.Great,
                    "a fresh OPEN pick recovers a cancelled return with its real HP gesture retained");
            }
            foreach (bool openSustain in new[] { false, true })
            foreach (double duration in new[] { 0d, 500 })
            {
                using var game = new TestSession();
                TestNote? open = null;
                if (openSustain)
                {
                    open = game.Add(500, row, 0, duration: 2000);
                    game.Seek(500); game.Press(key + 5);
                }
                var hp = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull, duration);
                game.Seek(700); game.Press(key + 1);
                game.Seek(1000); game.Press(key + 6);
                check(hp.HeadHit && headResult(hp) == HitResult.Ok,
                    "an actual picked HP without a co-timed OPEN still earns OK, including over an OPEN extension");
                if (open != null) check(open.IsHolding, "picking a later HP does not interrupt the unrelated OPEN sustain");
            }
            using (var game = new TestSession())
            {
                var open = game.Add(1000, row, 0);
                var free = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull);
                var picked = game.Add(1000, 1 - row, 2, ShredPracticeArticulation.HammerPull);
                int other = 100 + (1 - row) * 9;
                game.Seek(500); game.Press(other + 1);
                game.Seek(1000); game.Press(key + 5); game.Press(key + 6); game.Press(other + 5);
                game.Press(key + 1);
                check(open.HeadHit && headResult(free) == HitResult.Great && headResult(picked) == HitResult.Ok,
                    "OPEN pick exemption stays in its own row; another row's genuinely picked HP remains OK");
            }
        }
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (bool bothRows in new[] { false, true })
        {
            var map = new Beatmap<ShredHitObject>();
            int[] rows = { 0 };
            if (bothRows) rows = new[] { 0, 1 };
            foreach (int row in rows)
            {
                map.HitObjects.Add(new ShredHitObject { StartTime = 1000, Row = row, Fret = 0, Duration = 1000 });
                foreach (int fret in new[] { 2, 3 })
                    map.HitObjects.Add(new ShredHitObject { StartTime = 1000, Row = row, Fret = fret,
                        Articulation = ShredPracticeArticulation.HammerPull });
                map.HitObjects.Add(new ShredHitObject { StartTime = 1500, Row = row, Fret = 2,
                    Articulation = ShredPracticeArticulation.HammerPull });
                map.HitObjects.Add(new ShredHitObject { StartTime = 2000, Row = row, Fret = 0 });
                map.HitObjects.Add(new ShredHitObject { StartTime = 2000, Row = row, Fret = 4,
                    Articulation = ShredPracticeArticulation.HammerPull });
            }
            map.HitObjects.Sort((a, b) => a.StartTime.CompareTo(b.StartTime));
            using var game = new TestSession(rate: rate);
            var notes = map.HitObjects.Select(n => game.Add(n.StartTime, n.Row, n.Fret, n.Articulation, n.Duration)).ToArray();
            foreach (var note in notes) scale(note, rate);
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            var previous = new HashSet<ShredAction>();
            foreach (var frame in new ShredAutoGenerator(map).Generate().Frames.OfType<ShredReplayFrame>())
            {
                game.Seek(frame.Time);
                var current = frame.Actions.ToHashSet();
                foreach (var action in previous.Except(current).Order()) game.Release((int)action);
                foreach (var action in current.Except(previous).Order()) game.Press((int)action);
                typeof(osu.Game.Rulesets.Shred.UI.ShredPlayfield).GetMethod("checkHeldSustains", hidden)!.Invoke(game.Field, null);
                foreach (var note in notes) note.CheckExpiry();
                previous = current;
            }
            game.Seek(2200); game.Field.ProcessPendingPicks();
            foreach (var note in notes) note.CheckExpiry();
            check(notes.All(n => n.HeadHit && n.Judged && n.Result.Type == HitResult.Great && headResult(n) == HitResult.Great),
                "actual autoplay preserves Great for simultaneous Open + HP and later HPs over Open sustains");
            check(breaks == 0 && previous.Count == 0, "mixed Open + HP autoplay leaves no overstrums or stuck inputs");
        }
        Console.WriteLine($"PASS v0.3.0 Open + HP: {checks} mixed-gesture, sustain and scoring checks");
    }
}
