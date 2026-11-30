using System;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Shred.Scoring
{
	public class ShredHitWindows : HitWindows
	{
		public const double GreatWindow = 100;
        public const double MissWindow = 165;
		public double SpeedMultiplier { get; set; } = 1;
		public double DifficultyMultiplier { get; set; } = 1;
		public override void SetDifficulty(double value) { }
		public override bool IsHitResultAllowed(HitResult result)
			=> result == HitResult.Great || result == HitResult.Ok || result == HitResult.Miss;
		public override double WindowFor(HitResult result)
		{
            if (!IsHitResultAllowed(result)) throw new ArgumentOutOfRangeException(nameof(result));
            double window = GreatWindow;
            if (result == HitResult.Miss) window = MissWindow;
            return window * SpeedMultiplier / DifficultyMultiplier;
		}
		public HitResult ResultForEarlyRelease(double offset)
		{
			if (Math.Abs(offset) <= 350 * SpeedMultiplier) return HitResult.Great;
			return HitResult.Miss;
		}
	}
}
