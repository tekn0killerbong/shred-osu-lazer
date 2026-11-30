using System.Reflection;
using System.IO.Compression;
using osu.Framework.Allocation;
using osu.Framework.Input.StateChanges;
using osu.Framework.Screens;
using osu.Framework.Testing;
using global::osu.Game.Database;
using global::osu.Game.Graphics.UserInterfaceV2;
using global::osu.Game.Rulesets.Edit;
using global::osu.Game.Rulesets.Shred;
using global::osu.Game.Rulesets.Shred.Compatibility;
using global::osu.Game.Rulesets.Shred.Edit;
using global::osu.Game.Rulesets.Shred.Gameplay;
using global::osu.Game.Rulesets.Shred.Objects;
using global::osu.Game.Screens.Edit;
using global::osu.Game.Screens.Edit.Compose.Components;
using global::osu.Game.Screens.Menu;
using osuTK;
using osuTK.Input;

internal partial class Revision54EditorRateChecks
{
    private IEnumerator<Func<bool>> runRevision72EditorSteps()
    {
        yield return () => ScreenStack?.CurrentScreen is MainMenu;
        Task import = BeatmapManager.Import(new[] { new ImportTask(File.OpenRead(createFixture()), "v72.osz") });
        yield return () => import.IsCompleted; import.GetAwaiter().GetResult();
        var info = BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v54-shred");
        yield return () => (info = BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v54-shred"))?.Ruleset.ShortName == "shred";
        Beatmap.Value = BeatmapManager.GetWorkingBeatmap(info, refetch: true); Ruleset.Value = info.Ruleset;
        ScreenStack.Push(new EditorLoader());
        yield return () => ScreenStack.CurrentScreen is Editor e && e.ReadyForUse;
        var editor = (Editor)ScreenStack.CurrentScreen;
        var composer = editor.ChildrenOfType<ShredHitObjectComposer>().Single();
        var recorder = composer.StepRecorder;
        var map = editor.Dependencies.Get<EditorBeatmap>();
        var clock = editor.Dependencies.Get<EditorClock>();
        var divisor = editor.Dependencies.Get<BindableBeatDivisor>();
        var history = editor.Dependencies.Get<IEditorChangeHandler>();
        recorder.Enabled.Value = false;
        map.BeginChange(); map.Clear(); map.EndChange(); clock.Stop(); clock.Seek(5000);
        divisor.SetArbitraryDivisor(4);
        composer.ChildrenOfType<HitObjectCompositionToolButton>()
            .Single(b => b.Tool is ShredCompositionTool t && t.Articulation == ShredPracticeArticulation.Pick).Select();
        recorder.Enabled.Value = true;
        yield return () => recorder.HasFocus && composer.Grid.DrawWidth > 0;
        var rate = editor.ChildrenOfType<global::osu.Game.Screens.Edit.Components.PlaybackRateControl>().Single();
        rate.Current.Value = .5;
        revision57Key(Key.A, true); revision57Key(Key.S, true);
        DateTime began = DateTime.UtcNow;
        yield return () => (DateTime.UtcNow - began).TotalMilliseconds >= 200;
        revision57Key(Key.S, false);
        check(map.HitObjects.Count == 2 && map.HitObjects.Cast<ShredHitObject>().All(n => !n.IsLong), "real key input creates two short heads before threshold");
        yield return () => map.HitObjects.Cast<ShredHitObject>().Any(n => n.IsLong);
        double firstStep = 5125;
        var held = map.HitObjects.Cast<ShredHitObject>().Single(n => n.Fret == 1);
        var released = map.HitObjects.Cast<ShredHitObject>().Single(n => n.Fret == 2);
        check(close(held.EndTime, firstStep) && !released.IsLong, "666ms extends held note but preserves released member");
        check((DateTime.UtcNow - began).TotalMilliseconds < 1100, "timer uses real time at 50% playback");
        yield return () => close(composer.Grid.CurrentTime, firstStep);
        check(close(clock.CurrentTimeAccurate, firstStep), "first automatic step visibly advances grid");
        revision57Key(Key.Z, true); began = DateTime.UtcNow;
        yield return () => (DateTime.UtcNow - began).TotalMilliseconds >= 200;
        revision57Key(Key.Z, false);
        yield return () => (DateTime.UtcNow - began).TotalMilliseconds >= 550;
        check(close(held.EndTime, firstStep), "new fret restarts interval");
        yield return () => held.EndTime > firstStep;
        check(close(held.EndTime, 5250) && !map.HitObjects.Cast<ShredHitObject>().Single(n => n.Row == 1).IsLong, "release leaves running timer intact");
        new MousePositionAbsoluteInput { Position = composer.Grid.ToScreenSpace(composer.Grid.Receiver(0, 2)) }.Apply(pointerInput.CurrentState, pointerInput);
        new MouseScrollRelativeInput { Delta = new Vector2(0, -1) }.Apply(pointerInput.CurrentState, pointerInput);
        yield return () => true;
        check(close(held.EndTime, 5375), "mouse wheel extends held LN by current subdivision");
        began = DateTime.UtcNow;
        yield return () => (DateTime.UtcNow - began).TotalMilliseconds >= 900;
        check(close(held.EndTime, 5375), "mouse wheel cancels automatic timer for gesture");
        new MouseScrollRelativeInput { Delta = new Vector2(0, 1) }.Apply(pointerInput.CurrentState, pointerInput);
        yield return () => true;
        check(close(held.EndTime, 5250), "reverse wheel shortens same LN");
        revision57Tap(Key.Right);
        yield return () => true;
        check(close(held.EndTime, 5375), "Right remains a forward step");
        revision57Key(Key.A, false);
        yield return () => true;
        check(close(clock.CurrentTimeAccurate, 5375), "last LN release adds no step");
        history.RestoreState(-1); yield return () => true;
        check(map.HitObjects.Count == 3 && close(map.HitObjects.Cast<ShredHitObject>().Single(n => n.Row == 0 && n.Fret == 1).EndTime, 5250)
            && close(clock.CurrentTimeAccurate, 5250), "undo shortens only the last recorder step and returns to its start");
        history.RestoreState(1); yield return () => true;
        check(map.HitObjects.Count == 3 && close(map.HitObjects.Cast<ShredHitObject>().Single(n => n.Row == 0 && n.Fret == 1).EndTime, 5375)
            && close(clock.CurrentTimeAccurate, 5375), "redo restores the last LN step and its endpoint");
        revision57Key(Key.D, true);
        yield return () => map.HitObjects.Cast<ShredHitObject>().Any(n => n.Fret == 3 && n.IsLong);
        revision57Key(Key.D, false);
        check(map.HitObjects.Count == 4, "next gesture has automatic extension again");
        recorder.Enabled.Value = false;
        editor.Mode.Value = EditorScreenMode.SongSetup;
        yield return () => editor.ChildrenOfType<ShredDifficultySection>().Any(s => s.IsLoaded);
        var section = editor.ChildrenOfType<ShredDifficultySection>().Single();
        check(!section.ChildrenOfType<ShredAccuracySlider>().Any() && section.ChildrenOfType<FormSliderBar<float>>().Count() == 1, "setup keeps HP slider only");
        var accuracy = section.ChildrenOfType<osu.Framework.Graphics.Containers.Container>().Single(c => c.Name == "ShredAccuracySummary");
        check(accuracy.ChildrenOfType<FormControlBackground>().Count() == 1, "accuracy uses native dark form background");
        var accuracyText = accuracy.ChildrenOfType<osu.Framework.Graphics.Containers.FillFlowContainer<global::osu.Game.Graphics.Sprites.OsuSpriteText>>().Single();
        check(string.Concat(accuracyText.Children.Select(t => t.Text.ToString())) == "Accuracy   GREAT : ±100ms   OK : picked hammer-pulls   MISS : −165ms/+100ms", "accuracy is a single static summary with current windows");
        yield return () => accuracyText.DrawWidth > 0;
        check(accuracyText.DrawWidth <= accuracyText.Parent.ChildSize.X, "single accuracy line fits the editor form");
        var judgementColours = editor.Dependencies.Get<global::osu.Game.Graphics.OsuColour>();
        foreach (var part in global::osu.Game.Rulesets.Shred.Scoring.ShredAccuracyDisplay.EditorParts.Where(p => p.Result.HasValue))
            check(accuracyText.Children.Single(t => t.Text.ToString() == part.Text).Colour == judgementColours.ForHitResult(part.Result!.Value),
                "accuracy label uses native judgement colour: " + part.Text);
        var attributes = new ShredRuleset().GetBeatmapAttributesForDisplay(map.BeatmapInfo, Array.Empty<global::osu.Game.Rulesets.Mods.Mod>()).ToArray();
        check(attributes.Length == 1 && attributes[0].Acronym == "HP", "song selection only exposes HP");
        check(!ShredAutoImport.HasTag(map.Metadata.Tags), "editor no longer adds visible native tag");
        check((bool)typeof(Editor).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(editor, null)!, "new notes save");
        var export = BeatmapManager.ExportLegacy(BeatmapManager.QueryBeatmap(b => b.ID == info.ID));
        yield return () => export.IsCompleted; export.GetAwaiter().GetResult();
        string exported = Directory.GetFiles(Path.Combine(folder, "exports"), "*.osu").Single();
        string text = File.ReadAllText(exported);
        check(text.Contains(global::osu.Game.Rulesets.Shred.Beatmaps.ShredPortableDecoder.CarrierComment), "export carries invisible format comment");
        check(!text.Split('\n').Any(l => l.StartsWith("Tags:") && l.Contains(ShredAutoImport.Tag)), "export excludes legacy metadata tag");
        using (var bytes = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)))
        using (var reader = new global::osu.Game.IO.LineBufferedReader(bytes))
        {
            var decoded = global::osu.Game.Beatmaps.Formats.Decoder.GetDecoder<global::osu.Game.Beatmaps.Beatmap>(reader).Decode(reader);
            check(ShredAutoImport.IsAuthored(decoded) && decoded.HitObjects.Count == 4, "tag-free export preserves native import and notes");
        }
        string emptyText = text[..(text.IndexOf("[HitObjects]", StringComparison.Ordinal) + "[HitObjects]".Length)] + "\n";
        using (var bytes = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(emptyText)))
        using (var reader = new global::osu.Game.IO.LineBufferedReader(bytes))
        {
            var decoded = global::osu.Game.Beatmaps.Formats.Decoder.GetDecoder<global::osu.Game.Beatmaps.Beatmap>(reader).Decode(reader);
            check(ShredAutoImport.IsAuthored(decoded) && decoded.HitObjects.Count == 0, "empty native carrier remains identifiable without visible tags");
        }
        // The same visual/container path is used in gameplay and the editor.
        editor.Mode.Value = EditorScreenMode.Compose;
        yield return () => editor.ChildrenOfType<ShredHitObjectComposer>().Any();
        composer = editor.ChildrenOfType<ShredHitObjectComposer>().Single();
        map.BeginChange(); map.Clear();
        for (int row = 0; row < 2; row++)
        for (int step = 0; step < 3; step++)
            map.Add(new ShredHitObject { Row = row, Fret = 1, StartTime = 8000 + step * 10,
                Articulation = ShredPracticeArticulation.HammerPull });
        map.EndChange(); clock.Seek(7800);
        yield return () => composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().Count() == 6;
        yield return () => composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().All(n => n.NoteVisual?.CanOverlap == true);
        yield return () => true;
        foreach (int row in new[] { 0, 1 })
        {
            var notes = composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().Where(n => n.HitObject.Row == row).OrderBy(n => n.HitObject.StartTime).ToArray();
            check(!notes[0].NoteVisual.HasOverlapLine && notes[1].NoteVisual.HasOverlapLine && notes[2].NoteVisual.HasOverlapLine, "overlapping heads show leading dark separators on row " + row);
            check(notes[0].NoteVisual.IsHeadClipped && notes[1].NoteVisual.IsHeadClipped && !notes[2].NoteVisual.IsHeadClipped, "older HP head and glow share clipping mask on row " + row);
            float direction = Math.Sign(notes[0].Y - notes[1].Y);
            float boundary = notes[1].Y - notes[0].Y + direction * notes[1].DrawHeight / 2;
            check(close(notes[0].NoteVisual.HeadClipBoundary.Value, boundary), "HP clipping stops exactly at next head on row " + row);
        }
        map.BeginChange();
        foreach (var note in map.HitObjects.ToArray()) note.StartTime = 8000 + (note.StartTime - 8000) * 100;
        map.UpdateAllHitObjects(); map.EndChange();
        yield return () => true;
        check(composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().All(n => !n.NoteVisual.HasOverlapLine), "separators disappear when heads no longer overlap");
        // Pixel-space receiver clipping must stay continuous in both directions,
        // including halos and LN heads (never pinned to the receiver).
        map.BeginChange(); map.Clear();
        foreach (int row in new[] { 0, 1 })
        foreach (bool sustain in new[] { false, true })
        foreach (bool hp in new[] { false, true })
            map.Add(new ShredHitObject { Row = row, Fret = 1 + (sustain ? 2 : 0) + (hp ? 1 : 0),
                StartTime = 4000, Duration = sustain ? 1000 : 0,
                Articulation = hp ? ShredPracticeArticulation.HammerPull : ShredPracticeArticulation.Pick });
        map.EndChange(); clock.Seek(4000);
        yield return () => composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().Count() == 8;
        double passage = composer.Grid.NoteSize(1).Y / Math.Abs(composer.Grid.Travel(0).Y) * composer.Grid.VisibleTime;
        foreach (double fraction in new[] { -.25, 0, .01, .25, .5, .99, 1.01, .5, 0 })
        {
            clock.Seek(4000 + fraction * passage); yield return () => true; yield return () => true;
            foreach (var d in composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>())
            {
                var n = d.HitObject;
                var v = d.NoteVisual;
                var h = (osu.Framework.Graphics.Drawable)typeof(global::osu.Game.Rulesets.Shred.UI.ShredNoteVisual)
                    .GetField("head", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(v)!;
                var clip = (osu.Framework.Graphics.Containers.Container)typeof(DrawableShredEditorNote)
                    .GetField("clip", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(d)!;
                var headMin = clip.ToLocalSpace(h.ToScreenSpace(Vector2.Zero));
                var headMax = clip.ToLocalSpace(h.ToScreenSpace(h.DrawSize));
                float visible = Math.Max(0, Math.Min(clip.DrawHeight, headMax.Y) - Math.Max(0, headMin.Y));
                if (d.Alpha == 0) visible = 0;
                float expected = d.DrawHeight * (float)Math.Clamp(1 - fraction, 0, 1);
                check(Math.Abs(visible - expected) < .15f, $"continuous head passage row={n.Row} LN={n.IsLong} HP={n.Articulation} phase={fraction}");
                check(h.Alpha == 1 && (d.Alpha == 0 || (d.Position - composer.Grid.PositionAt(n.Column, n.StartTime)).Length < .01f),
                    "head follows actual timestamp without opacity switch or receiver pinning");
            }
        }
        clock.Seek(6000); yield return () => true; yield return () => true;
        check(composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().All(n => n.Alpha == 0), "fully passed notes and halos are culled");
        foreach (double duration in new[] { 0d, 500d })
        {
            map.BeginChange(); map.Clear(); map.EndChange();
            map.BeginChange(); map.Add(new ShredHitObject { StartTime = 3000, Fret = 2, Duration = duration }); map.EndChange();
            clock.Seek(8000); history.RestoreState(-1); yield return () => true;
            check(map.HitObjects.Count == 0 && close(clock.CurrentTimeAccurate, 8000), "non-recorder creation undo preserves viewport " + duration);
            clock.Seek(7000); history.RestoreState(1); yield return () => true;
            check(map.HitObjects.Count == 1 && close(clock.CurrentTimeAccurate, 7000), "creation redo preserves viewport " + duration);
            var note = (ShredHitObject)map.HitObjects.Single();
            map.BeginChange(); note.StartTime = 5000; map.UpdateAllHitObjects(); map.EndChange();
            clock.Seek(8000); history.RestoreState(-1); yield return () => true;
            check(close(map.HitObjects.Single().StartTime, 3000) && close(clock.CurrentTimeAccurate, 8000), "move undo preserves viewport " + duration);
            clock.Seek(7000); history.RestoreState(1); yield return () => true;
            check(close(map.HitObjects.Single().StartTime, 5000) && close(clock.CurrentTimeAccurate, 7000), "move redo preserves viewport " + duration);
            note = (ShredHitObject)map.HitObjects.Single();
            if (duration > 0)
            {
                map.BeginChange(); note.Duration = 1500; map.UpdateAllHitObjects(); map.EndChange();
                clock.Seek(8000); history.RestoreState(-1); yield return () => true;
                check(close(((ShredHitObject)map.HitObjects.Single()).Duration, duration) && close(clock.CurrentTimeAccurate, 8000), "mouse LN resize undo preserves viewport");
            }
            map.BeginChange(); map.Remove(map.HitObjects.Single()); map.EndChange();
            clock.Seek(8000); history.RestoreState(-1); yield return () => true;
            check(map.HitObjects.Count == 1 && close(clock.CurrentTimeAccurate, 8000), "deletion undo preserves viewport " + duration);
        }
        map.SelectedHitObjects.AddRange(map.HitObjects); yield return () => true;
        map.SelectedHitObjects.Clear(); yield return () => true;
        clock.Seek(7000); history.RestoreState(-1); yield return () => true;
        check(map.SelectedHitObjects.Count == 1 && close(clock.CurrentTimeAccurate, 7000), "selection-only undo restores selection without seeking");
        recorder = composer.StepRecorder;
        foreach (int spacing in new[] { 4, 6 })
        foreach (double offset in new[] { -30d, 30d })
        foreach (bool sustain in new[] { false, true })
        {
            recorder.Enabled.Value = false;
            map.BeginChange(); map.Clear(); map.EndChange();
            divisor.ValidDivisors.Value = spacing == 4 ? BeatDivisorPresetCollection.COMMON : BeatDivisorPresetCollection.TRIPLETS;
            divisor.Value = spacing;
            yield return () => divisor.Value == spacing;
            double raw = 6000 + offset;
            clock.Seek(raw); yield return () => close(clock.CurrentTime, raw);
            recorder.Enabled.Value = true; yield return () => recorder.HasFocus;
            check(close(clock.CurrentTime, raw) && close(clock.CurrentTimeAccurate, raw), "enabling recorder preserves unsnapped viewport");
            revision57Key(Key.A, true); yield return () => map.HitObjects.Count == 1;
            var note = (ShredHitObject)map.HitObjects.Single();
            double snapped = composer.Grid.SnapTime(raw);
            check(close(note.StartTime, snapped) && note.HeadSnapDivisor == spacing, "recorder creation uses nearest active grid step");
            check(close(clock.CurrentTime, raw) && close(clock.CurrentTimeAccurate, raw), "creating snapped note does not seek viewport");
            began = DateTime.UtcNow;
            yield return () => (DateTime.UtcNow - began).TotalMilliseconds >= 120;
            check(close(clock.CurrentTime, raw) && close(clock.CurrentTimeAccurate, raw), "paused viewport stays unsnapped across frames: " + offset);
            yield return () => composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().Any(n => n.HitObject == note && n.NoteVisual != null);
            var recordedDrawable = composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().Single(n => n.HitObject == note);
            check(recordedDrawable.Alpha == 1 && recordedDrawable.NoteVisual.Alpha == 1, "actual snapped note stays visible before the first step");
            double next = composer.Grid.NextStep(snapped);
            if (sustain) revision57Tap(Key.Right);
            else revision57Key(Key.A, false);
            check(close(clock.CurrentTime, raw) && close(clock.CurrentTimeAccurate, next), $"first step animates from raw viewport to next snapped step (raw={raw}, before/after={clock.CurrentTime}, dest={clock.CurrentTimeAccurate}, expected={next}, LN={sustain})");
            var progressSamples = new List<double>();
            double previousPosition = raw;
            yield return () => {
                double current = clock.CurrentTime;
                check(current >= previousPosition - .01 && current <= next + .01,
                    "forward step progresses continuously towards its destination");
                previousPosition = current;
                progressSamples.Add(current);
                return close(current, next);
            };
            check(progressSamples.Count(t => t > raw && t < next - 1) >= 3, "forward snap has multiple intermediate animation frames");
            check(close(note.StartTime, snapped) && (sustain ? close(note.EndTime, next) : !note.IsLong), "short/LN data remains aligned throughout smooth scroll");
            if (sustain)
            {
                yield return () => composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().Any(n => n.HitObject == note && n.NoteVisual != null);
                var drawable = composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().Single(n => n.HitObject == note);
                check(drawable.Alpha == 1 && drawable.NoteVisual.Alpha == 1, "actual LN extension remains visible at endpoint");
                revision57Key(Key.A, false);
            }
            if (sustain) {
                yield return () => true;
                check(recordedDrawable.Alpha == 1 && recordedDrawable.NoteVisual.Alpha == 1, "LN remains visible when its key is released without a step");
            }
        }
        // Releasing one member must not erase its head while the other is held.
        foreach (double offset in new[] { -30d, 0, 30d })
        {
            recorder.Enabled.Value = false; map.BeginChange(); map.Clear(); map.EndChange();
            divisor.ValidDivisors.Value = BeatDivisorPresetCollection.COMMON; divisor.Value = 4;
            double raw = 6000 + offset;
            clock.Seek(raw); recorder.Enabled.Value = true; yield return () => recorder.HasFocus;
            revision57Key(Key.A, true); revision57Key(Key.S, true);
            yield return () => composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().Count() == 2;
            yield return () => true;
            var releasedHead = composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().Single(n => n.HitObject.Fret == 2);
            var glyph = (osu.Framework.Graphics.Drawable)typeof(global::osu.Game.Rulesets.Shred.UI.ShredNoteVisual)
                .GetField("head", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(releasedHead.NoteVisual)!;
            var screenBefore = glyph.ScreenSpaceDrawQuad;
            revision57Key(Key.S, false);
            began = DateTime.UtcNow;
            yield return () => (DateTime.UtcNow - began).TotalMilliseconds >= 100;
            check(close(clock.CurrentTime, raw) && map.HitObjects.Count == 2 && !releasedHead.HitObject.IsLong,
                "partial chord release keeps short note and viewport");
            check(releasedHead.Alpha == 1 && glyph.Alpha == 1 && glyph.ScreenSpaceDrawQuad.Equals(screenBefore),
                "released note retains its actual head and position without held-key feedback");
            revision57Tap(Key.Right);
            yield return () => close(clock.CurrentTime, clock.CurrentTimeAccurate);
            revision57Key(Key.A, false);
        }
        foreach (string advance in new[] { "key", "timer" })
        foreach (int spacing in new[] { 4, 6 })
        {
            recorder.Enabled.Value = false; map.BeginChange(); map.Clear(); map.EndChange();
            divisor.ValidDivisors.Value = spacing == 4 ? BeatDivisorPresetCollection.COMMON : BeatDivisorPresetCollection.TRIPLETS;
            divisor.Value = spacing; yield return () => divisor.Value == spacing;
            clock.Seek(6000); recorder.Enabled.Value = true; yield return () => recorder.HasFocus;
            revision57Key(Key.A, true); revision57Key(Key.S, true); revision57Key(Key.Z, true);
            revision57Key(Key.S, false);
            double[] ends = new double[4]; ends[0] = 6000;
            for (int step = 1; step <= 3; step++)
            {
                ends[step] = composer.Grid.NextStep(ends[step - 1]);
                if (advance == "key") revision57Tap(Key.Right);
                double target = ends[step];
                yield return () => map.HitObjects.Cast<ShredHitObject>().Count(n => n.IsLong && close(n.EndTime, target)) == 2;
                check(map.HitObjects.Count == 3 && map.HitObjects.Cast<ShredHitObject>().Single(n => n.Fret == 2).Duration == 0,
                    "each step extends both held rows and preserves released short note: " + advance);
            }
            revision57Key(Key.A, false); revision57Key(Key.Z, false);
            yield return () => close(clock.CurrentTime, ends[3]);
            for (int step = 3; step >= 1; step--)
            {
                history.RestoreState(-1);
                if (step == 1) check(map.HitObjects.Count == 0, "first step undo removes only its original chord: " + advance);
                else check(map.HitObjects.Count == 3 && map.HitObjects.Cast<ShredHitObject>().Count(n => n.IsLong && close(n.EndTime, ends[step - 1])) == 2,
                    "one undo restores exactly one preceding LN step: " + advance);
                check(close(clock.CurrentTimeAccurate, ends[step - 1]), "undo targets start of its individual step: " + advance);
            }
            for (int step = 1; step <= 3; step++)
            {
                history.RestoreState(1);
                check(map.HitObjects.Count == 3 && map.HitObjects.Cast<ShredHitObject>().Count(n => n.IsLong && close(n.EndTime, ends[step])) == 2,
                    "one redo restores exactly one LN step: " + advance);
                check(close(clock.CurrentTimeAccurate, ends[step]), "per-step redo restores its endpoint");
            }
        }
        // Wheel adjustments stay in one action across notches and direction
        // changes. A new fret or a hotkey starts a distinct recording action.
        void wheel(double delta)
        {
            new MousePositionAbsoluteInput { Position = composer.Grid.ToScreenSpace(composer.Grid.Receiver(0, 2)) }.Apply(pointerInput.CurrentState, pointerInput);
            new MouseScrollRelativeInput { Delta = new Vector2(0, (float)delta) }.Apply(pointerInput.CurrentState, pointerInput);
        }
        foreach (int spacing in new[] { 4, 6 })
        foreach (string boundary in new[] { "release", "key", "new fret", "undo" })
        {
            recorder.Enabled.Value = false; map.BeginChange(); map.Clear(); map.EndChange();
            divisor.ValidDivisors.Value = spacing == 4 ? BeatDivisorPresetCollection.COMMON : BeatDivisorPresetCollection.TRIPLETS;
            divisor.Value = spacing; yield return () => divisor.Value == spacing;
            clock.Seek(6000); recorder.Enabled.Value = true; yield return () => recorder.HasFocus;
            revision57Key(Key.A, true); revision57Key(Key.S, true); revision57Key(Key.Z, true);
            revision57Key(Key.S, false);
            double end = 6000;
            for (int step = 0; step < 3; step++)
            {
                end = composer.Grid.NextStep(end);
                wheel(-1); yield return () => true;
            }
            wheel(1); yield return () => true;
            wheel(-.5); yield return () => true;
            wheel(-.5); yield return () => true;
            check(map.HitObjects.Count == 3 && map.HitObjects.Cast<ShredHitObject>().Count(n => close(n.EndTime, end)) == 2
                && map.HitObjects.Cast<ShredHitObject>().Single(n => n.Fret == 2).Duration == 0,
                "wheel gesture handles several notches, reversal and fractional input: " + boundary);
            if (boundary == "key") revision57Tap(Key.Right);
            if (boundary == "new fret")
            {
                revision57Key(Key.D, true); wheel(-1); yield return () => true;
                wheel(-1); yield return () => true;
                revision57Key(Key.D, false);
            }
            if (boundary == "release")
            {
                revision57Key(Key.A, false); wheel(-1); yield return () => true;
                check(close(map.HitObjects.Cast<ShredHitObject>().Single(n => n.Row == 0 && n.Fret == 1).EndTime, end),
                    "partially released LN stops extending without closing the wheel gesture");
            }
            if (boundary == "undo")
            {
                // Z is also the lower-row fret; release it so Ctrl+Z has a
                // genuine key-down, while A keeps the wheel gesture open.
                revision57Key(Key.Z, false);
                revision57Key(Key.ControlLeft, true); revision57Tap(Key.Z); revision57Key(Key.ControlLeft, false);
                check(map.HitObjects.Count == 0 && close(clock.CurrentTimeAccurate, 6000), "keyboard Undo closes and undoes the active wheel gesture");
            }
            revision57Key(Key.A, false); revision57Key(Key.Z, false);
            if (boundary == "key" || boundary == "new fret")
            {
                history.RestoreState(-1);
                check(map.HitObjects.Count == 3 && map.HitObjects.Cast<ShredHitObject>().Count(n => close(n.EndTime, end)) == 2
                    && close(clock.CurrentTimeAccurate, end), "new action leaves preceding wheel gesture intact: " + boundary);
            }
            if (boundary != "undo") history.RestoreState(-1);
            check(map.HitObjects.Count == 0 && close(clock.CurrentTimeAccurate, 6000), "one undo removes the entire wheel gesture: " + boundary);
            history.RestoreState(1);
            double bottomEnd = boundary == "release" ? composer.Grid.NextStep(end) : end;
            check(map.HitObjects.Count == 3
                && close(map.HitObjects.Cast<ShredHitObject>().Single(n => n.Row == 0 && n.Fret == 1).EndTime, end)
                && close(map.HitObjects.Cast<ShredHitObject>().Single(n => n.Row == 1).EndTime, bottomEnd),
                "one redo restores all wheel adjustments together: " + boundary);
            check(close(clock.CurrentTimeAccurate, bottomEnd), "wheel gesture redo restores its final cursor");
            if (boundary == "key" || boundary == "new fret")
            {
                history.RestoreState(1);
                check(map.HitObjects.Count == (boundary == "key" ? 3 : 4), "next action redo remains separate: " + boundary);
                double nextEnd = composer.Grid.NextStep(end);
                if (boundary == "new fret") nextEnd = composer.Grid.NextStep(nextEnd);
                check(close(clock.CurrentTimeAccurate, nextEnd), "next redo restores its own endpoint: " + boundary);
            }
        }
        // A later note belongs to the step where it was authored, while an old
        // held LN continues across those same independent history entries.
        recorder.Enabled.Value = false; map.BeginChange(); map.Clear(); map.EndChange();
        divisor.ValidDivisors.Value = BeatDivisorPresetCollection.COMMON; divisor.Value = 4;
        clock.Seek(6000); recorder.Enabled.Value = true; yield return () => recorder.HasFocus;
        revision57Key(Key.A, true); revision57Tap(Key.Right);
        revision57Key(Key.S, true); revision57Tap(Key.Right);
        revision57Key(Key.A, false); revision57Key(Key.S, false);
        history.RestoreState(-1);
        check(map.HitObjects.Count == 1 && close(((ShredHitObject)map.HitObjects.Single()).EndTime, 6125),
            "undo removes newly added step member and shortens older LN together");
        history.RestoreState(-1); check(map.HitObjects.Count == 0, "earlier recorder step remains independently undoable");
        // Native mouse placement and group tail resizing must keep their entire
        // click-drag in one action, including when Step Recorder is enabled.
        double previousZoom = map.TimelineZoom;
        map.TimelineZoom = .4;
        foreach (int row in new[] { 0, 1 })
        foreach (bool placing in new[] { true, false })
        {
            recorder.Enabled.Value = false; map.BeginChange(); map.Clear();
            if (!placing)
            {
                map.Add(new ShredHitObject { Row = row, Fret = 2, StartTime = 4000, Duration = 250 });
                map.Add(new ShredHitObject { Row = 1 - row, Fret = 4, StartTime = 4000, Duration = 250 });
            }
            map.EndChange(); clock.Seek(4000);
            if (placing)
                composer.ChildrenOfType<HitObjectCompositionToolButton>()
                    .Single(b => b.Tool is ShredCompositionTool t && t.Articulation == ShredPracticeArticulation.Pick).Select();
            else
            {
                composer.SetSelectTool();
                map.SelectedHitObjects.AddRange(map.HitObjects);
            }
            recorder.Enabled.Value = true; yield return () => recorder.HasFocus;
            yield return () => true;
            int column = row * 6 + 2;
            double grab = placing ? 4125 : 4210;
            void move(double time) => new MousePositionAbsoluteInput { Position = composer.Grid.ToScreenSpace(composer.Grid.PositionAt(column, time)) }.Apply(pointerInput.CurrentState, pointerInput);
            move(grab); yield return () => true;
            if (!placing) check(composer.Grid.EndHandleContains(map.HitObjects.Cast<ShredHitObject>().Single(n => n.Row == row),
                composer.Grid.ToScreenSpace(composer.Grid.PositionAt(column, grab))), "mouse resize fixture targets actual tail handle");
            new MouseButtonInput(MouseButton.Left, true).Apply(pointerInput.CurrentState, pointerInput); yield return () => true;
            foreach (double movement in new[] { 125d, 250d, 125d, 375d })
            {
                move(grab + movement); yield return () => true;
            }
            new MouseButtonInput(MouseButton.Left, false).Apply(pointerInput.CurrentState, pointerInput); yield return () => true;
            double expectedEnd = placing ? 4500 : 4625;
            check(map.HitObjects.Count == (placing ? 1 : 2) && map.HitObjects.Cast<ShredHitObject>().All(n => close(n.EndTime, expectedEnd)),
                "multiple click-drag extensions reach final length: " + placing);
            history.RestoreState(-1);
            check(placing ? map.HitObjects.Count == 0 : map.HitObjects.Cast<ShredHitObject>().All(n => close(n.EndTime, 4250)),
                "single undo restores whole click-drag: " + placing);
            history.RestoreState(1);
            check(map.HitObjects.Count == (placing ? 1 : 2) && map.HitObjects.Cast<ShredHitObject>().All(n => close(n.EndTime, expectedEnd)),
                "single redo restores whole click-drag: " + placing);
            check(close(clock.CurrentTimeAccurate, 4000), "click-drag history never seeks with recorder enabled");
        }
        recorder.Enabled.Value = false; map.TimelineZoom = previousZoom;
        composer.ChildrenOfType<HitObjectCompositionToolButton>()
            .Single(b => b.Tool is ShredCompositionTool t && t.Articulation == ShredPracticeArticulation.Pick).Select();
        foreach (bool sustain in new[] { false, true })
        foreach (string navigation in new[] { "none", "arrows", "wheel", "timeline" })
        {
            recorder.Enabled.Value = false;
            map.BeginChange(); map.Clear(); map.EndChange();
            divisor.ValidDivisors.Value = BeatDivisorPresetCollection.COMMON; divisor.Value = 4;
            clock.Seek(4000); yield return () => close(clock.CurrentTime, 4000);
            recorder.Enabled.Value = true; yield return () => recorder.HasFocus;
            revision57Key(Key.A, true);
            if (sustain) { revision57Tap(Key.Right); revision57Tap(Key.Right); }
            revision57Key(Key.A, false);
            double end = sustain ? 4250 : 4125;
            yield return () => close(clock.CurrentTime, end);
            if (navigation == "arrows")
            {
                // Returning to the exact same position must not re-enable undo seeking.
                revision57Tap(Key.Right); revision57Tap(Key.Left);
                yield return () => close(clock.CurrentTime, end);
            }
            if (navigation == "wheel")
            {
                new MousePositionAbsoluteInput { Position = composer.Grid.ToScreenSpace(composer.Grid.Receiver(0, 2)) }.Apply(pointerInput.CurrentState, pointerInput);
                new MouseScrollRelativeInput { Delta = new Vector2(0, -1) }.Apply(pointerInput.CurrentState, pointerInput);
                yield return () => true;
                yield return () => close(clock.CurrentTime, clock.CurrentTimeAccurate);
            }
            if (navigation == "timeline") { clock.Seek(6000); yield return () => true; }
            double beforeUndo = clock.CurrentTime;
            double destination = clock.CurrentTimeAccurate;
            // Keyboard Undo and the native/menu history path share this policy.
            if (sustain)
            {
                revision57Key(Key.ControlLeft, true); revision57Tap(Key.Z); revision57Key(Key.ControlLeft, false);
            }
            else history.RestoreState(-1);
            double undoStart = sustain ? 4125 : 4000;
            check(sustain ? map.HitObjects.Count == 1 && close(((ShredHitObject)map.HitObjects.Single()).EndTime, 4125)
                : map.HitObjects.Count == 0, "recorder undo restores preceding step: " + navigation);
            if (navigation == "none")
            {
                check(close(clock.CurrentTime, beforeUndo) && close(clock.CurrentTimeAccurate, undoStart), "recorder undo starts a smooth return without jumping");
                yield return () => close(clock.CurrentTime, undoStart);
            }
            else
                check(close(clock.CurrentTime, beforeUndo) && close(clock.CurrentTimeAccurate, destination), "navigation disables recorder undo return: " + navigation);
            double beforeRedo = clock.CurrentTime;
            if (sustain)
            {
                revision57Key(Key.ControlLeft, true); revision57Tap(Key.Y); revision57Key(Key.ControlLeft, false);
            }
            else history.RestoreState(1);
            check(close(clock.CurrentTimeAccurate, navigation == "none" ? end : destination), "recorder redo seeks only before navigation");
            check(close(clock.CurrentTime, beforeRedo), "recorder redo never jumps its visual clock");
            if (navigation == "none")
            {
                began = DateTime.UtcNow; bool intermediate = false;
                yield return () => {
                    intermediate |= clock.CurrentTime > undoStart + .01 && clock.CurrentTime < end - .01;
                    return close(clock.CurrentTime, end) || (DateTime.UtcNow - began).TotalSeconds > 2;
                };
                check(intermediate && close(clock.CurrentTime, end), "recorder redo animates through intermediate positions");
            }
        }
        // Consecutive undos must retain their provenance during an unfinished tween.
        recorder.Enabled.Value = false; map.BeginChange(); map.Clear(); map.EndChange();
        clock.Seek(4000); recorder.Enabled.Value = true; yield return () => recorder.HasFocus;
        revision57Tap(Key.A); revision57Tap(Key.S);
        yield return () => close(clock.CurrentTime, 4250);
        history.RestoreState(-1); history.RestoreState(-1);
        check(map.HitObjects.Count == 0 && close(clock.CurrentTimeAccurate, 4000) && close(clock.CurrentTime, 4250), "consecutive recorder undos stay smooth and are not navigation");
        yield return () => close(clock.CurrentTime, 4000);
        history.RestoreState(1); history.RestoreState(1);
        check(map.HitObjects.Count == 2 && close(clock.CurrentTimeAccurate, 4250) && close(clock.CurrentTime, 4000),
            "consecutive redos retain their provenance while the first animation is unfinished");
        history.RestoreState(-1); history.RestoreState(1);
        check(close(clock.CurrentTimeAccurate, 4250) && close(clock.CurrentTime, 4000), "alternating undo/redo remains smooth without invalidating recorder history");
        history.RestoreState(-1); history.RestoreState(-1);
        yield return () => close(clock.CurrentTime, 4000);
        revision57Tap(Key.A); yield return () => close(clock.CurrentTime, 4125);
        clock.Seek(6000); yield return () => true;
        revision57Tap(Key.S); yield return () => close(clock.CurrentTime, 6125);
        history.RestoreState(-1); check(close(clock.CurrentTimeAccurate, 6000), "new recorder gesture after navigation can return");
        history.RestoreState(-1); check(close(clock.CurrentTimeAccurate, 6000), "new gesture does not re-enable older pre-navigation return");
        yield return () => close(clock.CurrentTime, 6000);
        recorder.Enabled.Value = false; map.BeginChange(); map.Clear();
        map.Add(new ShredHitObject { StartTime = 4050, Fret = 2 }); map.EndChange(); clock.Seek(4000);
        yield return () => composer.Grid.AllHitObjects.OfType<DrawableShredEditorNote>().Any(n => n.HitObject.StartTime == 4050);
        composer.ChildrenOfType<HitObjectCompositionToolButton>()
            .Single(b => b.Tool is ShredCompositionTool t && t.Articulation == ShredPracticeArticulation.Pick).Select();
        yield return () => true;
        check(composer.BlueprintContainer.SelectionBlueprints.Children.OfType<ShredSelectionBlueprint>()
            .Any(b => b.HitObject.StartTime == 4050 && b.DrawableObject != null && b.IsPresent), "right-click fixture has visible blueprint");
        new MousePositionAbsoluteInput { Position = composer.Grid.ToScreenSpace(composer.Grid.PositionAt(2, 4050)) }.Apply(pointerInput.CurrentState, pointerInput);
        yield return () => true;
        check(composer.BlueprintContainer.SelectionBlueprints.Children.OfType<ShredSelectionBlueprint>().Any(b => b.IsHovered), "right-click fixture is hovered");
        new MouseButtonInput(MouseButton.Right, true).Apply(pointerInput.CurrentState, pointerInput);
        new MouseButtonInput(MouseButton.Right, false).Apply(pointerInput.CurrentState, pointerInput);
        began = DateTime.UtcNow;
        yield return () => map.HitObjects.Count == 0 || (DateTime.UtcNow - began).TotalSeconds > 2;
        check(map.HitObjects.Count == 0, "right-click deletes actual note");
        history.RestoreState(-1);
        check(map.HitObjects.Count == 1 && close(clock.CurrentTimeAccurate, 4000), "actual right-click deletion undo never returns to note");
        history.RestoreState(1);
        check(map.HitObjects.Count == 0 && close(clock.CurrentTimeAccurate, 4000), "actual right-click deletion redo never moves the grid");
        foreach (string navigation in new[] { "arrows", "wheel", "timeline" })
        {
            recorder.Enabled.Value = false; map.BeginChange(); map.Clear(); map.EndChange();
            clock.Seek(4000); recorder.Enabled.Value = true; yield return () => recorder.HasFocus;
            revision57Tap(Key.A); yield return () => close(clock.CurrentTime, 4125);
            history.RestoreState(-1); yield return () => close(clock.CurrentTime, 4000);
            if (navigation == "arrows") { revision57Tap(Key.Right); revision57Tap(Key.Left); }
            if (navigation == "wheel") wheel(-1);
            if (navigation == "timeline") clock.Seek(6000);
            yield return () => close(clock.CurrentTime, clock.CurrentTimeAccurate);
            double navigated = clock.CurrentTimeAccurate;
            // Test the second native redo shortcut too.
            revision57Key(Key.ControlLeft, true); revision57Key(Key.ShiftLeft, true); revision57Tap(Key.Z);
            revision57Key(Key.ShiftLeft, false); revision57Key(Key.ControlLeft, false);
            check(map.HitObjects.Count == 1 && close(clock.CurrentTimeAccurate, navigated),
                "navigation between Undo and Redo suppresses return even after navigating back: " + navigation);
        }
        recorder.Enabled.Value = false;
        foreach (var step in tailZone72(editor)) yield return step;
        check((bool)typeof(Editor).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(editor, null)!, "visual test fixture saves");
        editor.Exit(); yield return () => ScreenStack.CurrentScreen is MainMenu;
    }
}
