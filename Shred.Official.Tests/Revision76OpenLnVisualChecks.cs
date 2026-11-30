using System.Reflection;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.Rulesets.Shred.Edit;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Rulesets.Shred.UI;
using osu.Game.Screens.Edit;
using osuTK;
using osuTK.Graphics;

internal partial class Revision54EditorRateChecks
{
    private IEnumerator<Func<bool>> checkRevision76OpenLnVisuals(Editor editor, ShredHitObjectComposer composer)
    {
        var map = editor.Dependencies.Get<EditorBeatmap>();
        var clock = editor.Dependencies.Get<EditorClock>();
        var history = editor.Dependencies.Get<IEditorChangeHandler>();
        composer.StepRecorder.Enabled.Value = false;
        clock.Stop();
        clock.Seek(4800);
        map.TimelineZoom = .4;
        map.BeginChange();
        map.Clear();
        foreach (int row in new[] { 0, 1 })
        {
            map.Add(new ShredHitObject { Row = row, Fret = 0, StartTime = 5000, Duration = 1500 });
            map.Add(new ShredHitObject { Row = row, Fret = 2, StartTime = 5100, Duration = 400 });
        }
        map.EndChange();
        var container = composer.Grid.ChildrenOfType<ShredHitObjectContainer>().Single();
        yield return () => container.OpenSustainUnderlay.Children.Count == 2
            && composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().All(n => n.NoteVisual != null);
        yield return () => true;

        var siblings = ((IEnumerable<Drawable>)typeof(CompositeDrawable)
            .GetProperty("InternalChildren", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(container.Parent)!).ToArray();
        check(container.OpenSustainUnderlay.Parent == container.Parent
            && Array.IndexOf(siblings, container.OpenSustainUnderlay) < Array.IndexOf(siblings, container),
            "Open LN bodies use a shared layer below every regular note");
        check(container.OpenSustainUnderlay.Children.All(p => p.IsProxy),
            "Open LN underlay reuses original transforms instead of independent animations");

        foreach (var drawable in composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>())
        {
            var visual = drawable.NoteVisual;
            var body = revision76VisualField<Box>(visual, "body");
            var head = revision76VisualField<ShredGlyph>(visual, "head");
            if (drawable.HitObject.IsOpenLong)
            {
                var openBody = revision76VisualField<Box>(visual, "openBody");
                check(openBody.Colour == Color4.White && close(openBody.Alpha, ShredNoteVisual.OpenSustainOpacity),
                    "Open LN extension is translucent white on row " + drawable.HitObject.Row);
                check(body.Alpha == 0 && visual.HasOpenSustainUnderlay && !head.HasProxy,
                    "only the Open LN extension moves below notes; its head keeps normal layering");
                check(close(openBody.DrawWidth, (composer.Grid.Skin.FretCentre(4) - composer.Grid.Skin.FretCentre(2)) * composer.Grid.Unit)
                    && close(openBody.DrawHeight, body.DrawHeight)
                    && close(head.DrawWidth, composer.Grid.NoteSize(0).X),
                    "Open LN narrows only its extension to the two central spaces, preserving its head and tail geometry");
            }
            else
            {
                check(revision76VisualField<Box>(visual, "openBody") == null && body.Alpha == 1,
                    "regular LNs keep their original body and allocate no Open underlay drawables");
                check(body.Colour == ShredNoteVisual.SustainColour(ShredPlayfield.FretColour(drawable.HitObject.Fret)),
                    "regular LN extension colour stays unchanged");
            }
        }

        void checkColumnEdges(string skinName)
        {
            foreach (var drawable in composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().Where(n => n.HitObject.IsOpenLong))
            {
                var openBody = revision76VisualField<Box>(drawable.NoteVisual, "openBody");
                int row = drawable.HitObject.Row;
                Vector2 left = composer.Grid.ToLocalSpace(openBody.ToScreenSpace(new Vector2(0, openBody.DrawHeight / 2)));
                Vector2 right = composer.Grid.ToLocalSpace(openBody.ToScreenSpace(new Vector2(openBody.DrawWidth, openBody.DrawHeight / 2)));
                Vector2 second = composer.Grid.Receiver(row, 2);
                Vector2 fourth = composer.Grid.Receiver(row, 4);
                float shear = composer.Grid.Skin.Shear(row);
                check(Math.Abs(left.X - (second.X - shear * (left.Y - second.Y))) < .01
                    && Math.Abs(right.X - (fourth.X - shear * (right.Y - fourth.Y))) < .01,
                    "Open extension edges follow columns 2 and 4 on row " + row + " with " + skinName);
            }
        }
        checkColumnEdges("default skin");
        var originalWidths = composer.Grid.Skin.ColumnWidth;
        var originalSpacing = composer.Grid.Skin.ColumnSpacing;
        composer.Grid.Skin.ColumnWidth = new[] { 22f, 35f, 59f, 72f, 46f };
        composer.Grid.Skin.ColumnSpacing = new[] { 7f, 15f, 28f, 41f };
        yield return () => true;
        yield return () => true;
        checkColumnEdges("asymmetric skin");
        composer.Grid.Skin.ColumnWidth = originalWidths;
        composer.Grid.Skin.ColumnSpacing = originalSpacing;
        yield return () => true;
        yield return () => true;

        clock.Seek(5500);
        yield return () => true;
        yield return () => true;
        foreach (var drawable in composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().Where(n => n.HitObject.IsOpenLong))
        {
            var clip = revision76VisualField<Container>(drawable.NoteVisual, "openSustainClip");
            float direction = Math.Sign(composer.Grid.Travel(drawable.HitObject.Row).Y);
            float boundary = composer.Grid.Receiver(drawable.HitObject.Row, 0).Y
                + direction * composer.Grid.NoteSize(0).Y / 2;
            Vector2 point = direction > 0 ? new Vector2(0, clip.DrawHeight) : Vector2.Zero;
            check(clip.Masking && Math.Abs(composer.Grid.ToLocalSpace(clip.ToScreenSpace(point)).Y - boundary) < .01,
                "proxied Open extension keeps the editor receiver mask after its head passes on row " + drawable.HitObject.Row);
        }

        clock.Seek(7000);
        yield return () => container.OpenSustainUnderlay.Children.Count == 0;
        check(container.OpenSustainUnderlay.Children.Count == 0, "seeking past Open LN tails removes their underlay proxies");
        clock.Seek(4800);
        yield return () => container.OpenSustainUnderlay.Children.Count == 2;
        check(container.OpenSustainUnderlay.Children.Count == 2, "seeking backwards restores each Open LN body exactly once");

        var open = map.HitObjects.OfType<ShredHitObject>().Single(n => n.Row == 0 && n.IsOpenLong);
        map.BeginChange(); open.Duration = 0; map.Update(open); map.EndChange();
        yield return () => container.OpenSustainUnderlay.Children.Count == 1;
        check(container.OpenSustainUnderlay.Children.Count == 1, "resizing Open LN into a short note removes only its body");
        map.BeginChange(); open.Duration = 1500; map.Update(open); map.EndChange();
        yield return () => container.OpenSustainUnderlay.Children.Count == 2;
        check(container.OpenSustainUnderlay.Children.Count == 2, "extending a short Open recreates its underlay without duplicates");

        map.BeginChange(); map.Clear(); map.EndChange();
        yield return () => container.OpenSustainUnderlay.Children.Count == 0;
        check(container.OpenSustainUnderlay.Children.Count == 0, "deleting Open LNs leaves no orphan underlay");
        history.RestoreState(-1);
        yield return () => container.OpenSustainUnderlay.Children.Count == 2;
        check(map.HitObjects.OfType<ShredHitObject>().Count(n => n.IsOpenLong) == 2,
            "undo restores Open LN bodies and heads together");

        using var layering = checkRevision78OpenLayering(editor, composer);
        while (layering.MoveNext()) yield return layering.Current;
    }

    private static T revision76VisualField<T>(ShredNoteVisual visual, string name) where T : class
        => typeof(ShredNoteVisual).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(visual) as T;
}
