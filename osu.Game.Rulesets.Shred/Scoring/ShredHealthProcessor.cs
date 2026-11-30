using System;
using System.Collections.Generic;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Shred.Scoring
{
    public partial class ShredHealthProcessor : HealthProcessor
    {
        private readonly List<(JudgementResult result, double delta)> results = new();
        private double hitGain = 0.01;
        private double missLoss = 0.03;
        private static readonly double[] gains = { 2, 1.5, 1, 1, 1, 1, 1, 1, 1, .75, .5 };
        private static readonly double[] losses = { 1, 1, 1, 2, 2.5, 3, 3.5, 4, 5, 7.5, 10 };

        public static (double gain, double loss) StepsAt(double drain)
        {
            double value = Math.Clamp(drain, 0, 10);
            int lower = (int)Math.Floor(value), upper = Math.Min(10, lower + 1);
            double fraction = value - lower;
            return (gains[lower] + (gains[upper] - gains[lower]) * fraction,
                losses[lower] + (losses[upper] - losses[lower]) * fraction);
        }

        public override void ApplyBeatmap(IBeatmap beatmap)
        {
            var steps = StepsAt(beatmap.Difficulty.DrainRate);
            hitGain = steps.gain / 100;
            missLoss = steps.loss / 100;
            base.ApplyBeatmap(beatmap);
        }

        public void ApplyOverstrum(JudgementResult result) => ApplyResultInternal(result);
        public void RevertOverstrum(JudgementResult result) => RevertResultInternal(result);

        protected override double GetHealthIncreaseFor(JudgementResult result)
        {
            if (result.Type.BreaksCombo()) return -missLoss;
            if (result.Type.IncreasesCombo()) return hitGain;
            return 0;
        }

        protected override void ApplyResultInternal(JudgementResult result)
        {
            results.Add((result, HasFailed ? 0 : GetHealthIncreaseFor(result)));
            base.ApplyResultInternal(result);
        }

        protected override void RevertResultInternal(JudgementResult result)
        {
            base.RevertResultInternal(result);
            results.RemoveAll(r => ReferenceEquals(r.result, result));
            double value = 0.5;
            foreach (var entry in results) value = Math.Clamp(value + entry.delta, 0, 1);
            Health.Value = value;
        }

        protected override void Reset(bool storeResults)
        {
            base.Reset(storeResults);
            results.Clear();
            Health.Value = 0.5;
        }
    }
}
