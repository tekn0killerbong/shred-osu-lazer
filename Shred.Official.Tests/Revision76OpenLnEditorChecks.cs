using osu.Framework.Allocation;
using osu.Framework.Input.StateChanges;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Database;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Shred.Edit;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose.Components;
using osu.Game.Screens.Menu;
using osuTK;
using osuTK.Input;

internal partial class Revision54EditorRateChecks
{
    private IEnumerator<Func<bool>> runRevision76OpenLnEditorSteps()
    {
        yield return () => ScreenStack?.CurrentScreen is MainMenu;
        Task import = BeatmapManager.Import(new[] { new ImportTask(File.OpenRead(createFixture()), "v76-open-ln.osz") });
        yield return () => import.IsCompleted;
        import.GetAwaiter().GetResult();
        var info = BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v54-shred");
        yield return () => (info = BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v54-shred"))?.Ruleset.ShortName == "shred";
        Beatmap.Value = BeatmapManager.GetWorkingBeatmap(info, refetch: true);
        Ruleset.Value = info.Ruleset;
        ScreenStack.Push(new EditorLoader());
        yield return () => ScreenStack.CurrentScreen is Editor e && e.ReadyForUse;
        var editor = (Editor)ScreenStack.CurrentScreen;
        var composer = editor.ChildrenOfType<ShredHitObjectComposer>().Single();
        var map = editor.Dependencies.Get<EditorBeatmap>();
        var clock = editor.Dependencies.Get<EditorClock>();
        var history = editor.Dependencies.Get<IEditorChangeHandler>();
        var divisor = editor.Dependencies.Get<BindableBeatDivisor>();
        var container = (ShredBlueprintContainer)composer.BlueprintContainer;
        composer.StepRecorder.Enabled.Value = false;
        composer.SnapState.SnapMovedObjects.Value = false;
        map.TimelineZoom = .4;
        divisor.SetArbitraryDivisor(4);
        clock.Stop();
        yield return () => composer.Grid.DrawWidth > 0;

        foreach (int row in new[] { 0, 1 })
        {
            map.BeginChange();
            map.Clear();
            map.Add(new ShredHitObject { Row = row, Fret = 0, StartTime = 4500, HeadSnapDivisor = 6 });
            map.Add(new ShredHitObject { Row = row, Fret = 2, StartTime = 4250, HeadSnapDivisor = 4 });
            map.Add(new ShredHitObject { Row = 1 - row, Fret = 0, StartTime = 4375, HeadSnapDivisor = 4 });
            map.EndChange();
            clock.Seek(4000);
            composer.ChildrenOfType<HitObjectCompositionToolButton>()
                .Single(b => b.Tool is ShredCompositionTool t && t.Articulation == ShredPracticeArticulation.Pick).Select();
            composer.StepRecorder.Enabled.Value = row == 1;
            yield return () => row == 0 || composer.StepRecorder.HasFocus;
            yield return () => true;
            Vector2 openLane(double time)
            {
                Vector2 position = composer.Grid.PositionAt(row * 6 + 1, time);
                position.X -= composer.Grid.NoteSize(1).X / 2 + 20 * composer.Grid.Unit;
                return composer.Grid.ToScreenSpace(position);
            }
            void moveOpen(double time) => new MousePositionAbsoluteInput { Position = openLane(time) }.Apply(pointerInput.CurrentState, pointerInput);
            check(composer.Grid.ColumnAt(openLane(4125)) == row * 6, "OPEN placement fixture uses its row's OPEN lane " + row);
            moveOpen(4125);
            yield return () => true;
            new MouseButtonInput(MouseButton.Left, true).Apply(pointerInput.CurrentState, pointerInput);
            yield return () => true;
            moveOpen(4375);
            yield return () => true;
            moveOpen(4750);
            yield return () => true;
            var placement = composer.ChildrenOfType<ShredPlacementBlueprint>().First(b => b.HitObject.StartTime == 4125);
            check(((ShredHitObject)placement.HitObject).EndTime == 4500,
                "OPEN LN preview stops at the next OPEN head before mouse release " + row);
            new MouseButtonInput(MouseButton.Left, false).Apply(pointerInput.CurrentState, pointerInput);
            yield return () => true;
            var placed = map.HitObjects.OfType<ShredHitObject>().Single(n => n.StartTime == 4125);
            check(placed.Row == row && placed.Fret == 0 && placed.Duration == 375,
                "click-drag creates a full OPEN LN ending exactly on the next OPEN " + row);
            check(placed.TailSnapDivisor == 6, "clamped OPEN tail keeps the existing endpoint's grid type " + row);
            check(map.HitObjects.Count == 4 && map.HitObjects.Any(n => n.StartTime == 4250) && map.HitObjects.Any(n => n.StartTime == 4375),
                "OPEN LN can pass fretted notes and the other row's OPEN " + row);
            history.RestoreState(-1);
            yield return () => true;
            check(map.HitObjects.Count == 3 && !map.HitObjects.Any(n => n.StartTime == 4125), "one undo removes the complete OPEN LN gesture " + row);
            history.RestoreState(1);
            yield return () => true;
            check(map.HitObjects.OfType<ShredHitObject>().Single(n => n.StartTime == 4125).EndTime == 4500,
                "redo restores OPEN LN duration and row " + row);
            composer.StepRecorder.Enabled.Value = false;

            // A short OPEN placed inside cuts exactly there. Ending on it keeps
            // both objects; unrelated frets/rows were already crossed above.
            var inserted = new ShredHitObject { Row = row, Fret = 0, StartTime = 4375, HeadSnapDivisor = 4 };
            map.BeginChange();
            composer.TrimSustainsAt(inserted);
            map.Add(inserted);
            composer.ResolveTailConflicts(new[] { inserted });
            map.EndChange();
            yield return () => true;
            placed = map.HitObjects.OfType<ShredHitObject>().Single(n => n.StartTime == 4125);
            check(placed.EndTime == 4375 && placed.IsLong, "OPEN inside extension trims to its timestamp without deleting the LN " + row);
            check(map.HitObjects.Count == 5, "new OPEN and shortened LN remain distinct " + row);
            composer.ResolveTailConflicts(new[] { inserted });
            check(placed.EndTime == 4375, "touching OPEN tail is not shortened by an extra grid step " + row);

            map.BeginChange();
            map.Clear();
            var sustain = new ShredHitObject { Row = row, Fret = 0, StartTime = 4000, Duration = 500, HeadSnapDivisor = 4, TailSnapDivisor = 4 };
            var tailOpen = new ShredHitObject { Row = row, Fret = 0, StartTime = 4500, HeadSnapDivisor = 4 };
            var onBody = new ShredHitObject { Row = row, Fret = 2, StartTime = 4250, HeadSnapDivisor = 4 };
            map.AddRange(new[] { sustain, tailOpen, onBody });
            map.EndChange();
            clock.Seek(3900);
            composer.SetSelectTool();
            yield return () => true;
            yield return () => true;
            double boundary = composer.Grid.TailInteractionStart(sustain);
            check(close(boundary, 4406.25), "OPEN LN handle uses exactly the last 3/16 beat " + row);
            foreach (int spacing in new[] { 4, 6, 16 })
            {
                divisor.SetArbitraryDivisor(spacing);
                Vector2 near = composer.Grid.ToScreenSpace(composer.Grid.PositionAt(sustain.Column, boundary + 1));
                Vector2 far = composer.Grid.ToScreenSpace(composer.Grid.PositionAt(sustain.Column, boundary - 1));
                check(composer.Grid.EndHandleContains(sustain, near) && !composer.Grid.EndHandleContains(sustain, far)
                    && composer.Grid.NoteContains(sustain, far), "OPEN length handle stays 3/16 at grid divisor " + spacing + "/" + row);
            }
            Vector2 outsideBody = composer.Grid.ToScreenSpace(composer.Grid.PositionAt(row * 6 + 1, boundary + 1));
            check(!composer.Grid.NoteContains(sustain, outsideBody) && !composer.Grid.EndHandleContains(sustain, outsideBody),
                "narrow OPEN extension has no invisible move or resize area in the outer spaces " + row);
            Vector2 wideHead = composer.Grid.ToScreenSpace(composer.Grid.PositionAt(row * 6 + 1, sustain.StartTime));
            check(composer.Grid.HeadContains(sustain, wideHead) && composer.Grid.NoteContains(sustain, wideHead),
                "OPEN head keeps its full selectable width after narrowing the extension " + row);
            Vector2 regularPoint = composer.Grid.ToScreenSpace(composer.Grid.PositionAt(onBody.Column, onBody.StartTime));
            check(composer.Grid.NoteContains(onBody, regularPoint) && !composer.Grid.NoteContains(sustain, regularPoint)
                && !composer.Grid.EndHandleContains(sustain, regularPoint), "fretted note above wide OPEN body remains directly selectable " + row);
            Vector2 tailPoint = composer.Grid.ToScreenSpace(composer.Grid.PositionAt(tailOpen.Column, tailOpen.StartTime));
            check(composer.Grid.HeadContains(tailOpen, tailPoint) && !composer.Grid.NoteContains(sustain, tailPoint)
                && !composer.Grid.EndHandleContains(sustain, tailPoint), "OPEN at LN tail owns its entire head surface " + row);

            foreach (bool crossesTailZone in new[] { false, true })
            {
                map.SelectedHitObjects.Clear();
                new MousePositionAbsoluteInput { Position = tailPoint }.Apply(pointerInput.CurrentState, pointerInput);
                revision57Key(Key.ControlLeft, true);
                yield return () => true;
                new MouseButtonInput(MouseButton.Left, true).Apply(pointerInput.CurrentState, pointerInput);
                yield return () => true;
                double selectionEnd = crossesTailZone ? boundary - 10 : boundary + 10;
                new MousePositionAbsoluteInput { Position = composer.Grid.ToScreenSpace(composer.Grid.PositionAt(sustain.Column, selectionEnd)) }
                    .Apply(pointerInput.CurrentState, pointerInput);
                yield return () => true;
                new MouseButtonInput(MouseButton.Left, false).Apply(pointerInput.CurrentState, pointerInput);
                revision57Key(Key.ControlLeft, false);
                yield return () => true;
                check(map.SelectedHitObjects.Contains(tailOpen) && map.SelectedHitObjects.Contains(sustain) == crossesTailZone,
                    "OPEN tail marquee includes the LN only beyond its 3/16 zone: " + crossesTailZone + "/" + row);
            }

            divisor.SetArbitraryDivisor(4);
            map.BeginChange();
            map.Remove(tailOpen);
            sustain.Duration = 250;
            map.Update(sustain);
            map.Add(new ShredHitObject { Row = row, Fret = 0, StartTime = 4500, HeadSnapDivisor = 4 });
            map.EndChange();
            map.SelectedHitObjects.Clear();
            map.SelectedHitObjects.Add(sustain);
            yield return () => true;
            void moveTail(double time) => new MousePositionAbsoluteInput { Position = composer.Grid.ToScreenSpace(composer.Grid.PositionAt(sustain.Column, time)) }.Apply(pointerInput.CurrentState, pointerInput);
            moveTail(4210);
            yield return () => true;
            check(composer.Grid.EndHandleContains(sustain, composer.Grid.ToScreenSpace(composer.Grid.PositionAt(sustain.Column, 4210))),
                "OPEN resize gesture starts in its tail zone " + row);
            new MouseButtonInput(MouseButton.Left, true).Apply(pointerInput.CurrentState, pointerInput);
            yield return () => true;
            moveTail(4710);
            yield return () => true;
            check(sustain.EndTime == 4500, "OPEN LN tail resize is clamped while dragging " + row);
            new MouseButtonInput(MouseButton.Left, false).Apply(pointerInput.CurrentState, pointerInput);
            yield return () => true;
            check(sustain.StartTime == 4000 && sustain.EndTime == 4500, "tail resize preserves OPEN LN head " + row);

            map.BeginChange();
            map.Clear();
            var moving = new ShredHitObject { Row = row, Fret = 0, StartTime = 4000, Duration = 500, HeadSnapDivisor = 4, TailSnapDivisor = 4 };
            map.Add(moving);
            map.Add(new ShredHitObject { Row = row, Fret = 0, StartTime = 4500, HeadSnapDivisor = 4 });
            map.EndChange();
            map.SelectedHitObjects.Clear();
            map.SelectedHitObjects.Add(moving);
            clock.Seek(3900);
            yield return () => true;
            void moveBody(double time) => new MousePositionAbsoluteInput { Position = composer.Grid.ToScreenSpace(composer.Grid.PositionAt(moving.Column, time)) }.Apply(pointerInput.CurrentState, pointerInput);
            moveBody(4100);
            yield return () => true;
            check(composer.Grid.NoteContains(moving, composer.Grid.ToScreenSpace(composer.Grid.PositionAt(moving.Column, 4100)))
                && !composer.Grid.EndHandleContains(moving, composer.Grid.ToScreenSpace(composer.Grid.PositionAt(moving.Column, 4100))),
                "OPEN LN drag starts outside the last 3/16 beat " + row);
            new MouseButtonInput(MouseButton.Left, true).Apply(pointerInput.CurrentState, pointerInput);
            yield return () => true;
            moveBody(4225);
            yield return () => true;
            new MouseButtonInput(MouseButton.Left, false).Apply(pointerInput.CurrentState, pointerInput);
            yield return () => true;
            check(moving.StartTime == 4125 && moving.EndTime == 4500 && moving.IsLong,
                "dragging OPEN body moves its head and trims only the overlap with the next OPEN " + row);

            // Copy/paste and duplication reuse regular LN rules. A pasted OPEN
            // cuts the older sustain; repeated paste cannot leave duplicate heads.
            map.BeginChange();
            map.Clear();
            var source = new ShredHitObject { Row = row, Fret = 0, StartTime = 4000, Duration = 500, HeadSnapDivisor = 4, TailSnapDivisor = 4 };
            map.Add(source);
            map.EndChange();
            map.SelectedHitObjects.Clear();
            map.SelectedHitObjects.Add(source);
            yield return () => true;
            container.ClipboardCommand(Key.C);
            clock.Seek(4250);
            yield return () => true;
            container.ClipboardCommand(Key.V);
            yield return () => true;
            check(map.HitObjects.Count == 2 && source.EndTime == 4250
                && map.HitObjects.OfType<ShredHitObject>().Single(n => n != source).EndTime == 4750,
                "pasted OPEN LN trims older sustain without losing either head or new duration " + row);
            container.ClipboardCommand(Key.V);
            yield return () => true;
            check(map.HitObjects.Count == 2 && map.HitObjects.OfType<ShredHitObject>().All(n => n.IsLong),
                "pasting OPEN LN twice keeps one long note at each head " + row);
            container.ClipboardCommand(Key.D);
            yield return () => true;
            check(map.HitObjects.OfType<ShredHitObject>().Any(n => n.StartTime == 4750 && n.EndTime == 5250),
                "duplicate OPEN LN starts on the final tail, without an extra step " + row);
        }
        var visuals = checkRevision76OpenLnVisuals(editor, composer);
        while (visuals.MoveNext()) yield return visuals.Current;
        var selection = checkRevision78OpenSelection(editor, composer);
        while (selection.MoveNext()) yield return selection.Current;
    }
}
