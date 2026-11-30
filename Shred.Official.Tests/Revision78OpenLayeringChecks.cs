using System.Reflection;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Shred.Edit;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Rulesets.Shred.Objects.Drawables;
using osu.Game.Rulesets.Shred.UI;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.GameplayTest;
using osu.Game.Screens.Play;

internal partial class Revision54EditorRateChecks
{
    private IEnumerator<Func<bool>> checkRevision78OpenLayering(Editor editor, ShredHitObjectComposer composer)
    {
        var map = editor.Dependencies.Get<EditorBeatmap>();
        var clock = editor.Dependencies.Get<EditorClock>();
        clock.Stop();
        clock.Seek(4800);
        map.TimelineZoom = .4;
        foreach (bool reverseInsertion in new[] { false, true })
        {
            var fixture = new List<ShredHitObject>();
            foreach (int row in new[] { 0, 1 })
            {
                // The Open bar is newer than some fretted heads, equal to
                // others and older than the last HP. All fretted parts must
                // stay above it regardless of map insertion order.
                fixture.Add(new ShredHitObject { Row = row, Fret = 0, StartTime = 5000, Duration = 500 });
                fixture.Add(new ShredHitObject { Row = row, Fret = 0, StartTime = 5500 });
                fixture.Add(new ShredHitObject { Row = row, Fret = 2, StartTime = 4990 });
                fixture.Add(new ShredHitObject { Row = row, Fret = 3, StartTime = 5000, Duration = 600 });
                fixture.Add(new ShredHitObject { Row = row, Fret = 4, StartTime = 5030,
                    Articulation = ShredPracticeArticulation.HammerPull });
                fixture.Add(new ShredHitObject { Row = row, Fret = 5, StartTime = 5500, Duration = 300,
                    Articulation = ShredPracticeArticulation.HammerPull });
            }
            if (reverseInsertion) fixture.Reverse();
            map.BeginChange(); map.Clear();
            foreach (var note in fixture) map.Add(note);
            map.EndChange();
            yield return () => composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().Count() == fixture.Count
                && composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().All(n => n.NoteVisual != null);
            yield return () => true;
            var container = composer.Grid.ChildrenOfType<ShredHitObjectContainer>().Single();
            checkOpenDrawOrder(container, "editor insertion reversed=" + reverseInsertion);
            map.SelectedHitObjects.Clear();
            foreach (var note in fixture.Where(n => n.IsOpen)) map.SelectedHitObjects.Add(note);
            yield return () => composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>()
                .Where(n => n.HitObject.IsOpen).All(n => n.EditorSelected);
            checkOpenDrawOrder(container, "selected Open notes, insertion reversed=" + reverseInsertion);
            map.SelectedHitObjects.Clear();
        }

        // Re-enter through the real Test workflow, so these are actual loaded
        // gameplay drawables built from the editor's saved/test beatmap.
        clock.Seek(4800);
        check((bool)typeof(Editor).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(editor, null)!, "mixed Open/fretted visual fixture saves before entering Test");
        editor.TestGameplay();
        yield return () => ScreenStack.CurrentScreen is EditorPlayer p && p.IsLoaded;
        var player = (EditorPlayer)ScreenStack.CurrentScreen;
        var field = player.ChildrenOfType<ShredPlayfield>().Single();
        var gameplayClock = player.ChildrenOfType<GameplayClockContainer>().Single();
        yield return () => !gameplayClock.IsPaused.Value;
        gameplayClock.Stop();
        gameplayClock.Seek(4800);
        yield return () => field.AllHitObjects.OfType<DrawableShredHitObject>().Count() == 12
            && field.AllHitObjects.OfType<DrawableShredHitObject>().All(n => n.NoteVisual != null);
        yield return () => true;
        checkOpenDrawOrder(field.ChildrenOfType<ShredHitObjectContainer>().Single(), "actual gameplay Test");
        player.Exit();
        yield return () => ScreenStack.CurrentScreen == editor;
    }

    private void checkOpenDrawOrder(ShredHitObjectContainer container, string label)
    {
        var paintOrder = ((IEnumerable<Drawable>)typeof(CompositeDrawable)
            .GetProperty("InternalChildren", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(container)!).OfType<DrawableHitObject>()
            .Where(n => n.HitObject is ShredHitObject).ToArray();
        var opens = paintOrder.Where(n => ((ShredHitObject)n.HitObject).IsOpen).ToArray();
        var fretted = paintOrder.Where(n => ((ShredHitObject)n.HitObject).Fret > 0).ToArray();
        check(opens.Length == 4 && fretted.Length == 8, label + ": real scene contains short/long Open and fretted notes on both rows");
        check(opens.All(open => fretted.All(fret => Array.IndexOf(paintOrder, open) < Array.IndexOf(paintOrder, fret))),
            label + ": every Open bar is painted before all regular and HP note visuals");
        foreach (int row in new[] { 0, 1 })
        {
            var rowOpen = opens.Where(n => ((ShredHitObject)n.HitObject).Row == row).ToArray();
            var rowFrets = fretted.Where(n => ((ShredHitObject)n.HitObject).Row == row).ToArray();
            check(rowOpen.Select(n => n.HitObject.StartTime).SequenceEqual(rowOpen.Select(n => n.HitObject.StartTime).Order())
                && rowFrets.Select(n => n.HitObject.StartTime).SequenceEqual(rowFrets.Select(n => n.HitObject.StartTime).Order()),
                label + ": note chronology is retained inside each layer on row " + row);
            foreach (var drawable in rowFrets)
            {
                var note = (ShredHitObject)drawable.HitObject;
                ShredNoteVisual visual = null;
                if (drawable is DrawableShredEditorNote editorNote) visual = editorNote.NoteVisual;
                if (drawable is DrawableShredHitObject gameplayNote) visual = gameplayNote.NoteVisual;
                var head = revision76VisualField<ShredGlyph>(visual!, "head");
                var body = revision76VisualField<Box>(visual!, "body");
                var halo = revision76VisualField<Drawable>(visual!, "halo");
                bool descendsFrom(Drawable part)
                {
                    for (Drawable current = part; current != null; current = current.Parent)
                        if (ReferenceEquals(current, drawable)) return true;
                    return false;
                }
                check(head.Alpha > 0 && descendsFrom(head) && !head.HasProxy
                    && (!note.IsLong || body.Alpha > 0 && descendsFrom(body) && !body.HasProxy)
                    && (note.Articulation != ShredPracticeArticulation.HammerPull
                        || halo.Alpha > 0 && descendsFrom(halo) && !halo.HasProxy),
                    label + ": actual head, LN body and HP glow remain together above Open bars, row " + row + " fret " + note.Fret);
            }
        }
    }
}
