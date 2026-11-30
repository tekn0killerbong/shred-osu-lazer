using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Scoring;
using osu.Game.Rulesets.Shred.UI;

internal static partial class GameplayChecks
{
    public static void RunRevision72()
    {
        int checks = 0;
        void check(bool value, string message) { if (!value) throw new Exception("v72 gameplay: " + message); checks++; }
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (double duration in new[] { 0d, 500 })
        foreach (double offset in new[] { -100d, 100d, 100.01 })
        {
            using var game = new TestSession(rate: rate);
            var top = game.Add(1000, 0, 1, ShredPracticeArticulation.Pick, duration);
            var bottom = game.Add(1000, 1, 1, ShredPracticeArticulation.Pick, duration);
            top.HitObject.TimingWindows.SpeedMultiplier = rate;
            bottom.HitObject.TimingWindows.SpeedMultiplier = rate;
            if (duration > 0)
            {
                ((ShredHitWindows)top.HitObject.NestedHitObjects[0].HitWindows).SpeedMultiplier = rate;
                ((ShredHitWindows)bottom.HitObject.NestedHitObjects[0].HitWindows).SpeedMultiplier = rate;
            }
            game.Seek(1000 + offset * rate);
            game.Press(100); game.Press(109); game.Press(105); game.Press(114);
            check(top.HeadJudged && bottom.HeadJudged, "short/LN chord judged at boundary");
            check(top.HeadHit == (offset <= 100) && bottom.HeadHit == (offset <= 100), "inclusive Great and immediate late expiry on both rows");
        }
        foreach (double duration in new[] { 0d, 500 })
        {
            using var game = new TestSession();
            var note = game.Add(1000, 0, 1, ShredPracticeArticulation.Pick, duration);
            game.Seek(1100); note.CheckExpiry(); check(!note.HeadJudged, "no-input note still hittable at +100");
            game.Seek(1100.01); note.CheckExpiry(); check(note.HeadJudged && !note.HeadHit, "no-input miss immediately past +100");
        }
        foreach (int row in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (double offset in new[] { -165d, -130, -100.01 })
        foreach (bool recover in new[] { false, true })
        {
            using var game = new TestSession(rate: rate);
            int key = 100 + row * 9;
            var first = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull);
            var second = game.Add(1000, row, 3, ShredPracticeArticulation.HammerPull);
            game.Seek(500); game.Press(key); game.Press(key + 1); game.Press(key + 2);
            game.Seek(1000 + offset); game.Release(key);
            check(!first.HeadJudged && !second.HeadJudged, "early pull-off leaves chord recoverable");
            if (recover)
            {
                game.Release(key + 2); game.Seek(1000); game.Press(key + 2);
                check(first.HeadHit && second.HeadHit, "hammer-on recovers after ignored early pull-off");
            }
            else
            {
                game.Seek(1100); first.CheckExpiry();
                check(!first.HeadJudged, "ignored pull-off does not cause premature automatic miss");
                game.Seek(1100.01); first.CheckExpiry();
                check(first.HeadJudged && second.HeadJudged && !first.HeadHit && !second.HeadHit,
                    "unrecovered chord automatically misses at late expiry");
            }
        }
        foreach (int row in new[] { 0, 1 })
        foreach (bool press in new[] { false, true })
        {
            using var game = new TestSession();
            var local = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull);
            var regular = game.Add(1000, 1 - row, 4);
            game.Seek(500); game.Press(103 + (1 - row) * 9);
            if (!press) { game.Press(100 + row * 9); game.Press(101 + row * 9); }
            game.Seek(1000);
            if (press) game.Press(101 + row * 9); else game.Release(100 + row * 9);
            check(!local.HeadJudged && !regular.HeadJudged, "HP never pays regular chord member's pick");
            game.Press(105 + (1 - row) * 9);
            check(local.HeadHit && regular.HeadHit, "mixed chord completes when its regular member is picked");
        }
        foreach (int row in new[] { 0, 1 })
        {
            using var game = new TestSession();
            var local = game.Add(1000, row, 2, ShredPracticeArticulation.HammerPull);
            var other = game.Add(1000, 1 - row, 4, ShredPracticeArticulation.HammerPull);
            game.Seek(500); game.Press(100 + row * 9); game.Press(101 + row * 9);
            game.Press(103 + (1 - row) * 9);
            game.Seek(1000); game.Release(100 + row * 9);
            check(local.HeadHit && other.HeadHit, "one pull-off completes eligible HP members on both rows");
        }
        foreach (int row in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (int count in new[] { 1, 2, 3 })
        foreach (bool fretsFirst in new[] { false, true })
        foreach (bool bothRows in new[] { false, true })
        {
            using var game = new TestSession(rate: rate);
            int key = 100 + row * 9;
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            var chord = Enumerable.Range(1, count).Select(f => game.Add(1000, row, f)).ToList();
            if (bothRows) chord.Add(game.Add(1000, 1 - row, 1));
            var next = game.Add(1100, row, 1);
            game.Seek(1000);
            if (fretsFirst) for (int i = 0; i < count; i++) game.Press(key + i);
            for (int i = 0; i < 4; i++) game.Press(key + 5 + i);
            if (!fretsFirst) for (int i = 0; i < count; i++) game.Press(key + i);
            if (bothRows) { game.Press(100 + (1 - row) * 9); game.Press(105 + (1 - row) * 9); }
            check(chord.All(n => n.HeadHit), "excess picks never invalidate a satisfied chord");
            check(!next.HeadJudged, "excess picks do not consume the next chord");
            check(breaks == 4 - count, "surplus still has separate overpick penalty");
        }
        foreach (int row in new[] { 0, 1 })
        foreach (double duration in new[] { 0d, 500 })
        {
            using var game = new TestSession();
            var chord = Enumerable.Range(1, 2).Select(f => game.Add(1000, row, f, ShredPracticeArticulation.HammerPull, duration)).ToArray();
            game.Seek(1000);
            for (int i = 0; i < 4; i++) game.Press(105 + row * 9 + i);
            game.Press(100 + row * 9); game.Press(101 + row * 9);
            check(chord.All(n => n.HeadHit), "excess picks preserve HP chord and LN attacks too");
            foreach (var note in chord)
            {
                var result = note.Result;
                if (duration > 0)
                    result = ((osu.Game.Rulesets.Shred.Objects.Drawables.DrawableShredHoldHead)
                        typeof(osu.Game.Rulesets.Shred.Objects.Drawables.DrawableShredHitObject).GetField("head", hidden).GetValue(note)).Result;
                check(result.Type == HitResult.Ok, "picked short/LN HP attack uses native OK judgement");
            }
        }
        // A hammer-on may complete an HP chord with members already held on
        // the other row. There must still be a real press on the target chord.
        foreach (int heldRow in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (double duration in new[] { 0d, 500 })
        {
            using var game = new TestSession(rate: rate);
            var held = game.Add(1000, heldRow, 4, ShredPracticeArticulation.HammerPull, duration);
            var first = game.Add(1000, 1 - heldRow, 2, ShredPracticeArticulation.HammerPull, duration);
            var second = game.Add(1000, 1 - heldRow, 3, ShredPracticeArticulation.HammerPull, duration);
            game.Seek(500); game.Press(103 + heldRow * 9);
            game.Seek(1000); game.Press(101 + (1 - heldRow) * 9);
            check(!held.HeadJudged && !first.HeadJudged, "incomplete hammer-on chord waits");
            game.Press(102 + (1 - heldRow) * 9);
            check(held.HeadHit && first.HeadHit && second.HeadHit, "cross-row hammer-on includes already-held chord member");
        }
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (int row in new[] { 0, 1 })
        {
            using var game = new TestSession(rate: rate);
            var first = game.Add(1000, row, 1); var next = game.Add(2000, row, 1);
            int breaks = 0; game.Field.Overstrum += r => { check(r.Type == HitResult.ComboBreak, "dedicated result"); breaks++; };
            int key = 100 + row * 9;
            game.Seek(1000); game.Press(key); game.Press(key + 5);
            check(first.HeadHit && breaks == 0, "normal note does not overstrum");
            game.Press(key + 6); check(breaks == 1 && !next.HeadJudged, "excess pick breaks without consuming future note");
            game.Release(key + 6); game.Release(key + 5); check(breaks == 1, "release is not an overstrum");
            game.Seek(1500); game.Press(key + 5); check(breaks == 2 && !next.HeadJudged, "empty pick in gap");
            game.Release(key + 5);
            game.Seek(2000); game.Press(key + 5); check(next.HeadHit && breaks == 2, "recovery remains normal");
            game.Field.ProcessPendingPicks();
        }
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (int row in new[] { 0, 1 })
        foreach (int count in new[] { 1, 2, 3, 4 })
        {
            using var game = new TestSession(rate: rate);
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            var open = game.Add(1000, row, 0);
            var next = game.Add(1060, row, 1);
            game.Add(2000, row, 0);
            int key = 100 + row * 9;
            for (int i = 0; i < count; i++)
            {
                game.Seek(1000 + i * 2 * rate); game.Press(key + 5 + i);
            }
            check(open.HeadHit && breaks == 0, "OPEN accepts any number of same-row picks");
            check(!next.HeadJudged, "extra OPEN keys cannot consume the close following note");
            for (int i = 0; i < count; i++) game.Release(key + 5 + i);
            game.Seek(1060); game.Press(key); game.Press(key + 5);
            check(next.HeadHit && breaks == 0, "normal pick after OPEN still works");
            game.Release(key + 5); game.Release(key);
            game.Seek(1500); game.Press(key + 5);
            check(breaks == 1, "OPEN exemption does not suppress later empty picks");
        }
        foreach (int row in new[] { 0, 1 })
        foreach (int count in new[] { 2, 3, 4 })
        {
            using var game = new TestSession();
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            var anchor = game.Add(1000, row, 0); var pressedOpen = game.Add(1400, row, 0);
            var releasedOpen = game.Add(1800, row, 0); game.Add(2200, row, 0);
            int key = 105 + row * 9;
            game.Seek(1000); game.Press(key);
            game.Seek(1400);
            for (int i = 1; i < count; i++) game.Press(key + i);
            check(anchor.HeadHit && pressedOpen.HeadHit && breaks == 0, "multi-pick OPEN shred press succeeds");
            game.Seek(1800);
            for (int i = 1; i < count - 1; i++) game.Release(key + i);
            check(!releasedOpen.HeadJudged, "partial OPEN gesture release does not double-hit");
            game.Release(key + count - 1); game.FlushPicks();
            check(releasedOpen.HeadHit && breaks == 0, "final OPEN gesture release restores anchor and hits once");
        }
        foreach (int row in new[] { 0, 1 })
        // Late notes now expire before a physical stroke; only the early
        // Miss band is still an active OPEN input target.
        foreach (double offset in new[] { -120d })
        {
            using var game = new TestSession();
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            var open = game.Add(1000, row, 0); var next = game.Add(2000, row, 0);
            game.Seek(1000 + offset);
            for (int i = 0; i < 4; i++) game.Press(105 + row * 9 + i);
            check(open.HeadJudged && !open.HeadHit && !next.HeadJudged && breaks == 0,
                "mistimed OPEN misses once without extra-pick penalties");
        }
        foreach (int firstRow in new[] { 0, 1 })
        {
            using var game = new TestSession();
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            var top = game.Add(1000, 0, 0); var bottom = game.Add(1000, 1, 0);
            game.Add(2000, 0, 1); game.Seek(1000);
            for (int i = 0; i < 4; i++) game.Press(105 + firstRow * 9 + i);
            check(!top.HeadJudged && !bottom.HeadJudged && breaks == 0, "OPEN extras allowed while other row is pending");
            for (int i = 0; i < 4; i++) game.Press(105 + (1 - firstRow) * 9 + i);
            check(top.HeadHit && bottom.HeadHit && breaks == 0, "both OPEN rows accept four picks each");
        }
        using (var game = new TestSession())
        {
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            var open = game.Add(1000, 0, 0); var regular = game.Add(1000, 1, 1);
            game.Add(2000, 0, 0); game.Seek(1000);
            game.Press(109); game.Press(105); game.Press(114);
            game.Press(106);
            check(open.HeadHit && regular.HeadHit && breaks == 0, "mixed-row chord exempts OPEN row only");
            game.Press(115);
            check(breaks == 1, "fretted row still penalises extra picks beside OPEN row");
        }
        foreach (int count in new[] { 2, 3, 4 })
        {
            using var game = new TestSession(); int breaks = 0; game.Field.Overstrum += _ => breaks++;
            var chord = Enumerable.Range(1, count).Select(f => game.Add(1000, 0, f)).ToArray();
            var returned = Enumerable.Range(1, count).Select(f => game.Add(1400, 0, f)).ToArray();
            game.Seek(1000);
            foreach (int fret in Enumerable.Range(100, count)) game.Press(fret);
            foreach (int pick in Enumerable.Range(105, count)) game.Press(pick);
            check(chord.All(n => n.HeadHit) && breaks == 0, "complete chord no false penalty");
            game.Seek(1400); foreach (int pick in Enumerable.Range(106, count - 1)) game.Release(pick); game.FlushPicks();
            check(returned.All(n => n.HeadHit) && breaks == 0, "full shred return no false penalty");
        }
        using (var game = new TestSession())
        {
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            var hp = game.Add(1000, 0, 1, ShredPracticeArticulation.HammerPull);
            game.Add(2000, 0, 1); game.Seek(1000); game.Press(105); game.Press(100);
            check(hp.HeadHit && hp.Result.Type == HitResult.Ok && breaks == 0, "picked HP has OK result and no overstrum");
        }
        using (var game = new TestSession())
        {
            int breaks = 0; game.Field.Overstrum += _ => breaks++;
            game.Add(1000, 0, 1); game.Add(2000, 0, 1);
            game.Seek(1500); game.Ruleset.IsPaused.Value = true; game.Press(105);
            check(breaks == 0, "paused input never penalised");
        }
        foreach (int row in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (double duration in new[] { 0d, 500 })
        foreach (int mask in Enumerable.Range(1, 31))
        foreach (int changing in Enumerable.Range(0, 5))
        foreach (bool pressFirst in new[] { false, true })
        {
            int bit = 1 << changing;
            int key = 100 + row * 9;
            using var game = new TestSession(rate: rate);
            var chord = Enumerable.Range(0, 5).Where(f => (mask & (1 << f)) != 0)
                .Select(f => game.Add(1000, row, f + 1, ShredPracticeArticulation.HammerPull, duration)).ToArray();
            game.Seek(500);
            if ((mask & bit) == 0)
            {
                if (pressFirst) game.Press(key + changing);
                foreach (int fret in Enumerable.Range(0, 5).Where(f => (mask & (1 << f)) != 0)) game.Press(key + fret);
                if (!pressFirst) game.Press(key + changing);
                game.Seek(1000); game.Release(key + changing);
                check(chord.All(n => n.HeadHit), "pull-off reveals entire retained chord, regardless of released fret's press order");
            }
            else
            {
                foreach (int fret in Enumerable.Range(0, 5).Where(f => (mask & (1 << f)) != 0 && f != changing)) game.Press(key + fret);
                game.Seek(1000); game.Press(key + changing);
                check(chord.All(n => n.HeadHit), "hammer-on completes whole chord with already-held members");
            }
        }
        using (var game = new TestSession())
        using (var score = new ShredScoreProcessor(new osu.Game.Rulesets.Shred.ShredRuleset()))
        using (var health = new ShredHealthProcessor())
        {
            var first = game.Add(1000, 0, 1); var second = game.Add(2000, 0, 1);
            var map = new osu.Game.Beatmaps.Beatmap<osu.Game.Rulesets.Shred.Objects.ShredHitObject>();
            map.HitObjects.Add(first.HitObject); map.HitObjects.Add(second.HitObject);
            map.Difficulty.DrainRate = 5;
            score.Clock = game.Field.Clock; health.Clock = game.Field.Clock;
            score.ApplyBeatmap(map); health.ApplyBeatmap(map);
            typeof(ShredPlayfield).GetProperty("scoreProcessor", hidden)!.SetValue(game.Field, score);
            typeof(ShredPlayfield).GetProperty("healthProcessor", hidden)!.SetValue(game.Field, health);
            game.Field.NewResult += (_, result) => { health.ApplyResult(result); score.ApplyResult(result); };
            game.Seek(1000); game.Press(100); game.Press(105); game.Press(106);
            check(score.Combo.Value == 0 && score.JudgedHits == 1 && Math.Abs(health.Health.Value - .48) < .000001,
                "real gameplay event applies overstrum to both processors");
            game.Release(106); game.Release(105); game.Seek(2000); game.Press(105);
            game.Seek(2100);
            typeof(JudgementProcessor).GetMethod("Update", hidden)!.Invoke(score, null);
            var info = new osu.Game.Scoring.ScoreInfo(); score.PopulateScore(info);
            check(score.HasCompleted.Value && score.JudgedHits == 2 && info.Statistics.GetValueOrDefault(HitResult.Miss) == 0,
                "map completes normally after overstrums without an extra miss");
        }
        Console.WriteLine($"PASS v72: {checks} overstrum and preserved shredding checks");
    }
}
