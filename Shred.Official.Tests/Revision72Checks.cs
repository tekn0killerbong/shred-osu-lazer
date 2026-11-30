using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Shred;
using osu.Game.Rulesets.Shred.Edit;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Rulesets.Shred.Scoring;

internal static class Revision72Checks
{
    public static void Run()
    {
        int checks = 0;
        void check(bool condition, string label)
        {
            if (!condition) throw new Exception("v72: " + label);
            checks++;
        }
        check(ShredHealthDisplay.Format(5).ToString() == "GREAT : +1\nMISS : −3\nTotal : 100", "HP tooltip includes total gauge capacity");
        bool close(double a, double b) => Math.Abs(a - b) < 0.000001;
        foreach (double od in new[] { 0d, 2.5, 5, 7.5, 10 })
        {
            var windows = new ShredHitWindows(); windows.SetDifficulty(od);
            check(windows.WindowFor(HitResult.Great) == 100 && windows.WindowFor(HitResult.Miss) == 165, "fixed windows " + od);
            check(windows.ResultFor(-100) == HitResult.Great && windows.ResultFor(100) == HitResult.Great, "Great bounds");
            check(windows.ResultFor(-100.01) == HitResult.Miss && windows.ResultFor(100.01) == HitResult.Miss, "outer miss bands");
            check(windows.ResultFor(-165.01) == HitResult.None, "far input ignored by note judgement");
        }
        foreach (double rate in new[] { .5, 1, 2 })
        {
            var windows = new ShredHitWindows { SpeedMultiplier = rate };
            check(!global::osu.Game.Rulesets.Shred.Objects.Drawables.ShredInputJudgement.IsExpired(windows, 100 * rate), "late Great boundary is inclusive");
            check(global::osu.Game.Rulesets.Shred.Objects.Drawables.ShredInputJudgement.IsExpired(windows, 100.01 * rate), "expiry immediately beyond late Great");
            check(global::osu.Game.Rulesets.Shred.Objects.Drawables.ShredInputJudgement.IsWrongPickInWindow(windows, -165 * rate), "early Miss boundary included");
            check(!global::osu.Game.Rulesets.Shred.Objects.Drawables.ShredInputJudgement.IsWrongPickInWindow(windows, -165.01 * rate), "input before early Miss ignored");
            check(!global::osu.Game.Rulesets.Shred.Objects.Drawables.ShredInputJudgement.IsWrongPickInWindow(windows, 100.01 * rate), "expired note not a late input target");
        }
        foreach (int count in new[] { 0, 1, 8, 9, 10, 19, 20, 29, 30, 31, 100, 10000 })
        {
            var map = new Beatmap<ShredHitObject>();
            for (int i = 0; i < count; i++)
            {
                var n = new ShredHitObject { StartTime = i * 500, Fret = 1 };
                n.ApplyDefaults(map.ControlPointInfo, map.Difficulty); map.HitObjects.Add(n);
            }
            using var score = new ShredScoreProcessor(new ShredRuleset()); score.ApplyBeatmap(map);
            check(score.MaximumCombo == count, "native max combo " + count);
            check(score.MaximumTotalScore == (count == 0 ? 0 : 1000000), "perfect maximum, including short maps " + count);
            for (int i = 0; i < count; i++) score.ApplyResult(new JudgementResult(map.HitObjects[i], map.HitObjects[i].Judgement) { Type = HitResult.Great });
            check(score.TotalScore.Value == (count == 0 ? 0 : 1000000), "perfect play score " + count);
        }
        var fixture = new Beatmap<ShredHitObject>();
        for (int i = 0; i < 40; i++)
        {
            var n = new ShredHitObject { StartTime = i * 500, Fret = 1 };
            n.ApplyDefaults(fixture.ControlPointInfo, fixture.Difficulty); fixture.HitObjects.Add(n);
        }
        using (var score = new ShredScoreProcessor(new ShredRuleset()))
        {
            score.ApplyBeatmap(fixture);
            double points = 0;
            var events = new List<JudgementResult>();
            for (int i = 0; i < 31; i++)
            {
                var result = new JudgementResult(fixture.HitObjects[i], fixture.HitObjects[i].Judgement) { Type = HitResult.Ok };
                events.Add(result); score.ApplyResult(result); points += ShredScoreProcessor.Multiplier(i + 1) * 0.5;
                check(score.TotalScore.Value == (long)Math.Round(points / ShredScoreProcessor.MaximumPoints(40) * 1000000), "picked HP half-points in every tier " + i);
            }
            var extra = ShredOverstrum.At(15200); score.ApplyOverstrum(extra);
            check(score.Combo.Value == 0 && score.JudgedHits == 31, "overstrum resets combo without consuming map object");
            var info = new osu.Game.Scoring.ScoreInfo(); score.PopulateScore(info);
            check(info.Statistics.GetValueOrDefault(HitResult.Miss) == 0, "overstrum excluded from misses");
            check(info.Statistics.GetValueOrDefault(HitResult.Ok) == 31 && info.Statistics.GetValueOrDefault(HitResult.Good) == 0,
                "saved score records picked HPs as OK, not Good");
            check(score.GetBaseScoreForResult(HitResult.Ok) * 2 == score.GetBaseScoreForResult(HitResult.Great), "OK accuracy valuation is half Great");
            check(new ShredRuleset().GetValidHitResults().SequenceEqual(new[] { HitResult.Great, HitResult.Ok, HitResult.Miss }),
                "HUD and results expose Great, OK and Miss");
            var after = new JudgementResult(fixture.HitObjects[31], fixture.HitObjects[31].Judgement) { Type = HitResult.Great };
            score.ApplyResult(after); points++;
            check(score.Combo.Value == 1 && score.TotalScore.Value == (long)Math.Round(points / ShredScoreProcessor.MaximumPoints(40) * 1000000), "multiplier restarts after overstrum");
            score.RevertOverstrum(extra); score.RevertResult(after);
            check(score.Combo.Value == 31 && score.JudgedHits == 31, "rewinding across mixed ordinary/extra results");
            for (int i = events.Count - 1; i >= 0; i--) score.RevertResult(events[i]);
            check(score.Combo.Value == 0 && score.TotalScore.Value == 0 && score.JudgedHits == 0, "full score rewind");
        }
        double[] expectedGains = { 2, 1.5, 1, 1, 1, 1, 1, 1, 1, .75, .5 };
        double[] expectedLosses = { 1, 1, 1, 2, 2.5, 3, 3.5, 4, 5, 7.5, 10 };
        for (int hp = 0; hp <= 10; hp++)
            check(ShredHealthProcessor.StepsAt(hp) == (expectedGains[hp], expectedLosses[hp]), "approved HP table " + hp);
        check(ShredHealthProcessor.StepsAt(4.5) == (1, 2.75), "fractional HP interpolation");
        fixture.Difficulty.DrainRate = 10;
        using (var health = new ShredHealthProcessor())
        {
            health.ApplyBeatmap(fixture);
            var extras = Enumerable.Range(0, 6).Select(i => ShredOverstrum.At(i)).ToArray();
            foreach (var extra in extras) health.ApplyOverstrum(extra);
            check(health.HasFailed && close(health.Health.Value, 0), "overstrums can fail at zero HP");
            health.RevertOverstrum(extras[^1]);
            health.RevertOverstrum(extras[^2]);
            check(!health.HasFailed && close(health.Health.Value, .1), "rewind restores HP and clears failure");
        }
        using (var score = new ShredScoreProcessor(new ShredRuleset()))
        using (var resumed = new ShredScoreProcessor(new ShredRuleset()))
        {
            score.ApplyBeatmap(fixture); resumed.ApplyBeatmap(fixture);
            for (int i = 0; i < 20; i++) score.ApplyResult(new JudgementResult(fixture.HitObjects[i], fixture.HitObjects[i].Judgement) { Type = HitResult.Great });
            score.ApplyOverstrum(ShredOverstrum.At(9700));
            var info = new osu.Game.Scoring.ScoreInfo(); score.PopulateScore(info);
            var frame = new osu.Game.Rulesets.Replays.ReplayFrame(9800)
            { Header = new osu.Game.Online.Spectator.FrameHeader(info, score.GetScoreProcessorStatistics()) };
            resumed.ResetFromReplayFrame(frame);
            check(resumed.TotalScore.Value == score.TotalScore.Value && resumed.JudgedHits == 20 && resumed.Combo.Value == 0, "spectator snapshot preserves weighted points and excludes overstrums from object count");
            for (int i = 20; i < 40; i++)
            {
                score.ApplyResult(new JudgementResult(fixture.HitObjects[i], fixture.HitObjects[i].Judgement) { Type = HitResult.Great });
                resumed.ApplyResult(new JudgementResult(fixture.HitObjects[i], fixture.HitObjects[i].Judgement) { Type = HitResult.Great });
            }
            check(resumed.TotalScore.Value == score.TotalScore.Value && resumed.JudgedHits == 40, "continued score after snapshot");
        }
        foreach (float drain in new[] { 0f, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 4.5f })
        {
            fixture.Difficulty.DrainRate = drain;
            var steps = ShredHealthProcessor.StepsAt(drain);
            double gain = steps.gain / 100, loss = steps.loss / 100;
            using var health = new ShredHealthProcessor(); health.ApplyBeatmap(fixture);
            check(close(health.Health.Value, .5), "starts centred " + drain);
            var good = new JudgementResult(fixture.HitObjects[0], fixture.HitObjects[0].Judgement) { Type = HitResult.Great };
            health.ApplyResult(good); check(close(health.Health.Value, .5 + gain), "one HP per successful judgement");
            var extra = ShredOverstrum.At(200); health.ApplyOverstrum(extra);
            check(close(health.Health.Value, .5 + gain - loss) && health.JudgedHits == 1, "overstrum HP cost " + drain);
            var miss = new JudgementResult(fixture.HitObjects[1], fixture.HitObjects[1].Judgement) { Type = HitResult.Miss };
            health.ApplyResult(miss);
            check(close(health.Health.Value, .5 + gain - 2 * loss), "same cost for miss " + drain);
            health.RevertOverstrum(extra); health.RevertResult(miss);
            check(close(health.Health.Value, .5 + gain), "HP rewind across overstrum");
            health.RevertResult(good); check(close(health.Health.Value, .5), "HP full rewind");
        }
        double now = 0; double step = 125;
        var notes = new List<ShredStepRecorderState.Note>();
        var recorder = new ShredStepRecorderState(0, t => t + step, notes.Add, _ => { }, _ => { }, () => now);
        recorder.Press(1); recorder.Press(8);
        now = 300; recorder.Release(8);
        now = 665; recorder.UpdateAutomaticSteps(); check(recorder.Position == 0 && !notes[0].Sustain, "no auto step before 666ms");
        now = 666; recorder.UpdateAutomaticSteps(); check(recorder.Position == 125 && notes[0].End == 125 && !notes[1].Sustain, "extend held frets only");
        now = 1332; recorder.UpdateAutomaticSteps(); check(notes[0].End == 250, "repeat after 666ms");
        now = 1500; recorder.Press(2); now = 1600; recorder.Release(2);
        now = 1998; recorder.UpdateAutomaticSteps(); check(recorder.Position == 250, "new press resets timer");
        now = 2166; recorder.UpdateAutomaticSteps(); check(recorder.Position == 375 && !notes[2].Sustain, "release does not restart timer");
        recorder.ForwardStep(); check(recorder.Position == 500, "manual forward step retains LN");
        now = 3000; recorder.UpdateAutomaticSteps(); check(recorder.Position == 500, "manual disables automatic extension");
        recorder.Press(3); now = 5000; recorder.UpdateAutomaticSteps(); check(recorder.Position == 500, "new key cannot re-enable timer inside manual gesture");
        recorder.ForwardStep(); check(notes[0].End == 625 && notes[3].End == 625, "manual extends new and existing notes");
        recorder.Release(1); recorder.Release(3); check(recorder.Position == 625, "LN final release stays at tail");
        recorder.Press(4); now = 5666; recorder.UpdateAutomaticSteps(); check(recorder.Position == 750, "next gesture restores timer");
        recorder.Navigate(625); now = 7000; recorder.UpdateAutomaticSteps(); check(recorder.Position == 625 && notes[^1].End == 625, "backwards manual navigation shortens and disables timer");
        recorder.Finish(); recorder.Press(5); recorder.Release(5); check(recorder.Position == 750, "short gesture still advances on last release");
        recorder.Press(1); now = 20000; recorder.UpdateAutomaticSteps(); check(recorder.Position == 875, "stalled frame advances once");
        recorder.UpdateAutomaticSteps(); check(recorder.Position == 875, "no automatic burst on same timestamp");
        Console.WriteLine($"PASS v72: {checks} score, health, judgement and automatic recorder checks");
    }
}
