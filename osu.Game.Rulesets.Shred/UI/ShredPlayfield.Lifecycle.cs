using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Rulesets.Shred.Objects.Drawables;
using osu.Game.Rulesets.Shred.Scoring;
using osu.Game.Screens.Play;

namespace osu.Game.Rulesets.Shred.UI
{
	public partial class ShredPlayfield
	{
		[Resolved(canBeNull: true)] private GameplayClockContainer gameplayClock { get; set; }
		private bool timelineResetPending;
		private bool restoreReplayStrumPending;
		private bool syncReceptors;
		private bool IsRewinding => (Clock as IGameplayClock)?.IsRewinding == true;

		// Paused replay seeks must reconstruct scores; paused live input must not.
		private bool CanJudgeInput => !IsRewinding && (!drawableRuleset.IsPaused.Value || drawableRuleset.HasReplayLoaded.Value);

		private void onSeek() => timelineResetPending = true;

		private void resetTimelineState()
		{
			resetChordInput();
			restoreReplayStrumPending = drawableRuleset.HasReplayLoaded.Value;
			sequence.Reset();
			pickSequence.Reset();
			pickBuffer.Reset();
			strumHistory.Reset();
			Array.Clear(armed);
			Array.Clear(armedPickCount);
			Array.Clear(armedGesture);
			Array.Clear(armedPartner);
			Array.Clear(armedReturn);
			Array.Clear(armedPickTime);
			Array.Clear(shaking);
			scrollDirection = 0;
			feedback.Text = string.Empty;
			// Transient hit/miss effects belong to the playback pass that created
			// them. Keep the persistent wham contact renderer, not its old sparks.
			effects.RemoveAll(d => d != whamGrind, true);
			whamGrind.Animate(Time.Current, false, false, false);
			syncReceptors = true;
		}

		private bool setHeldAction(ShredAction input, bool pressed)
		{
			if (input == ShredAction.Wham)
			{
				whamHeld = pressed;
				return true;
			}
			if (!ShredBindingProfile.TryDecode(input, out int row, out int action)) return false;
			if (action < 5)
			{
				if (!GuitarHero || row == 1) strings[row].SetFret(action, pressed);
			}
			else strings[row].SetPick(action - 5, pressed);
			return true;
		}

		private void onNewResult(DrawableHitObject drawable, JudgementResult result)
		{
			ShredHitObject note = (drawable as DrawableShredHitObject)?.HitObject
				?? (drawable as DrawableShredHoldHead)?.HitObject.Parent;
			if (note == null || IsRewinding) return;
			double offset = (result as ShredJudgementResult)?.PickOffset ?? result.TimeOffset;
			feedback.Text = $"{result.Type} / {offset:+0;-0;0} ms";
			// State transforms may be rebuilt at load, on skin changes and on
			// rewinds. Only a new judgement represents an actual hit to animate.
			if (!result.IsHit) return;
			if (note.IsWham) ShowWhamSuccess();
			else ShowSuccess(note, completion: drawable is not DrawableShredHoldHead);
		}

		private void addEffect(Drawable effect)
		{
			// A new drawable otherwise exists back to -infinity and becomes a
			// fully visible, future-dated flash when the gameplay clock rewinds.
			effect.LifetimeStart = Time.Current;
			effects.Add(effect);
		}
	}
}
