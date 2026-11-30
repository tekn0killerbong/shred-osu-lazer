using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Shred.Objects.Drawables;
using osu.Game.Rulesets.Shred.Scoring;

namespace osu.Game.Rulesets.Shred.UI
{
    public partial class ShredPlayfield
    {
        [Resolved(canBeNull: true)] private ScoreProcessor scoreProcessor { get; set; }
        [Resolved(canBeNull: true)] private HealthProcessor healthProcessor { get; set; }
        private readonly List<JudgementResult> overstrums = new();
        public event Action<JudgementResult> Overstrum;

        private void overstrum(int row)
        {
            if (!CanJudgeInput || hasOpenSustain(row)) return;
            var notes = AllHitObjects.OfType<DrawableShredHitObject>().ToArray();
            if (notes.Length == 0 || Time.Current < notes.Min(n => n.HitObject.StartTime) - ShredHitWindows.MissWindow
                || Time.Current > notes.Max(n => n.HitObject.EndTime) + ShredHitWindows.MissWindow) return;
            var result = ShredOverstrum.At(Time.Current);
            (healthProcessor as ShredHealthProcessor)?.ApplyOverstrum(result);
            (scoreProcessor as ShredScoreProcessor)?.ApplyOverstrum(result);
            overstrums.Add(result);
            feedback.Text = "Overstrum";
            ShowWrongFret(row, 0);
            Overstrum?.Invoke(result);
        }

        private void rewindOverstrums()
        {
            for (int i = overstrums.Count - 1; i >= 0; i--)
            {
                var result = overstrums[i];
                if (result.TimeAbsolute <= Time.Current) continue;
                (healthProcessor as ShredHealthProcessor)?.RevertOverstrum(result);
                (scoreProcessor as ShredScoreProcessor)?.RevertOverstrum(result);
                overstrums.RemoveAt(i);
            }
        }
    }
}
