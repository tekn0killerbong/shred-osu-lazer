using osu.Framework.Allocation;
using osu.Framework.Input.StateChanges;
using osu.Framework.Testing;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Shred.Edit;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Screens.Edit;
using osuTK;
using osuTK.Input;

internal partial class Revision54EditorRateChecks
{
    private IEnumerable<Func<bool>> tailZone72(Editor editor)
    {
        var composer = editor.ChildrenOfType<ShredHitObjectComposer>().Single();
        var map = editor.Dependencies.Get<EditorBeatmap>();
        var clock = editor.Dependencies.Get<EditorClock>();
        var divisor = editor.Dependencies.Get<BindableBeatDivisor>();
        composer.StepRecorder.Enabled.Value = false; composer.SetSelectTool();
        map.BeginChange(); map.Clear();
        foreach (var group in map.ControlPointInfo.Groups.ToArray()) map.ControlPointInfo.RemoveGroup(group);
        map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
        map.ControlPointInfo.Add(4500, new TimingControlPoint { BeatLength = 400 });
        map.EndChange(); clock.Stop(); clock.Seek(3500);
        foreach (int row in new[] { 0, 1 })
        foreach (int spacing in new[] { 4, 6, 12 })
        foreach (double zoom in new[] { .2, .8 })
        foreach (var endpoint in new[] { (4125d, 4031.25), (4166.666666, 4072.916666), (4500d, 4406.25), (4520d, 4431.25) })
        {
            map.TimelineZoom = zoom; divisor.SetArbitraryDivisor(spacing); clock.Seek(endpoint.Item1 - 200);
            map.BeginChange(); map.Clear();
            var sustain = new ShredHitObject { Row = row, Fret = 2, StartTime = 3500, Duration = endpoint.Item1 - 3500 };
            var head = new ShredHitObject { Row = row, Fret = 2, StartTime = endpoint.Item1 };
            map.Add(sustain); map.Add(head); map.EndChange(); yield return () => true;
            var grid = composer.Grid;
            check(close(grid.TailInteractionStart(sustain), endpoint.Item2), "fixed 3/16 zone ignores grid alignment/spacing and integrates crossed BPM");
            Vector2 screen(double time, bool wing = false) => grid.ToScreenSpace(grid.PositionAt(sustain.Column, time)
                + new Vector2(wing ? grid.NoteSize(2).X / 2 + 2 * grid.Unit : 0, 0));
            check(grid.EndHandleContains(sustain, screen(endpoint.Item2 + 2, true)), "inside 3/16 tail zone resizes on either row and zoom");
            check(!grid.EndHandleContains(sustain, screen(endpoint.Item2 - 2, true)), "outside 3/16 tail zone is not a resize handle");
            if (!grid.HeadContains(head, screen(endpoint.Item2 - 2)))
                check(grid.NoteContains(sustain, screen(endpoint.Item2 - 2)), "uncovered body beyond tail zone stays available for movement");
            Vector2 size = grid.NoteSize(2), direction = grid.Skin.Direction(row);
            foreach (float x in new[] { -.49f, 0, .49f })
            foreach (float y in new[] { -.49f, 0, .49f })
            {
                Vector2 point = grid.ToScreenSpace(grid.PositionAt(sustain.Column, head.StartTime)
                    + new Vector2(x * size.X + y * size.Y * direction.X / direction.Y, y * size.Y));
                check(grid.HeadContains(head, point) && !grid.EndHandleContains(sustain, point) && !grid.NoteContains(sustain, point),
                    "overlapping short head retains its entire clickable surface");
            }
        }
        // Real marquee input from the tail side: short heads first, LNs only
        // after crossing the same boundary, also with right-held mirrored rows.
        map.TimelineZoom = .4; divisor.SetArbitraryDivisor(4); clock.Seek(4000);
        foreach (int row in new[] { 0, 1 })
        foreach (bool control in new[] { false, true })
        {
            map.BeginChange(); map.Clear();
            var tails = Enumerable.Range(0, 2).Select(r => new ShredHitObject { Row = r, Fret = 2, StartTime = 4000, Duration = 250 }).ToArray();
            var heads = Enumerable.Range(0, 2).Select(r => new ShredHitObject { Row = r, Fret = 2, StartTime = 4250 }).ToArray();
            map.AddRange(tails); map.AddRange(heads); map.EndChange(); map.SelectedHitObjects.Clear();
            yield return () => true;
            var grid = composer.Grid;
            double boundary = 4250 - 500 * 3.0 / 16;
            Vector2 origin = grid.PositionAt(row * 6 + 2, 4350);
            float halfWidth = grid.NoteSize(2).X / 2;
            void move(Vector2 local) => new MousePositionAbsoluteInput { Position = grid.ToScreenSpace(local) }.Apply(pointerInput.CurrentState, pointerInput);
            void dragTo(double time) => move(new Vector2(origin.X + halfWidth + 8 * grid.Unit, grid.PositionAt(row * 6 + 2, time).Y));
            move(origin - new Vector2(halfWidth + 8 * grid.Unit, 0)); yield return () => true;
            if (control) revision57Key(Key.ControlLeft, true);
            new MouseButtonInput(MouseButton.Left, true).Apply(pointerInput.CurrentState, pointerInput); yield return () => true;
            dragTo(boundary + 2); yield return () => true;
            check(map.SelectedHitObjects.ToHashSet().SetEquals(new[] { heads[row] }), "tail-side marquee selects only endpoint note within 3/16");
            new MouseButtonInput(MouseButton.Right, true).Apply(pointerInput.CurrentState, pointerInput); yield return () => true;
            check(map.SelectedHitObjects.ToHashSet().SetEquals(heads), "mirrored marquee protects both LN tails");
            dragTo(boundary); yield return () => true;
            check(map.SelectedHitObjects.ToHashSet().SetEquals(heads), "exact 3/16 boundary still excludes LNs from marquee");
            dragTo(boundary - 2); yield return () => true;
            check(map.SelectedHitObjects.ToHashSet().SetEquals(heads.Concat(tails)), "crossing 3/16 selects whole LNs on both grids");
            dragTo(boundary + 2); yield return () => true;
            check(map.SelectedHitObjects.ToHashSet().SetEquals(heads), "dragging back into tail zone removes only LNs from marquee");
            new MouseButtonInput(MouseButton.Left, false).Apply(pointerInput.CurrentState, pointerInput);
            new MouseButtonInput(MouseButton.Right, false).Apply(pointerInput.CurrentState, pointerInput);
            if (control) revision57Key(Key.ControlLeft, false);
            yield return () => true;
        }
        foreach (var step in tailHandleSteps(editor)) yield return step;
    }
}
