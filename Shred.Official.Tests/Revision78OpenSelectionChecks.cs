using osu.Framework.Allocation;
using osu.Framework.Input.StateChanges;
using osu.Framework.Testing;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Shred.Edit;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Screens.Edit;
using osuTK;
using osuTK.Input;

internal partial class Revision54EditorRateChecks
{
    private IEnumerator<Func<bool>> checkRevision78OpenSelection(Editor editor, ShredHitObjectComposer composer)
    {
        var map = editor.Dependencies.Get<EditorBeatmap>();
        var clock = editor.Dependencies.Get<EditorClock>();
        composer.StepRecorder.Enabled.Value = false;
        map.TimelineZoom = .4;
        clock.Stop();

        void move(Vector2 position)
            => new MousePositionAbsoluteInput { Position = position }.Apply(pointerInput.CurrentState, pointerInput);
        void button(bool down)
            => new MouseButtonInput(MouseButton.Left, down).Apply(pointerInput.CurrentState, pointerInput);

        foreach (int row in new[] { 0, 1 })
        foreach (double offset in new[] { -8d, 0, 8 })
        {
            map.BeginChange();
            map.Clear();
            var open = new ShredHitObject { Row = row, Fret = 0, StartTime = 4250 };
            var fret = new ShredHitObject
            {
                Row = row, Fret = 2, StartTime = 4250 + offset,
                Articulation = ShredPracticeArticulation.HammerPull,
            };
            map.AddRange(new[] { open, fret });
            map.EndChange();
            map.SelectedHitObjects.Clear();
            clock.Seek(4000);
            composer.SetSelectTool();
            yield return () => true;
            yield return () => true;

            // Intersect the thin OPEN bar with the fretted note's sheared
            // surface, including neighbours whose timestamps are not equal.
            Vector2 openCentre = composer.Grid.PositionAt(open.Column, open.StartTime);
            Vector2 fretCentre = composer.Grid.PositionAt(fret.Column, fret.StartTime);
            Vector2 direction = composer.Grid.Skin.Direction(row);
            float dy = openCentre.Y - fretCentre.Y;
            Vector2 overlap = composer.Grid.ToScreenSpace(new Vector2(
                fretCentre.X + dy * direction.X / direction.Y, openCentre.Y));
            Vector2 exposedOpen = composer.Grid.ToScreenSpace(composer.Grid.PositionAt(row * 6 + 5, open.StartTime));
            string label = $"row={row}, offset={offset}";
            check(composer.Grid.HeadContains(open, overlap) && composer.Grid.HeadContains(fret, overlap),
                "OPEN click fixture overlaps both visible heads: " + label);
            check(composer.Grid.NoteContains(fret, overlap) && !composer.Grid.NoteContains(open, overlap),
                "fretted head owns the covered OPEN click area: " + label);
            check(composer.Grid.NoteContains(open, exposedOpen),
                "exposed OPEN head remains selectable at full width: " + label);

            move(exposedOpen);
            yield return () => true;
            button(true);
            yield return () => true;
            button(false);
            yield return () => true;
            check(map.SelectedHitObjects.Count == 1 && map.SelectedHitObjects.Contains(open),
                "mouse click selects the exposed OPEN first: " + label);
            move(overlap);
            yield return () => true;
            button(true);
            yield return () => true;
            button(false);
            yield return () => true;
            check(map.SelectedHitObjects.Count == 1 && map.SelectedHitObjects.Contains(fret),
                "mouse click prioritises the fretted note over an already-selected OPEN: " + label);
        }

        foreach (int row in new[] { 0, 1 })
        {
            map.BeginChange();
            map.Clear();
            var open = new ShredHitObject { Row = row, Fret = 0, StartTime = 4250 };
            var fret = new ShredHitObject { Row = row, Fret = 3, StartTime = 4250 };
            map.AddRange(new[] { open, fret });
            map.EndChange();
            map.SelectedHitObjects.Clear();
            clock.Seek(4000);
            composer.ChildrenOfType<HitObjectCompositionToolButton>()
                .Single(b => b.Tool is ShredCompositionTool t && t.Articulation == ShredPracticeArticulation.Pick).Select();
            yield return () => true;
            yield return () => true;
            Vector2 position = composer.Grid.ToScreenSpace(composer.Grid.PositionAt(fret.Column, fret.StartTime));
            move(position);
            revision57Key(Key.ControlLeft, true);
            yield return () => true;
            button(true);
            yield return () => true;
            button(false);
            revision57Key(Key.ControlLeft, false);
            yield return () => true;
            check(map.HitObjects.Count == 2 && map.SelectedHitObjects.Count == 1 && map.SelectedHitObjects.Contains(fret),
                "Ctrl-click from a creation tool selects the fretted note above OPEN without placing another note " + row);
        }
    }
}
