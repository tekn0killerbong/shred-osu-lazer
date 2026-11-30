using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Shred.Objects.Drawables;

namespace osu.Game.Rulesets.Shred.UI
{
    public partial class ShredPlayfield
    {
        // Only a completed full-strum return can join the two rows' Open LN
        // holds. Keep uncommitted attacks tied to their original live anchor;
        // successful holds may hand off between any picks without a gap.
        private readonly Dictionary<DrawableShredHitObject, int> pendingSharedOpenSustains = new();

        private void prepareSharedOpenSustains(BufferedRowPick[] gestures)
        {
            if (gestures.Length == 0 || gestures.Any(g => !g.FullStrumReturn)) return;
            int anchor = gestures[0].AnchorMask;
            if ((anchor & heldPickMask) == 0 || gestures.Any(g => g.AnchorMask != anchor)) return;
            var notes = gestures.SelectMany(g => g.Chord)
                .Where(n => n.HitObject.IsOpenLong && !n.HeadJudged).Distinct().ToArray();
            if (!notes.Any(n => n.HitObject.Row == 0) || !notes.Any(n => n.HitObject.Row == 1)) return;
            foreach (var note in notes) pendingSharedOpenSustains[note] = anchor;
        }

        private bool hasOpenSustainContact(DrawableShredHitObject note)
        {
            if (hasSustainPick(note.HitObject.Row)) return true;
            if (note.HasSharedOpenSustain) return heldPickMask != 0;
            return canCommitSharedOpenSustain(note);
        }

        private bool canCommitSharedOpenSustain(DrawableShredHitObject note)
            => pendingSharedOpenSustains.TryGetValue(note, out int anchor) && (anchor & heldPickMask) != 0;

        private void cancelReleasedSharedOpenAttacks()
        {
            foreach (var note in pendingSharedOpenSustains
                .Where(entry => (entry.Value & heldPickMask) == 0).Select(entry => entry.Key).ToArray())
            {
                var chord = chordAt(note);
                foreach (var member in chord)
                {
                    pendingSharedOpenSustains.Remove(member);
                    chordInputs.Remove(member);
                }
                for (int row = 0; row < 2; row++)
                {
                    if (armed[row]?.Intersect(chord).Any() != true) continue;
                    armed[row] = null;
                    armedPickCount[row] = 0;
                }
            }
        }

        private void releaseUnheldOpenSustains()
        {
            // The last global contact can belong to either row. Resolve both
            // members immediately, while unrelated holds remain row-local.
            foreach (var note in AllHitObjects.OfType<DrawableShredHitObject>()
                .Where(n => n.HitObject.IsOpenLong && n.IsHolding && !hasOpenSustainContact(n)).ToArray())
                note.Release();
        }
    }
}
