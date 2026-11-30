using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Shred.Replays;

namespace osu.Game.Rulesets.Shred.Scoring
{
	public class ShredJudgementResult : JudgementResult
	{
		// Lazer reserves TimeOffset's setter for the engine. Keep the original
		// pick independently: result application can occur after fret correction.
		public double? PickOffset { get; set; }
		// This belongs to the successful head judgement, so seeking inside a
		// sustain restores its hold rule along with the original hit result.
		public bool SharedOpenSustain { get; set; }
		internal int FullStrumMembers { get; set; }
		internal int FullStrumAnchor { get; set; }
		internal bool FullStrumReturning { get; set; }
		internal double FullStrumStateTime { get; set; }
		internal ShredReplayFrame FullStrumFrame { get; set; }
		public ShredJudgementResult(HitObject hitObject, Judgement judgement) : base(hitObject, judgement) { }
	}
}
