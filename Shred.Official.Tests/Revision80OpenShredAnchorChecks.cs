using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Scoring;
using osu.Game.Rulesets.Shred.UI;

internal static partial class GameplayChecks
{
    public static void RunRevision80OpenShredAnchors(bool anchorsOnly = false)
    {
        int checks = 0;
        void check(bool condition, string message)
        {
            if (!condition) throw new Exception("Open shred anchors: " + message);
            checks++;
        }
        void setRate(IEnumerable<TestNote> notes, double rate)
        {
            foreach (var note in notes)
            {
                note.HitObject.TimingWindows.SpeedMultiplier = rate;
                foreach (var head in note.HitObject.NestedHitObjects)
                    if (head.HitWindows is ShredHitWindows windows) windows.SpeedMultiplier = rate;
            }
        }
        void sustainFrame(TestSession game)
            => typeof(ShredPlayfield).GetMethod("checkHeldSustains", hidden)!.Invoke(game.Field, null);

        if (!anchorsOnly)
        {
            // A simultaneous pair of Opens is one strum even though its picks
            // are on different rows. Its first return may keep either row's
            // pick, and extra picks used for an Open remain part of that gesture.
            foreach (double rate in new[] { .5, 1, 2 })
            foreach (int anchorRow in new[] { 0, 1 })
            foreach (bool extraPicks in new[] { false, true })
            foreach (bool initialLong in new[] { false, true })
            {
                using var game = new TestSession(rate: rate);
                TestNote[] pair(double time, double duration = 0)
                    => new[] { game.Add(time, 0, 0, duration: duration), game.Add(time, 1, 0, duration: duration) };
                var first = pair(1000, initialLong ? 400 : 0);
                var second = pair(1400);
                var third = pair(1800);
                var fourth = pair(2200);
                setRate(first.Concat(second).Concat(third).Concat(fourth), rate);
                int[] picks = extraPicks ? new[] { 105, 106, 114, 115 } : new[] { 105, 114 };
                int anchor = 105 + anchorRow * 9;
                int[] mobile = picks.Where(p => p != anchor).ToArray();
                int breaks = 0; game.Field.Overstrum += _ => breaks++;
                string label = $"rate={rate}, anchorRow={anchorRow}, extra={extraPicks}, initialLong={initialLong}";

                game.Seek(1000); foreach (int pick in picks) game.Press(pick);
                check(first.All(n => n.HeadHit) && second.All(n => !n.HeadJudged), "both-row Open start hits only its own heads: " + label);
                game.Seek(1400); foreach (var note in first) note.CheckExpiry();
                if (initialLong) check(first.All(n => n.Result.Type == HitResult.Great), "both initial Open tails finish before the return: " + label);
                for (int i = 0; i < mobile.Length; i++)
                {
                    game.Release(mobile[i]);
                    check(second.All(n => !n.HeadJudged), "Open pair waits for the completed and buffered return: " + label);
                }
                game.FlushPicks(); sustainFrame(game);
                check(second.All(n => n.HeadHit && n.Result.Type == HitResult.Great), "one retained row pick plays both Open heads on release: " + label);
                game.Seek(1800); foreach (int pick in mobile) game.Press(pick);
                check(third.All(n => n.HeadHit && n.Result.Type == HitResult.Great), "both Open rows continue on the next physical strum: " + label);
                game.Seek(2200); foreach (int pick in mobile) game.Release(pick); game.FlushPicks();
                check(fourth.All(n => n.HeadHit && n.Result.Type == HitResult.Great) && breaks == 0,
                    "both Open rows continue on another return without overstrum: " + label);
            }

            foreach (int anchorRow in new[] { 0, 1 })
            foreach (double rate in new[] { .5, 1, 2 })
            {
                using var game = new TestSession(rate: rate);
                var first = new[] { game.Add(1000, 0, 0), game.Add(1000, 1, 0) };
                var next = new[] { game.Add(1400, 0, 0), game.Add(1400, 1, 0) };
                setRate(first.Concat(next), rate);
                int anchor = 105 + anchorRow * 9;
                int mobile = 105 + (1 - anchorRow) * 9;
                game.Seek(1000); game.Press(anchor); game.Press(mobile);
                check(first.All(n => n.HeadHit), "release-all cancellation fixture starts both Open rows");
                game.Seek(1400); game.Release(mobile);
                check(next.All(n => !n.HeadJudged), "the cross-row Open return is not committed immediately");
                game.Seek(1400 + 5 * rate); game.Release(anchor); game.FlushPicks();
                check(next.All(n => !n.HeadJudged), "releasing the last anchor cancels both Open heads together");
                game.Press(anchor); game.Press(mobile);
                check(next.All(n => n.HeadHit && n.Result.Type == HitResult.Great), "normal picks recover a cancelled cross-row Open return");
            }

            // A single-row gesture has no authority to invent an attack on the
            // other row. Cross-row coverage must come from the original strum.
            foreach (int row in new[] { 0, 1 })
            {
                using var game = new TestSession();
                int key = 105 + row * 9;
                var first = game.Add(1000, row, 0);
                var other = game.Add(1400, 1 - row, 0);
                game.Seek(1000); game.Press(key); game.Press(key + 1);
                check(first.HeadHit, "single-row control starts its own Open");
                game.Seek(1400); game.Release(key + 1); game.FlushPicks();
                check(!other.HeadJudged, "a single-row Open group cannot return onto an unrelated other-row Open");
            }
        }

        // Reproduce the reported Open -> three-note transition. The retained
        // pick helped start the chord; it does not lock the first return anchor.
        foreach (int row in new[] { 0, 1 })
        foreach (bool initialLong in new[] { false, true })
        foreach (int chosenAnchor in new[] { 0, 1, 2 })
        {
            using var game = new TestSession();
            int key = 100 + row * 9;
            var open = game.Add(1000, row, 0, duration: initialLong ? 200 : 0);
            var returnedOpen = game.Add(1200, row, 0);
            TestNote[] chord(double time) => Enumerable.Range(1, 3).Select(f => game.Add(time, row, f)).ToArray();
            var first = chord(1600);
            var next = chord(2000);
            var last = chord(2400);
            int[] picks = { key + 5, key + 6, key + 7 };
            int anchor = picks[chosenAnchor];
            int[] mobile = picks.Where(p => p != anchor).ToArray();
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            string label = $"row={row}, long={initialLong}, chosenAnchor={chosenAnchor}";

            game.Seek(1000); game.Press(key + 5); game.Press(key + 8);
            check(open.HeadHit, "Open transition begins with two picks: " + label);
            game.Seek(1200); open.CheckExpiry(); game.Release(key + 8); game.FlushPicks();
            check(returnedOpen.HeadHit, "one pick is retained after the Open return: " + label);
            game.Seek(1500); foreach (int fret in Enumerable.Range(key, 3)) game.Press(fret);
            game.Seek(1600); game.Press(key + 6);
            check(first.All(n => !n.HeadJudged), "one new pick plus the retained pick cannot pay a three-note chord: " + label);
            game.Press(key + 7);
            check(first.All(n => n.HeadHit), "two fresh picks complete the three-note chord using the retained pick: " + label);
            game.Seek(2000); foreach (int pick in mobile) game.Release(pick);
            check(next.All(n => !n.HeadJudged), "first changed-anchor return keeps the release buffer: " + label);
            game.FlushPicks();
            check(next.All(n => n.HeadHit && n.Result.Type == HitResult.Great), "the first return accepts any one retained member, including a newly pressed pick: " + label);
            game.Seek(2400); foreach (int pick in mobile) game.Press(pick);
            check(last.All(n => n.HeadHit && n.Result.Type == HitResult.Great) && breaks == 0,
                "the changed anchor supports the next full strum without overstrum: " + label);
        }

        // The same first-return rule applies without any preceding Open, and
        // with the original and newly retained picks on opposite rows.
        foreach (var shape in new[] { (2, 0), (0, 2), (3, 0), (0, 3), (2, 1), (1, 2), (2, 2) })
        {
            int[] picks = Enumerable.Range(105, shape.Item1).Concat(Enumerable.Range(114, shape.Item2)).ToArray();
            int[] frets = Enumerable.Range(100, shape.Item1).Concat(Enumerable.Range(109, shape.Item2)).ToArray();
            foreach (int initialAnchor in new[] { picks[0], picks[^1] }.Distinct())
            foreach (int firstReturnAnchor in picks)
            {
                using var game = new TestSession();
                TestNote[] chord(double time) => Enumerable.Range(1, shape.Item1).Select(f => game.Add(time, 0, f))
                    .Concat(Enumerable.Range(1, shape.Item2).Select(f => game.Add(time, 1, f))).ToArray();
                var first = chord(1000);
                var next = chord(1400);
                var last = chord(1800);
                var mobile = picks.Where(p => p != firstReturnAnchor).ToArray();
                string label = $"shape={shape}, initial={initialAnchor}, return={firstReturnAnchor}";
                game.Seek(500); game.Press(initialAnchor);
                game.Seek(900); foreach (int fret in frets) game.Press(fret);
                game.Seek(1000); foreach (int pick in picks.Where(p => p != initialAnchor)) game.Press(pick);
                check(first.All(n => n.HeadHit), "generic retained-pick startup completes normally: " + label);
                game.Seek(1400); foreach (int pick in mobile) game.Release(pick); game.FlushPicks();
                check(next.All(n => n.HeadHit && n.Result.Type == HitResult.Great), "generic first return may keep any original member: " + label);
                game.Seek(1800); foreach (int pick in mobile) game.Press(pick);
                check(last.All(n => n.HeadHit && n.Result.Type == HitResult.Great), "generic new anchor continues through the next press: " + label);
            }
        }

        // The first-anchor flexibility must not bypass the existing stop
        // buffer or make an incomplete mobile group produce a free return.
        foreach (int row in new[] { 0, 1 })
        {
            using var game = new TestSession();
            int key = 100 + row * 9;
            TestNote[] chord(double time) => Enumerable.Range(1, 3).Select(f => game.Add(time, row, f)).ToArray();
            var first = chord(1000);
            var next = chord(1400);
            game.Seek(500); game.Press(key + 5);
            game.Seek(900); foreach (int fret in Enumerable.Range(key, 3)) game.Press(fret);
            game.Seek(1000); game.Press(key + 6); game.Press(key + 7);
            check(first.All(n => n.HeadHit), "changed-anchor stop fixture starts normally");
            game.Seek(1400); game.Release(key + 5);
            game.FlushPicks();
            check(next.All(n => !n.HeadJudged), "releasing only the original anchor leaves two contacts and does not trigger a return");
            game.Release(key + 6); game.Release(key + 7); game.FlushPicks();
            check(next.All(n => !n.HeadJudged), "stopping all contacts cancels the first changed-anchor return");
            game.Press(key + 5); game.Press(key + 6); game.Press(key + 7);
            check(next.All(n => n.HeadHit), "a normal full pick still recovers after cancelling the changed-anchor return");
        }

        foreach (int row in new[] { 0, 1 })
        {
            using var game = new TestSession();
            int key = 100 + row * 9;
            TestNote[] chord(double time) => Enumerable.Range(1, 3).Select(f => game.Add(time, row, f)).ToArray();
            var groups = new[] { 1000d, 1400, 1800, 2200, 2600 }.Select(chord).ToArray();
            game.Seek(900); foreach (int fret in Enumerable.Range(key, 3)) game.Press(fret);
            game.Seek(1000); game.Press(key + 5); game.Press(key + 6); game.Press(key + 7);
            check(groups[0].All(n => n.HeadHit), "ordinary full attack establishes a three-pick gesture");
            game.Seek(1400); game.Release(key + 6); game.Release(key + 7); game.FlushPicks();
            check(groups[1].All(n => n.HeadHit), "the first full return chooses its anchor");
            game.Seek(1800); game.Press(key + 6); game.Press(key + 7);
            check(groups[2].All(n => n.HeadHit), "the next complete physical attack opens a new return choice");
            game.Seek(2200); game.Release(key + 5); game.Release(key + 7);
            check(groups[3].All(n => !n.HeadJudged), "a later changed-anchor return still waits for its stop buffer");
            game.FlushPicks();
            check(groups[3].All(n => n.HeadHit && n.Result.Type == HitResult.Great),
                "the next return may retain a different pick after a complete physical attack");
            game.Seek(2600); game.Press(key + 5); game.Press(key + 7);
            check(groups[4].All(n => n.HeadHit), "the second chosen anchor supports the following physical attack");
        }

        if (!anchorsOnly)
        {
            foreach (int retainedRow in new[] { 0, 1 })
            foreach (bool initialLong in new[] { false, true })
            {
                using var game = new TestSession();
                int oppositeRow = 1 - retainedRow;
                int retainedPick = 105 + retainedRow * 9;
                int freshPick = 105 + oppositeRow * 9;
                var opens = new[] { game.Add(1000, 0, 0, duration: initialLong ? 400 : 0), game.Add(1000, 1, 0, duration: initialLong ? 400 : 0) };
                var returnedOpens = new[] { game.Add(1400, 0, 0), game.Add(1400, 1, 0) };
                TestNote[] chord(double time) => new[] { game.Add(time, retainedRow, 1), game.Add(time, oppositeRow, 1), game.Add(time, oppositeRow, 2) };
                var first = chord(1800);
                var next = chord(2200);
                var last = chord(2600);
                game.Seek(1000); game.Press(retainedPick); game.Press(freshPick);
                check(opens.All(n => n.HeadHit), "two-row Open transition starts normally");
                game.Seek(1400); foreach (var open in opens) open.CheckExpiry(); game.Release(freshPick); game.FlushPicks();
                check(returnedOpens.All(n => n.HeadHit), "two-row Open transition returns with one retained contact");
                game.Seek(1700); game.Press(100 + retainedRow * 9); game.Press(100 + oppositeRow * 9); game.Press(101 + oppositeRow * 9);
                game.Seek(1800); game.Press(freshPick); game.Press(freshPick + 1);
                check(first.All(n => n.HeadHit), "retained Open contact plus two fresh picks complete the cross-row regular chord");
                game.Seek(2200); game.Release(retainedPick); game.Release(freshPick + 1); game.FlushPicks();
                check(next.All(n => n.HeadHit), "the regular return may leave a fresh contact on the opposite row");
                game.Seek(2600); game.Press(retainedPick); game.Press(freshPick + 1);
                check(last.All(n => n.HeadHit), "the new cross-row anchor continues the next regular attack");
            }

            // Free hammer-pulls overlaying a two-row Open strum retain their
            // own fret gestures and Great results throughout press/return cycles.
            // mode 0: frets first; 1: frets during the buffer; 2: frets after it.
            foreach (int anchorRow in new[] { 0, 1 })
            foreach (int mode in new[] { 0, 1, 2 })
            {
                using var game = new TestSession();
                TestNote[] chord(double time) => new[]
                {
                    game.Add(time, 0, 0), game.Add(time, 0, 1, ShredPracticeArticulation.HammerPull),
                    game.Add(time, 1, 0), game.Add(time, 1, 1, ShredPracticeArticulation.HammerPull),
                };
                var first = chord(1000);
                var next = chord(1400);
                var last = chord(1800);
                int anchor = 105 + anchorRow * 9;
                int mobile = 105 + (1 - anchorRow) * 9;
                int breaks = 0; game.Field.Overstrum += _ => breaks++;
                void pressFrets() { game.Press(100); game.Press(109); }
                void releaseFrets() { game.Release(100); game.Release(109); }
                string label = $"anchorRow={anchorRow}, gestureOrder={mode}";

                game.Seek(1000);
                if (mode == 0) pressFrets();
                game.Press(anchor); game.Press(mobile);
                if (mode != 0)
                {
                    check(first.All(n => !n.HeadJudged), "initial Open picks wait for the free HP gestures: " + label);
                    pressFrets();
                }
                check(first.All(n => n.HeadHit && n.Result.Type == HitResult.Great), "initial mixed Open + HP strum earns only Great: " + label);

                game.Seek(1200); releaseFrets();
                game.Seek(1400);
                if (mode == 0) pressFrets();
                game.Release(mobile);
                if (mode == 1) pressFrets();
                check(next.All(n => !n.HeadJudged), "mixed two-row return retains the cancellation buffer: " + label);
                game.FlushPicks();
                if (mode == 2)
                {
                    check(next.All(n => !n.HeadJudged), "buffered Open return cannot pick its overlaid HPs: " + label);
                    pressFrets();
                }
                check(next.All(n => n.HeadHit && n.Result.Type == HitResult.Great), "one-anchor mixed return earns Great for both Opens and both HPs: " + label);

                game.Seek(1600); releaseFrets();
                game.Seek(1800);
                if (mode == 0) pressFrets();
                game.Press(mobile);
                if (mode != 0)
                {
                    check(last.All(n => !n.HeadJudged), "the next physical Open strum cannot pick its overlaid HPs: " + label);
                    pressFrets();
                }
                check(last.All(n => n.HeadHit && n.Result.Type == HitResult.Great) && breaks == 0,
                    "one fresh Open pick completes the mixed two-row strum with free HPs and no overstrum: " + label);
            }

            foreach (int anchorRow in new[] { 0, 1 })
            {
                using var game = new TestSession();
                TestNote[] chord(double time) => new[]
                {
                    game.Add(time, 0, 0), game.Add(time, 0, 1, ShredPracticeArticulation.HammerPull),
                    game.Add(time, 1, 0), game.Add(time, 1, 1, ShredPracticeArticulation.HammerPull),
                };
                var first = chord(1000);
                var missing = chord(1400);
                var next = chord(1800);
                int anchor = 105 + anchorRow * 9;
                int mobile = 105 + (1 - anchorRow) * 9;
                game.Seek(1000); game.Press(100); game.Press(109); game.Press(anchor); game.Press(mobile);
                check(first.All(n => n.HeadHit), "missing-gesture fixture starts a legitimate mixed Open + HP strum");
                game.Seek(1400); game.Release(mobile); game.FlushPicks();
                check(missing.All(n => !n.HeadJudged), "held HP frets alone cannot succeed from a two-row Open return");
                game.Seek(1601); foreach (var note in missing) note.CheckExpiry();
                check(missing.All(n => n.HeadJudged && !n.HeadHit), "missing HP gestures let the atomic chord expire as a miss");
                game.Seek(1800); game.Press(mobile);
                check(next.All(n => !n.HeadJudged), "the next physical Open strum also cannot grant free or picked HP judgements");
                game.Seek(1820); game.Release(100); game.Release(109); game.Press(100); game.Press(109);
                check(next.All(n => n.HeadHit && n.Result.Type == HitResult.Great), "valid fret gestures recover the next mixed strum for full Great credit");
            }
        }
        Console.WriteLine($"PASS v0.3.0 Open shred anchors: {checks} both-row return, first-anchor and cancellation checks");
    }
}
