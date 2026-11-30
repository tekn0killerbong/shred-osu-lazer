using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Shred.Scoring
{
    public sealed class ShredOverstrum : HitObject
    {
        private sealed class OverstrumJudgement : Judgement
        {
            public override HitResult MaxResult => HitResult.IgnoreHit;
            public override HitResult MinResult => HitResult.ComboBreak;
        }

        public override Judgement CreateJudgement() => new OverstrumJudgement();
        public static JudgementResult At(double time)
        {
            var input = new ShredOverstrum { StartTime = time };
            return new JudgementResult(input, input.CreateJudgement()) { Type = HitResult.ComboBreak };
        }
    }
}
