using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Objects.Drawables;
using osu.Game.Rulesets.Shred.Scoring;

internal static partial class GameplayChecks
{
    public static void RunRevision73()
    {
        int checks = 0;
        void check(bool value, string message) { if (!value) throw new Exception("v73 gameplay: " + message); checks++; }
        HitResult result(TestNote note) => note.HitObject.IsLong
            ? ((DrawableShredHoldHead)typeof(DrawableShredHitObject).GetField("head", hidden)!.GetValue(note)!).Result.Type
            : note.Result.Type;
        foreach (int row in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (double duration in new[] { 0d, 500 })
        foreach (int mask in Enumerable.Range(1, 31))
        foreach (int source in Enumerable.Range(0, 5))
        foreach (bool sourceFirst in new[] { false, true })
        {
            using var game = new TestSession(rate: rate);
            int key = 100 + row * 9, other = 100 + (1 - row) * 9 + source;
            var chord = Enumerable.Range(0, 5).Where(f => (mask & (1 << f)) != 0)
                .Select(f => game.Add(1000, row, f + 1, ShredPracticeArticulation.HammerPull, duration)).ToArray();
            game.Seek(500);
            if (sourceFirst) game.Press(other);
            foreach (int fret in Enumerable.Range(0, 5).Where(f => (mask & (1 << f)) != 0)) game.Press(key + fret);
            if (!sourceFirst) game.Press(other);
            game.Seek(1000); game.Release(other);
            check(chord.All(n => n.HeadHit && result(n) == HitResult.Great), "cross-row release plays every eligible held HP with no prior hit or pick");
        }
        foreach (int row in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (double offset in new[] { -165d, -100.01, -100, 0, 100, 100.01 })
        {
            using var game = new TestSession(rate: rate);
            int source = 100 + (1 - row) * 9;
            var chord = new[] { 2, 3 }.Select(f => game.Add(1000, row, f, ShredPracticeArticulation.HammerPull)).ToArray();
            foreach (var note in chord) note.HitObject.TimingWindows.SpeedMultiplier = rate;
            game.Seek(500); game.Press(source); game.Press(101 + row * 9); game.Press(102 + row * 9);
            game.Seek(1000 + offset * rate); game.Release(source);
            if (offset < -100)
            {
                check(chord.All(n => !n.HeadJudged), "early foreign-row release is ignored, not an immediate miss");
                game.Press(source); game.Seek(1000); game.Release(source);
                check(chord.All(n => n.HeadHit), "ignored release leaves cross-row chord recoverable");
            }
            else check(chord.All(n => n.HeadJudged && n.HeadHit == (offset <= 100)), "cross-row release respects inclusive real-time Great limits");
        }
        foreach (int row in new[] { 0, 1 })
        {
            int key = 100 + row * 9, other = 100 + (1 - row) * 9;
            foreach (bool localFirst in new[] { false, true })
            {
                using var game = new TestSession();
                var first = game.Add(1000, localFirst ? row : 1 - row, 2, ShredPracticeArticulation.HammerPull);
                var next = game.Add(1040, localFirst ? 1 - row : row, 2, ShredPracticeArticulation.HammerPull);
                game.Seek(500); game.Press(key); game.Press(key + 1); game.Press(other + 1);
                game.Seek(1000); game.Release(key);
                check(first.HeadHit && !next.HeadJudged, "one release selects one chord before judging either row");
                game.Release(key);
                check(!next.HeadJudged, "duplicate release does not act as another attack");
            }
            foreach (bool pickedFirst in new[] { false, true })
            {
                using var game = new TestSession();
                var local = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull);
                var remote = game.Add(1000, 1 - row, 2, ShredPracticeArticulation.HammerPull);
                var regular = game.Add(1000, 1 - row, 3);
                game.Seek(500); game.Press(key); game.Press(key + 1); game.Press(other + 1); game.Press(other + 2);
                game.Seek(1000);
                if (pickedFirst) game.Press(other + 5);
                game.Release(key);
                if (!pickedFirst)
                {
                    check(!local.HeadJudged && !remote.HeadJudged && !regular.HeadJudged, "two-row mixed chord still waits for regular pick");
                    game.Press(other + 5);
                }
                check(local.HeadHit && remote.HeadHit && regular.HeadHit, "cross-row pull-off completes mixed chord once all requirements are paid");
            }
            foreach (string guard in new[] { "missing", "newer extra", "paused", "fake release", "pick release" })
            {
                using var game = new TestSession();
                var target = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull);
                game.Seek(500);
                if (guard != "missing") game.Press(key + 1);
                if (guard == "newer extra") game.Press(key + 4);
                if (guard != "fake release") game.Press(guard == "pick release" ? other + 5 : other);
                game.Seek(1000);
                if (guard == "paused") game.Ruleset.IsPaused.Value = true;
                game.Release(guard == "pick release" ? other + 5 : other);
                check(!target.HeadJudged, "cross-row release respects guard: " + guard);
            }
            foreach (int fret in new[] { 0, 2 })
            {
                using var game = new TestSession();
                var target = game.Add(1000, row, fret);
                game.Seek(500); game.Press(other);
                if (fret != 0) game.Press(key + fret - 1);
                game.Seek(1000); game.Release(other);
                check(!target.HeadJudged, "cross-row release never supplies regular fretted/OPEN pick");
                game.Press(key + 5);
                check(target.HeadHit, "regular target remains playable by pick");
            }
            using (var game = new TestSession())
            {
                var open = game.Add(1000, row, 0, ShredPracticeArticulation.HammerPull);
                game.Seek(500); game.Press(other); game.Seek(1000); game.Release(other);
                check(open.HeadHit, "foreign-row release can play OPEN HP when its target row is open");
            }
            using (var game = new TestSession())
            {
                var first = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull);
                var second = game.Add(1000, row, 3, ShredPracticeArticulation.HammerPull);
                game.Seek(500); game.Press(other); game.Press(key + 1); game.Press(key + 2);
                game.Seek(1000); game.Press(key + 5); game.Release(other);
                check(first.HeadHit && second.HeadHit && result(first) == HitResult.Ok && result(second) == HitResult.Great,
                    "cross-row release does not upgrade a previously picked HP to Great");
            }
            foreach (double tail in new[] { 1000d, 2000 })
            {
                using var game = new TestSession();
                var sustain = game.Add(500, 1 - row, 1, duration: tail - 500);
                var target = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull, 500);
                game.Seek(500); game.Press(other); game.Press(other + 5); game.Press(key + 1);
                game.Seek(1000); game.Release(other);
                check(sustain.Judged && sustain.Result.Type == (tail == 1000 ? HitResult.Great : HitResult.Miss), "released LN still gets its own tail judgement");
                check(target.HeadHit && target.IsHolding, "LN release can start the held HP LN on the opposite row");
            }
        }
        checks += checkDirectionalCrossRowPullOffs();
        Console.WriteLine($"PASS v0.2.1 (v73): {checks} cross-row pull-off checks");
    }

    private static int checkDirectionalCrossRowPullOffs()
    {
        int checks = 0;
        void check(bool value, string message) { if (!value) throw new Exception("v73 direction: " + message); checks++; }
        int[][] orders = { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 },
            new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };

        foreach (int row in new[] { 0, 1 })
        foreach (bool mirror in new[] { false, true })
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (int[] order in orders)
        foreach (bool targetFirst in new[] { false, true })
        {
            int sourceKey = 100 + row * 9, targetKey = 100 + (1 - row) * 9 + 2;
            int fret(int index) => mirror ? 4 - index : index;
            int[] source = { fret(0), fret(1), fret(4) }; // ASG, or its horizontal mirror.

            foreach (int[] releases in new[] { new[] { 0, 1 }, new[] { 1, 0 }, new[] { 2 } }.Concat(orders))
            {
                using var game = new TestSession(rate: rate);
                var target = game.Add(1000, 1 - row, 3, ShredPracticeArticulation.HammerPull);
                game.Seek(500);
                if (targetFirst) game.Press(targetKey);
                foreach (int i in order) game.Press(sourceKey + source[i]);
                if (!targetFirst) game.Press(targetKey);
                game.Seek(1000);
                var released = new HashSet<int>();
                foreach (int i in releases)
                {
                    game.Release(sourceKey + source[i]); released.Add(i);
                    bool ready = released.Contains(2) || (released.Contains(0) && released.Contains(1));
                    check(target.HeadHit == ready && target.HeadJudged == ready,
                        "ASG+C: A or S alone is ignored; AS, G or ASG releases play C, in either release order");
                }
            }
            using (var game = new TestSession(rate: rate))
            {
                var target = game.Add(1000, 1 - row, 3, ShredPracticeArticulation.HammerPull);
                game.Seek(500);
                foreach (int i in order) game.Press(sourceKey + source[i]);
                game.Seek(1000); game.Press(targetKey);
                check(target.HeadHit, "ASG held does not block hammer-on C on the other row");
            }
        }

        foreach (int row in new[] { 0, 1 })
        foreach (bool mirror in new[] { false, true })
        {
            int sourceKey = 100 + row * 9, targetKey = 100 + (1 - row) * 9 + 2;
            int fret(int index) => mirror ? 4 - index : index;
            using (var game = new TestSession())
            {
                var target = game.Add(1000, 1 - row, 3, ShredPracticeArticulation.HammerPull);
                game.Seek(500); game.Press(sourceKey + fret(0)); game.Press(sourceKey + fret(1)); game.Press(targetKey);
                game.Seek(950); game.Release(sourceKey + fret(0));
                check(!target.HeadJudged, "release towards the remaining blocking fret is ignored");
                game.Press(sourceKey + fret(0));
                game.Seek(1000); game.Release(sourceKey + fret(1));
                check(target.HeadHit, "opposite release reverses direction; older held frets behind the target are allowed");
            }
            foreach (bool targetLast in new[] { false, true })
            {
                using var game = new TestSession();
                var target = game.Add(1000, row, fret(1) + 1, ShredPracticeArticulation.HammerPull);
                game.Seek(500); game.Press(sourceKey + fret(0));
                if (!targetLast) game.Press(sourceKey + fret(1));
                game.Press(sourceKey + fret(2)); game.Press(sourceKey + fret(3));
                if (targetLast) game.Press(sourceKey + fret(1));
                game.Seek(1000); game.Release(sourceKey + fret(0));
                check(target.HeadHit == targetLast && target.HeadJudged == targetLast,
                    "same-row ASDF -> S keeps its existing press-order eligibility");
            }
            using (var game = new TestSession())
            {
                var target = game.Add(1000, 1 - row, 3);
                game.Seek(500); game.Press(sourceKey + fret(0)); game.Press(sourceKey + fret(1));
                game.Press(sourceKey + fret(4)); game.Press(targetKey);
                game.Seek(1000); game.Release(sourceKey + fret(4));
                check(!target.HeadJudged, "directional cross-row release never supplies a regular note's pick");
                game.Press(100 + (1 - row) * 9 + 5);
                check(target.HeadHit, "regular picks keep independent per-row fret eligibility");
            }
            using (var game = new TestSession())
            {
                var chord = new[] { 2, 3 }.Select(f => game.Add(1000, 1 - row, fret(f) + 1,
                    ShredPracticeArticulation.HammerPull, duration: 500)).ToArray();
                game.Seek(500); game.Press(sourceKey + fret(0)); game.Press(sourceKey + fret(1)); game.Press(sourceKey + fret(4));
                foreach (var note in chord) game.Press(100 + (1 - row) * 9 + note.HitObject.Fret - 1);
                game.Seek(1000); game.Release(sourceKey + fret(0));
                check(chord.All(n => !n.HeadJudged), "blocking source fret leaves every member of an HP LN chord pending");
                game.Release(sourceKey + fret(1));
                check(chord.All(n => n.HeadHit && n.IsHolding), "cleared release side starts the complete HP LN chord");
            }
            foreach (bool picked in new[] { false, true })
            {
                using var game = new TestSession();
                var local = game.Add(1000, row, fret(1) + 1,
                    picked ? ShredPracticeArticulation.Pick : ShredPracticeArticulation.HammerPull);
                var remote = game.Add(1000, 1 - row, 3, ShredPracticeArticulation.HammerPull);
                game.Seek(500); game.Press(sourceKey + fret(0)); game.Press(sourceKey + fret(4));
                game.Press(sourceKey + fret(1)); game.Press(targetKey);
                game.Seek(1000); game.Release(sourceKey + fret(0));
                if (picked)
                {
                    check(!local.HeadJudged && !remote.HeadJudged, "directional release does not bypass the regular member of a two-row chord");
                    game.Press(sourceKey + 5);
                }
                check(local.HeadHit && remote.HeadHit, "source frets belonging to this same chord are not extra blockers");
            }
            using (var game = new TestSession())
            {
                var sustain = game.Add(500, row, fret(1) + 1, duration: 1000);
                var target = game.Add(1000, 1 - row, 3, ShredPracticeArticulation.HammerPull);
                game.Seek(400); game.Press(sourceKey + fret(0)); game.Press(sourceKey + fret(4));
                game.Seek(500); game.Press(sourceKey + fret(1)); game.Press(sourceKey + 5); game.Press(targetKey);
                check(sustain.IsHolding, "source-row LN fixture starts successfully");
                game.Seek(1000); game.Release(sourceKey + fret(0));
                check(target.HeadHit && sustain.IsHolding, "holding another LN preserves the existing sustain exemption across rows");
            }
        }
        return checks;
    }
}
