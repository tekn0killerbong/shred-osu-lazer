using osu.Game.Beatmaps;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Shred;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Rulesets.Shred.Objects.Drawables;
using osu.Game.Rulesets.Shred.Replays;

internal static partial class GameplayChecks
{
    public static void RunRevision76OpenLn()
    {
        int checks = 0;
        void check(bool value, string message) { if (!value) throw new Exception("Open LN: " + message); checks++; }
        void sustainFrame(TestSession game)
            => typeof(osu.Game.Rulesets.Shred.UI.ShredPlayfield).GetMethod("checkHeldSustains", hidden)!.Invoke(game.Field, null);
        HitResult headResult(TestNote note)
            => ((DrawableShredHoldHead)typeof(DrawableShredHitObject).GetField("head", hidden)!.GetValue(note)!).Result.Type;

        foreach (int row in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (int count in new[] { 1, 2, 3, 4 })
        {
            using var game = new TestSession(rate: rate);
            int key = 100 + row * 9;
            var open = game.Add(1000, row, 0, duration: 2000);
            var next = game.Add(3000, row, 0);
            int breaks = 0;
            game.Field.Overstrum += _ => breaks++;
            game.Seek(1000);
            for (int i = 0; i < count; i++) game.Press(key + 5 + i);
            sustainFrame(game);
            check(open.HeadHit && open.IsHolding && breaks == 0, "any same-row pick group starts and carries the open sustain");
            game.Seek(1400);
            game.Press(key); game.Press(key + 4); game.Release(key);
            sustainFrame(game);
            check(open.IsHolding, "changing held frets does not interrupt an open sustain");
            game.Release(key + 4);
            for (int i = 1; i < count; i++) game.Release(key + 5 + i);
            game.Seek(1600); game.Press(key + 6); game.Release(key + 5);
            game.Seek(1800); game.Press(key + 7); game.Release(key + 6);
            game.Seek(2000); game.Press(key + 8); game.Release(key + 7);
            sustainFrame(game);
            check(open.IsHolding && breaks == 0 && !next.HeadJudged, "overlapping handoffs keep one contact and never spend empty attacks on a later note");
            game.Seek(3000); open.CheckExpiry();
            check(open.Judged && open.Result.Type == HitResult.Great && !next.HeadJudged,
                "held tail completes while a following open still needs a fresh attack");
            game.Press(key + 5);
            check(next.HeadHit && breaks == 0, "a fresh pick plays the next open at the same timestamp as the tail");
        }

        foreach (int row in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        {
            int key = 100 + row * 9;
            using (var game = new TestSession(rate: rate))
            {
                var open = game.Add(1000, row, 0, duration: 2000);
                var later = game.Add(1600, row, 2);
                game.Seek(1000); game.Press(key + 5);
                game.Seek(1460); game.Press(key + 6); game.Release(key + 5);
                sustainFrame(game);
                check(open.IsHolding && !later.HeadJudged, "a handoff inside another head's early-Miss band does not miss that head");
                game.Seek(1600); game.Press(key + 1); game.Press(key + 7);
                check(later.HeadHit && open.IsHolding, "normal fretted attacks remain playable over an open extension");
            }
            using (var game = new TestSession(rate: rate))
            {
                var open = game.Add(1000, row, 0, duration: 2000);
                game.Seek(1000); game.Press(key + 5);
                game.Seek(1300); game.Press(105 + (1 - row) * 9); game.Release(key + 5);
                check(open.Judged && open.Result.Type == HitResult.Miss, "the other row cannot carry a released open sustain");
                game.Press(key + 6);
                check(open.Result.Type == HitResult.Miss, "a gap with no row pick cannot be repaired by a later handoff");
            }
            foreach (double early in new[] { 350d, 350.01 })
            {
                using var game = new TestSession(rate: rate);
                var open = game.Add(1000, row, 0, duration: 2000);
                open.HitObject.TimingWindows.SpeedMultiplier = rate;
                game.Seek(1000); game.Press(key + 5);
                game.Seek(3000 - early * rate); game.Release(key + 5);
                check(open.Judged && open.Result.Type == (early == 350 ? HitResult.Great : HitResult.Miss),
                    "open releases share the regular LN's real-time early-release boundary");
            }
            using (var game = new TestSession(rate: rate))
            {
                var open = game.Add(1000, row, 0, duration: 2000);
                game.Seek(500); game.Press(key + 5);
                game.Seek(1101); open.CheckExpiry();
                check(open.HeadJudged && !open.HeadHit, "holding a pick before the head without an attack does not play an open LN");
            }
            using (var game = new TestSession(rate: rate))
            {
                var open = game.Add(1000, row, 0, duration: 2000);
                game.Seek(1000); game.Press(key + 5);
                game.Ruleset.IsPaused.Value = true;
                game.Seek(1400); game.Release(key + 5); sustainFrame(game);
                check(open.IsHolding, "paused live release does not judge a sustain immediately");
                game.Ruleset.IsPaused.Value = false; sustainFrame(game);
                check(open.Judged && open.Result.Type == HitResult.Miss, "resuming checks the actual current pick state");
            }
            foreach (bool pickAfter in new[] { false, true })
            {
                using var game = new TestSession(rate: rate);
                var open = game.Add(1000, row, 0, ShredPracticeArticulation.HammerPull, 2000);
                game.Seek(500); game.Press(key);
                game.Seek(1000); game.Release(key);
                check(!open.HeadHit, "an open HP gesture alone cannot create a successful pickless sustain");
                if (pickAfter)
                {
                    game.Seek(1001); game.Press(key + 5); sustainFrame(game);
                    check(open.IsHolding && headResult(open) == HitResult.Great,
                        "a real HP gesture and a sustain pick can complete the head within the same Great window");
                }
                else
                {
                    game.Seek(1101); open.CheckExpiry();
                    check(open.HeadJudged && !open.HeadHit, "an open HP without a sustain pick expires as a miss");
                }
            }
            using (var game = new TestSession(rate: rate))
            {
                var regular = game.Add(1000, row, 2, duration: 2000);
                game.Seek(1000); game.Press(key + 1); game.Press(key + 5); game.Release(key + 5);
                sustainFrame(game);
                check(regular.IsHolding, "regular fretted LNs still depend on their fret rather than picks");
                game.Seek(1300); game.Release(key + 1);
                check(regular.Judged && regular.Result.Type == HitResult.Miss, "regular LN fret-release judgement is unchanged");
            }
        }
        using (var game = new TestSession(hero: true))
        {
            var open = game.Add(1000, 1, 0, duration: 2000);
            game.Seek(1000); game.Press(105);
            game.Seek(1500); game.Press(114); game.Release(105); sustainFrame(game);
            check(open.IsHolding, "OG keeps its existing pooled-pick mapping across a handoff");
            game.Release(114);
            check(open.Result.Type == HitResult.Miss, "OG still needs one pooled pick throughout the sustain");
        }

        foreach (double rate in new[] { .5, 1, 2 })
        foreach (bool bothRows in new[] { false, true })
        foreach (bool hammerPull in new[] { false, true })
        {
            var map = new Beatmap<ShredHitObject>();
            int[] rows = bothRows ? new[] { 0, 1 } : new[] { 0 };
            foreach (int row in rows)
            {
                map.HitObjects.Add(new ShredHitObject { StartTime = 1000, Row = row, Fret = 0, Duration = 2000,
                    Articulation = hammerPull ? ShredPracticeArticulation.HammerPull : ShredPracticeArticulation.Pick });
                foreach (int count in new[] { 1, 2, 3, 4 })
                    for (int fret = 1; fret <= count; fret++)
                        map.HitObjects.Add(new ShredHitObject { StartTime = 1100 + count * 350, Row = row, Fret = fret });
                map.HitObjects.Add(new ShredHitObject { StartTime = 3000, Row = row, Fret = 0, Duration = 1000 });
                map.HitObjects.Add(new ShredHitObject { StartTime = 4000, Row = row, Fret = 0 });
            }
            map.HitObjects.Sort((a, b) => a.StartTime.CompareTo(b.StartTime));
            using var game = new TestSession(rate: rate);
            var notes = map.HitObjects.Select(n => game.Add(n.StartTime, n.Row, n.Fret, n.Articulation, n.Duration)).ToArray();
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            var previous = new HashSet<ShredAction>();
            var frames = new ShredAutoGenerator(map).Generate().Frames.OfType<ShredReplayFrame>().ToArray();
            foreach (var frame in frames)
            {
                game.Seek(frame.Time);
                var current = frame.Actions.ToHashSet();
                foreach (var action in previous.Except(current).Order()) game.Release((int)action);
                foreach (var action in current.Except(previous).Order()) game.Press((int)action);
                sustainFrame(game);
                foreach (var note in notes) note.CheckExpiry();
                previous = current;
            }
            game.Seek(4500); game.Field.ProcessPendingPicks();
            foreach (var note in notes) note.CheckExpiry();
            check(notes.All(n => n.HeadHit && n.Judged && n.Result.Type == HitResult.Great),
                "autoplay completes open sustains, inner 1–4-note chords, two rows and adjacent open tails: " + rate + ", " + bothRows + ", " + hammerPull);
            check(breaks == 0 && previous.Count == 0, "autoplay handoffs leave no overstrums or stuck keys");
            check(notes.Where(n => n.HitObject.IsOpenLong).All(n => headResult(n) == HitResult.Great),
                "autoplay preserves Great HP attacks instead of picking them for OK");
        }
        Console.WriteLine($"PASS v0.3.0 Open LN: {checks} gameplay and autoplay checks");
    }
}
