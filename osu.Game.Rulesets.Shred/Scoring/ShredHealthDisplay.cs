using System;
using osu.Framework.Localisation;

namespace osu.Game.Rulesets.Shred.Scoring
{
    public static class ShredHealthDisplay
    {
        public static LocalisableString Format(double drain)
        {
            var steps = ShredHealthProcessor.StepsAt(drain);
            return FormattableString.Invariant($"GREAT : +{steps.gain:0.###}\nMISS : −{steps.loss:0.###}\nTotal : 100");
        }
    }
}
