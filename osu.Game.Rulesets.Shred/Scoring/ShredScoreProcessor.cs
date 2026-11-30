using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Framework.Allocation;
using osu.Game.Screens.Play;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Replays;
using osu.Game.Online.Spectator;

namespace osu.Game.Rulesets.Shred.Scoring
{
    public partial class ShredScoreProcessor : ScoreProcessor
    {
        [Resolved(canBeNull: true)] private GameplayState gameplayState { get; set; }
        private readonly List<JudgementResult> results = new();
        private double points;
        private double maximumPoints;
        private int streak;
        private int highest;
        private double checkpointPoints;
        private int checkpointStreak;
        private int checkpointHighest;

        public ShredScoreProcessor(Ruleset ruleset) : base(ruleset) { }

        public static int Multiplier(int combo) => Math.Min(4, 1 + Math.Max(0, combo) / 10);

        public static double MaximumPoints(int count)
            => Math.Min(count, 9) + 2 * Math.Clamp(count - 9, 0, 10)
                + 3 * Math.Clamp(count - 19, 0, 10) + 4 * Math.Max(0, count - 29);

        public override void ApplyBeatmap(IBeatmap beatmap)
        {
            maximumPoints = MaximumPoints(EnumerateHitObjects(beatmap).Count(n => n.Judgement.MaxResult.IncreasesCombo()));
            base.ApplyBeatmap(beatmap);
        }

        // Overstrums are input errors, not additional beatmap objects. Bypass
        // JudgementProcessor's object counter so they cannot end a map early
        // or prevent completion. All native combo/statistics processing is kept.
        public void ApplyOverstrum(JudgementResult result)
        {
            ApplyResultInternal(result);
            if (gameplayState != null) PopulateScore(gameplayState.Score.ScoreInfo);
        }
        public void RevertOverstrum(JudgementResult result)
        {
            RevertResultInternal(result);
            if (gameplayState != null) PopulateScore(gameplayState.Score.ScoreInfo);
        }

        protected override double GetComboScoreChange(JudgementResult result) => 0;
        public override int GetBaseScoreForResult(HitResult result)
            => result == HitResult.Ok ? 150 : base.GetBaseScoreForResult(result);

        protected override void ApplyScoreChange(JudgementResult result)
        {
            results.Add(result);
            accumulate(result);
            Combo.Value = streak;
            HighestCombo.Value = highest;
            storePoints();
        }

        protected override void RemoveScoreChange(JudgementResult result)
        {
            results.Remove(result);
            points = checkpointPoints;
            streak = checkpointStreak;
            highest = checkpointHighest;
            // Only rewind needs reconstruction. Normal gameplay remains O(1)
            // per judgement, including long maps and chords.
            foreach (var remaining in results) accumulate(remaining);
            Combo.Value = streak;
            HighestCombo.Value = highest;
            storePoints();
        }

        private void storePoints()
        {
            // Keep the weighted points in lazer's serialised statistics too,
            // so a spectator joining partway through resumes the same score.
            var statistics = GetScoreProcessorStatistics();
            statistics.ComboPortion = points;
            SetScoreProcessorStatistics(statistics);
        }

        public override void ResetFromReplayFrame(ReplayFrame frame)
        {
            if (frame.Header == null) return;
            var header = frame.Header;
            results.Clear();
            points = checkpointPoints = header.ScoreProcessorStatistics.ComboPortion;
            streak = checkpointStreak = header.Combo;
            highest = checkpointHighest = header.MaxCombo;
            var statistics = new Dictionary<HitResult, int>(header.Statistics);
            statistics.Remove(HitResult.ComboBreak);
            // Extra input errors are not beatmap objects in replay snapshots either.
            base.ResetFromReplayFrame(new ReplayFrame(frame.Time)
            {
                Header = new FrameHeader(header.TotalScore, header.Accuracy, header.Combo, header.MaxCombo,
                    statistics, header.ScoreProcessorStatistics, header.ReceivedTime, header.Mods,
                    header.TotalScoreWithoutMods, header.Pauses)
            });
            if (header.Statistics.TryGetValue(HitResult.ComboBreak, out int overstrums))
                ScoreResultCounts[HitResult.ComboBreak] = overstrums;
        }

        private void accumulate(JudgementResult result)
        {
            if (result.Type.BreaksCombo()) streak = 0;
            else if (result.Type.IncreasesCombo())
            {
                streak++;
                double value = Multiplier(streak);
                if (result.Type == HitResult.Ok) value *= 0.5;
                points += value;
                highest = Math.Max(highest, streak);
            }
        }

        protected override double ComputeTotalScore(double comboProgress, double accuracyProgress, double bonusPortion)
            => maximumPoints > 0 ? 1000000 * Math.Clamp(points / maximumPoints, 0, 1) : 0;

        protected override void Reset(bool storeResults)
        {
            base.Reset(storeResults);
            results.Clear();
            points = 0;
            streak = highest = 0;
            checkpointPoints = checkpointStreak = checkpointHighest = 0;
        }
    }
}
