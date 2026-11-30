using System;
using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Rulesets.Shred.Objects.Drawables;
using osu.Game.Rulesets.Shred.Edit;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.Shred.UI
{
	public partial class ShredHitObjectContainer : HitObjectContainer
	{
        public ShredOpenSustainUnderlay OpenSustainUnderlay { get; } = new ShredOpenSustainUnderlay();
        private readonly HashSet<ShredNoteVisual> attachedOpenSustains = new();
        private readonly HashSet<ShredNoteVisual> aliveOpenSustains = new();
        private readonly DrawableHitObject[] previousInColumn = new DrawableHitObject[12];

        private readonly bool[] separators = new bool[12];
        private readonly float?[] directions = new float?[12];

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();
            Array.Clear(previousInColumn);
            Array.Clear(separators);
            Array.Clear(directions);
            aliveOpenSustains.Clear();
            // Each column retains chronological draw order even though OPEN
            // bars occupy the back layer. One pass through visible heads
            // handles dense runs without pairwise map searches.
            foreach (var child in AliveInternalChildren)
            {
                if (child is not DrawableHitObject drawable || drawable.HitObject is not ShredHitObject note) continue;
                var visual = getVisual(drawable);
                if (visual?.CanAttachOpenSustain == true && drawable.Alpha > 0)
                {
                    visual.AttachOpenSustain(OpenSustainUnderlay);
                    aliveOpenSustains.Add(visual);
                    attachedOpenSustains.Add(visual);
                }
                if (note.IsWham) continue;
                if (visual == null || !visual.CanOverlap || drawable.Alpha <= 0) continue;
                var previous = previousInColumn[note.Column];
                previousInColumn[note.Column] = drawable;
                if (previous == null) continue;
                var olderVisual = getVisual(previous);
                float distance = Math.Abs(drawable.Y - previous.Y);
                float halfHeights = (drawable.DrawHeight + previous.DrawHeight) / 2;
                // Even when the fills are separate, a halo may meet the next note.
                float boundary = drawable.Y - previous.Y;
                float direction = Math.Sign(previous.Y - drawable.Y);
                if (direction == 0) direction = directions[note.Column] ?? 1;
                boundary += direction * drawable.DrawHeight / 2;
                olderVisual.SetOverlap(distance < halfHeights + olderVisual.HaloExtent ? boundary : null,
                    separators[note.Column], direction);
                separators[note.Column] = distance < halfHeights - 0.001f;
                directions[note.Column] = direction;
            }
            // Remove proxies immediately when a note is culled, deleted or
            // resized into a short note. Seeking/undo can reuse its proxy.
            foreach (var visual in attachedOpenSustains)
                if (!aliveOpenSustains.Contains(visual)) visual.DetachOpenSustain();
            attachedOpenSustains.IntersectWith(aliveOpenSustains);
            for (int column = 0; column < previousInColumn.Length; column++)
                if (previousInColumn[column] is { } last)
                    getVisual(last).SetOverlap(null, separators[column], directions[column]);
        }

        private static ShredNoteVisual getVisual(DrawableHitObject drawable)
            => drawable switch
            {
                DrawableShredHitObject gameplay => gameplay.NoteVisual,
                DrawableShredEditorNote editor => editor.NoteVisual,
                _ => null
            };

		protected override int Compare(Drawable x, Drawable y)
		{
			if (x is DrawableHitObject a && y is DrawableHitObject b)
			{
				// OPEN bars must never cover fretted heads, halos or sustain
				// bodies. Order the complete drawable so editor selection and
				// gameplay use the same layers without duplicating visuals.
				if (a.HitObject is ShredHitObject first && b.HitObject is ShredHitObject second
				    && first.IsOpen != second.IsOpen)
				{
					if (first.IsOpen) return -1;
					return 1;
				}
				// Ascending draw order: upstream/newer heads are painted last.
				int order = a.HitObject.StartTime.CompareTo(b.HitObject.StartTime);
				if (order != 0) return order;
			}
			return base.Compare(x, y);
		}
	}
}
