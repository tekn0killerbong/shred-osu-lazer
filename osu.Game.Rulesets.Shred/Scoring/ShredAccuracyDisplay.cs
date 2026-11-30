using System.Collections.Generic;
using System.Linq;
using osu.Game.Graphics;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Shred.Scoring
{
    public static class ShredAccuracyDisplay
    {
        public static IEnumerable<(string Text, HitResult? Result)> EditorParts
        {
            get
            {
                yield return ("Accuracy   ", null);
                yield return ("GREAT", HitResult.Great);
                yield return ($" : ±{ShredHitWindows.GreatWindow:0}ms   ", null);
                yield return ("OK", HitResult.Ok);
                yield return (" : picked hammer-pulls   ", null);
                yield return ("MISS", HitResult.Miss);
                yield return ($" : −{ShredHitWindows.MissWindow:0}ms/+{ShredHitWindows.GreatWindow:0}ms", null);
            }
        }
        public static string EditorSummary => string.Concat(EditorParts.Select(part => part.Text));
        public const string Description = "Fixed timing requirements for Shred notes.";
        public static RulesetBeatmapAttribute Create(double original, double adjusted, double rate = 1)
        {
            var windows = new ShredHitWindows();
            windows.SetDifficulty(adjusted);
            var colours = new OsuColour();
            return new RulesetBeatmapAttribute(osu.Game.Localisation.SongSelectStrings.Accuracy, "OD", (float)original, (float)adjusted, 10)
            {
                Description = Description,
                AdditionalMetrics = new[]
                {
                    new RulesetBeatmapAttribute.AdditionalMetric("GREAT hit window", $"±{windows.WindowFor(HitResult.Great) / rate:0.##} ms", colours.ForHitResult(HitResult.Great)),
                    new RulesetBeatmapAttribute.AdditionalMetric("MISS hit window", $"−{windows.WindowFor(HitResult.Miss) / rate:0.##}ms/+{windows.WindowFor(HitResult.Great) / rate:0.##}ms", colours.ForHitResult(HitResult.Miss))
                }
            };
        }
    }
}
