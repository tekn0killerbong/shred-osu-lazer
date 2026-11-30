using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Objects.Drawables;
using osu.Game.Rulesets.Shred.Scoring;
using osu.Game.Rulesets.Shred.UI;

internal static partial class GameplayChecks
{
    public static void RunRevision81SharedOpenLn()
    {
        int checks = 0;
        void check(bool value, string message)
        {
            if (!value) throw new Exception("Shared Open LN: " + message);
            checks++;
        }
        void sustainFrame(TestSession game)
            => typeof(ShredPlayfield).GetMethod("checkHeldSustains", hidden)!.Invoke(game.Field, null);
        HitResult headResult(TestNote note)
            => ((DrawableShredHoldHead)typeof(DrawableShredHitObject).GetField("head", hidden)!.GetValue(note)!).Result.Type;
        void setRate(IEnumerable<TestNote> notes, double rate)
        {
            foreach (var note in notes)
            {
                note.HitObject.TimingWindows.SpeedMultiplier = rate;
                foreach (var head in note.HitObject.NestedHitObjects)
                    if (head.HitWindows is ShredHitWindows windows) windows.SpeedMultiplier = rate;
            }
        }
        TestNote[] startShared(TestSession game, int anchorRow, double rate)
        {
            var seed = new[] { game.Add(1000, 0, 0), game.Add(1000, 1, 0) };
            var held = new[] { game.Add(1400, 0, 0, duration: 1000 * rate), game.Add(1400, 1, 0, duration: 1600 * rate) };
            setRate(seed.Concat(held), rate);
            int anchor = 105 + anchorRow * 9;
            int mobile = 105 + (1 - anchorRow) * 9;
            game.Seek(1000); game.Press(anchor); game.Press(mobile);
            check(seed.All(n => n.HeadHit), "both rows are paid by the initial Open attack");
            game.Seek(1400); game.Release(mobile);
            check(held.All(n => !n.HeadJudged), "the shared return retains its cancellation buffer");
            game.FlushPicks(); sustainFrame(game);
            check(held.All(n => n.HeadHit && n.IsHolding && headResult(n) == HitResult.Great),
                $"one retained pick starts and carries both Open LN heads: row={anchorRow}, rate={rate}");
            return held;
        }

        foreach (int anchorRow in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (bool stopEarly in new[] { false, true })
        {
            using var game = new TestSession(rate: rate);
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            var held = startShared(game, anchorRow, rate);
            int anchor = 105 + anchorRow * 9;
            int replacement = 106 + (1 - anchorRow) * 9;
            game.Seek(1400 + 300 * rate); game.Press(replacement); game.Release(anchor); sustainFrame(game);
            check(held.All(n => n.IsHolding), "an overlapping replacement in the opposite row carries both shared LNs");
            game.Seek(1400 + 500 * rate); game.Press(107); game.Release(replacement); sustainFrame(game);
            check(held.All(n => n.IsHolding) && breaks == 0, "another new pick can take over without overstrum or a holding gap");
            game.Seek(1400 + 1000 * rate); foreach (var note in held) note.CheckExpiry(); sustainFrame(game);
            check(held[0].Judged && held[0].Result.Type == HitResult.Great && held[1].IsHolding,
                "unequal tails finish independently while the remaining row-1 LN is carried from row 0");
            game.Seek(1400 + 1050 * rate); game.Press(108); game.Release(107); sustainFrame(game);
            check(held[1].IsHolding && breaks == 0,
                "after the first tail ends, an opposite-row handoff still carries the surviving LN without overstrum");
            if (stopEarly)
            {
                game.Release(108); sustainFrame(game);
                check(held[0].Result.Type == HitResult.Great && held[1].Judged && held[1].Result.Type == HitResult.Miss,
                    "releasing the last pick misses the unfinished shared tail without changing the completed tail");
                game.Press(114); sustainFrame(game);
                check(held[1].Result.Type == HitResult.Miss, "a broken shared hold cannot be rescued by a later pick");
            }
            else
            {
                game.Seek(1400 + 1600 * rate); held[1].CheckExpiry();
                check(held.All(n => n.Judged && n.Result.Type == HitResult.Great),
                    "both unequal shared tails complete for Great while only a row-0 pick remains held");
                game.Release(108);
            }
        }

        foreach (int anchorRow in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        {
            using var game = new TestSession(rate: rate);
            var seed = new[] { game.Add(1000, 0, 0), game.Add(1000, 1, 0) };
            var held = new[] { game.Add(1400, 0, 0, duration: 2000 * rate), game.Add(1400, 1, 0, duration: 2000 * rate) };
            setRate(seed.Concat(held), rate);
            int anchor = 105 + anchorRow * 9;
            int mobile = 105 + (1 - anchorRow) * 9;
            game.Seek(1000); game.Press(anchor); game.Press(mobile);
            game.Seek(1400); game.Release(mobile);
            game.Seek(1400 + 5 * rate); game.Release(anchor); game.FlushPicks(); sustainFrame(game);
            check(held.All(n => !n.HeadJudged), "releasing every pick inside the buffer cancels both shared heads");
            game.Press(anchor); game.Press(mobile); sustainFrame(game);
            check(held.All(n => n.HeadHit && n.IsHolding), "ordinary picks can recover a cancelled shared return");
            game.Seek(1400 + 500 * rate); game.Release(mobile); sustainFrame(game);
            check(held[1 - anchorRow].Judged && held[1 - anchorRow].Result.Type == HitResult.Miss && held[anchorRow].IsHolding,
                "a cancelled return leaves no shared permission on the independently picked replacement heads");
        }

        foreach (int anchorRow in new[] { 0, 1 })
        foreach (bool releaseWhilePaused in new[] { false, true })
        {
            using var game = new TestSession();
            var held = startShared(game, anchorRow, 1);
            game.Seek(1600); game.Ruleset.IsPaused.Value = true; game.Field.ProcessPendingPicks();
            if (releaseWhilePaused) game.Release(105 + anchorRow * 9);
            sustainFrame(game);
            check(held.All(n => n.IsHolding), "pausing does not judge or discard active shared holds");
            game.Ruleset.IsPaused.Value = false; game.Field.ProcessPendingPicks(); sustainFrame(game);
            if (releaseWhilePaused)
                check(held.All(n => n.Judged && n.Result.Type == HitResult.Miss), "resuming with no contact releases both shared tails");
            else
                check(held.All(n => n.IsHolding), "shared row coverage survives pause and input-state reset with its pick still held");
        }

        foreach (int row in new[] { 0, 1 })
        {
            using (var game = new TestSession())
            {
                var seed = game.Add(1000, row, 0);
                var held = new[] { game.Add(1400, 0, 0, duration: 2000), game.Add(1400, 1, 0, duration: 2000) };
                int key = 105 + row * 9;
                game.Seek(1000); game.Press(key); game.Press(key + 1);
                check(seed.HeadHit, "single-row control plays its own Open");
                game.Seek(1400); game.Release(key + 1); game.FlushPicks(); sustainFrame(game);
                check(held.All(n => !n.HeadJudged), "a single-row Open gesture cannot grant shared two-row LN coverage");
            }
            using (var game = new TestSession())
            {
                var held = new[] { game.Add(1000, 0, 0, duration: 2000), game.Add(1000, 1, 0, duration: 2000) };
                game.Seek(1000); game.Press(105); game.Press(114); sustainFrame(game);
                check(held.All(n => n.IsHolding), "ordinary paired Open LNs start with their own row picks");
                game.Seek(1400); game.Release(105 + row * 9); sustainFrame(game);
                check(held[row].Judged && held[row].Result.Type == HitResult.Miss && held[1 - row].IsHolding,
                    "ordinary paired LN holding remains row-specific without a successful shred return");
            }
            using (var game = new TestSession())
            {
                var held = startShared(game, row, 1);
                game.Seek(1600); game.Release(105 + row * 9); sustainFrame(game);
                check(held.All(n => n.Judged && n.Result.Type == HitResult.Miss),
                    "releasing the last global pick ends both active shared LNs immediately");
            }
        }

        // A buffered return may wait for independent HP gestures. If its
        // anchor disappears before atomic completion, it must not leave a
        // dormant shared-hold permission for a later unrelated single pick.
        foreach (int anchorRow in new[] { 0, 1 })
        {
            using var game = new TestSession();
            var seed = new[] { game.Add(1000, 0, 0), game.Add(1000, 1, 0) };
            var open = new[] { game.Add(1400, 0, 0, duration: 2000), game.Add(1400, 1, 0, duration: 2000) };
            var hp = new[] { game.Add(1400, 0, 1, ShredPracticeArticulation.HammerPull), game.Add(1400, 1, 1, ShredPracticeArticulation.HammerPull) };
            int anchor = 105 + anchorRow * 9;
            int mobile = 105 + (1 - anchorRow) * 9;
            game.Seek(1000); game.Press(anchor); game.Press(mobile);
            check(seed.All(n => n.HeadHit), "pending-HP fixture starts a legitimate paired Open strum");
            game.Seek(1400); game.Release(mobile); game.FlushPicks();
            check(open.Concat(hp).All(n => !n.HeadJudged), "shared Open heads wait for the overlaid HP gestures");
            game.Seek(1440); game.Release(anchor);
            game.Seek(1450); game.Press(106 + anchorRow * 9);
            game.Seek(1460); game.Press(100); game.Press(109); sustainFrame(game);
            check(open.Concat(hp).All(n => !n.HeadJudged), "losing the pending anchor revokes shared permission before a later single pick and HP gestures");
            game.Seek(1470); game.Press(106 + (1 - anchorRow) * 9); sustainFrame(game);
            check(open.All(n => n.HeadHit && n.IsHolding) && hp.All(n => n.HeadHit && n.Result.Type == HitResult.Great),
                "restoring real contact in both rows completes the waiting mixed chord normally");
        }

        foreach (int anchorRow in new[] { 0, 1 })
        foreach (bool explicitSeek in new[] { false, true })
        {
            using var game = new TestSession();
            var held = startShared(game, anchorRow, 1);
            game.Seek(1600); game.Field.ProcessPendingPicks(); sustainFrame(game);
            check(held.All(n => n.IsHolding), "seek fixture first confirms both shared holds remain active");
            if (explicitSeek)
            {
                game.Seek(1650);
                typeof(ShredPlayfield).GetMethod("onSeek", hidden)!.Invoke(game.Field, null);
            }
            else game.Seek(1550);
            game.Field.ProcessPendingPicks(); sustainFrame(game);
            check(held.All(n => n.IsHolding),
                "timeline input reset preserves shared coverage belonging to heads that remain hit: explicit=" + explicitSeek);
        }

        // Successful counterpart to the cancelled HP case: the free fret
        // gesture may precede the release or arrive after its buffer, while
        // the original anchor remains continuously held.
        foreach (int anchorRow in new[] { 0, 1 })
        foreach (bool hpAfterBuffer in new[] { false, true })
        {
            using var game = new TestSession();
            var seed = new[] { game.Add(1000, 0, 0), game.Add(1000, 1, 0) };
            var open = new[] { game.Add(1400, 0, 0, duration: 1600), game.Add(1400, 1, 0, duration: 1600) };
            var hp = new[] { game.Add(1400, 0, 1, ShredPracticeArticulation.HammerPull), game.Add(1400, 1, 1, ShredPracticeArticulation.HammerPull) };
            int anchor = 105 + anchorRow * 9;
            int mobile = 105 + (1 - anchorRow) * 9;
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            game.Seek(1000); game.Press(anchor); game.Press(mobile);
            check(seed.All(n => n.HeadHit), "successful HP fixture begins with an actual paired Open attack");
            game.Seek(1400);
            if (!hpAfterBuffer) { game.Press(100); game.Press(109); }
            game.Release(mobile); game.FlushPicks(); sustainFrame(game);
            if (hpAfterBuffer)
            {
                check(open.Concat(hp).All(n => !n.HeadJudged), "pending shared heads still require the independent HP gestures");
                game.Press(100); game.Press(109); sustainFrame(game);
            }
            check(open.All(n => n.HeadHit && n.IsHolding && headResult(n) == HitResult.Great)
                && hp.All(n => n.HeadHit && n.Result.Type == HitResult.Great),
                "valid free HP gestures complete both shared Open LN heads without picked-HP penalties");
            game.Seek(1800); game.Press(107); game.Release(anchor); sustainFrame(game);
            check(open.All(n => n.IsHolding) && breaks == 0, "mixed HP completion promotes normal shared pick handoffs");
            game.Seek(3000); foreach (var note in open) note.CheckExpiry();
            check(open.All(n => n.Judged && n.Result.Type == HitResult.Great), "both mixed Open + HP tails finish successfully with one pick");
        }

        Console.WriteLine($"PASS v0.3.0 shared Open LN: {checks} return, hold, handoff and lifecycle checks");
    }
}
