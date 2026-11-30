using System.Reflection;
using osu.Framework.Allocation;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Database;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Shred;
using osu.Game.Rulesets.Shred.Mods;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Rulesets.Shred.Objects.Drawables;
using osu.Game.Rulesets.Shred.Replays;
using osu.Game.Rulesets.Shred.UI;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Play;

internal partial class Revision54EditorRateChecks
{
    private IEnumerator<Func<bool>> runRevision81SharedOpenReplaySteps()
    {
        yield return () => ScreenStack?.CurrentScreen is MainMenu;
        Task import = BeatmapManager.Import(new[] { new ImportTask(File.OpenRead(createFixture()), "v81-shared-open.osz") });
        yield return () => import.IsCompleted;
        import.GetAwaiter().GetResult();
        var info = BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v54-shred");
        yield return () => (info = BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v54-shred"))?.Ruleset.ShortName == "shred";
        Beatmap.Value = BeatmapManager.GetWorkingBeatmap(info, refetch: true);
        Ruleset.Value = info.Ruleset;
        ScreenStack.Push(new EditorLoader());
        yield return () => ScreenStack.CurrentScreen is Editor e && e.ReadyForUse;
        var editor = (Editor)ScreenStack.CurrentScreen;
        var map = editor.Dependencies.Get<EditorBeatmap>();
        editor.Dependencies.Get<EditorClock>().Stop();
        map.BeginChange(); map.Clear();
        foreach (int row in new[] { 0, 1 })
        {
            map.Add(new ShredHitObject { StartTime = 1000, Row = row, Fret = 0 });
            double duration = 1000;
            if (row == 1) duration = 1600;
            map.Add(new ShredHitObject { StartTime = 1400, Row = row, Fret = 0, Duration = duration });
            map.Add(new ShredHitObject { StartTime = 6000, Row = row, Fret = 0, Duration = 1000 });
            map.Add(new ShredHitObject { StartTime = 9000, Row = row, Fret = 0 });
            map.Add(new ShredHitObject { StartTime = 11000, Row = row, Fret = 0, Duration = 1200 });
        }
        map.EndChange();
        check((bool)typeof(Editor).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(editor, null)!, "shared-hold replay fixture saves through the actual editor");
        editor.Exit();
        yield return () => ScreenStack.CurrentScreen is MainMenu;

        var autoplay = new ShredModAutoplay();
        Beatmap.Value = BeatmapManager.GetWorkingBeatmap(info, refetch: true);
        Ruleset.Value = info.Ruleset;
        SelectedMods.Value = new Mod[] { autoplay };
        ScreenStack.Push(new PlayerLoader(() => new ReplayPlayer((beatmap, mods) =>
        {
            var score = autoplay.CreateScoreFromReplayData(beatmap, mods);
            score.Replay.Frames.Clear();
            void frame(double time, params int[] keys)
                => score.Replay.Frames.Add(new ShredReplayFrame { Time = time, Actions = keys.Select(k => (ShredAction)k).ToList() });
            frame(0);
            frame(1000, 105, 114);
            frame(1400, 105);
            frame(1800, 105, 115);
            frame(1810, 115);
            frame(2500, 115, 107);
            frame(2510, 107);
            frame(3100);
            frame(6000, 105, 114);
            frame(6400, 105);
            frame(7100);
            frame(8000);
            frame(9000, 105, 114);
            frame(9400);
            frame(9700, 105, 114);
            frame(11000, 105);
            frame(12500);
            frame(13000);
            return score;
        }, new PlayerConfiguration { ShowResults = false })));
        yield return () => ScreenStack.CurrentScreen is ReplayPlayer p && p.IsLoaded;
        var replay = (ReplayPlayer)ScreenStack.CurrentScreen;
        var field = replay.ChildrenOfType<ShredPlayfield>().Single();
        var clock = replay.ChildrenOfType<GameplayClockContainer>().Single();
        var ruleset = replay.ChildrenOfType<DrawableShredRuleset>().Single();
        yield return () => !clock.IsPaused.Value;
        clock.Stop();
        DrawableShredHitObject[] at(double time) => field.AllHitObjects.OfType<DrawableShredHitObject>()
            .Where(n => n.HitObject.StartTime == time).OrderBy(n => n.HitObject.Row).ToArray();

        clock.Seek(3300);
        yield return () => close(field.Clock.CurrentTime, 3300) && !ruleset.FrameStableClock.IsCatchingUp.Value;
        check(at(1400).Length == 2 && at(1400).All(n => n.Judged && n.Result.Type == HitResult.Great),
            "real replay completes both shared tails, including the opposite-row handoff after the first tail");
        clock.Seek(2000);
        yield return () => close(field.Clock.CurrentTime, 2000) && !ruleset.FrameStableClock.IsCatchingUp.Value;
        check(at(1400).All(n => n.HeadHit && n.IsHolding && n.HasSharedOpenSustain),
            "rewinding from after both tails into the LNs restores both shared holds from their head judgements");
        clock.Seek(2600);
        yield return () => close(field.Clock.CurrentTime, 2600) && !ruleset.FrameStableClock.IsCatchingUp.Value;
        check(at(1400)[0].Judged && at(1400)[0].Result.Type == HitResult.Great && at(1400)[1].IsHolding,
            "forward navigation preserves the surviving shared LN after the shorter tail");
        clock.Seek(1300);
        yield return () => close(field.Clock.CurrentTime, 1300) && !ruleset.FrameStableClock.IsCatchingUp.Value;
        check(at(1400).All(n => !n.HeadJudged && !n.HasSharedOpenSustain),
            "rewinding before the shared heads removes their effective holding permission");
        clock.Seek(2000);
        yield return () => close(field.Clock.CurrentTime, 2000) && !ruleset.FrameStableClock.IsCatchingUp.Value;
        check(at(1400).All(n => n.HeadHit && n.IsHolding && n.HasSharedOpenSustain),
            "replaying the valid release recreates shared head provenance after rewind");
        clock.Seek(6100);
        yield return () => close(field.Clock.CurrentTime, 6100) && !ruleset.FrameStableClock.IsCatchingUp.Value;
        check(at(6000).All(n => n.IsHolding && !n.HasSharedOpenSustain),
            "later ordinary paired Open LN heads have no inherited shared permission");
        clock.Seek(6500);
        yield return () => close(field.Clock.CurrentTime, 6500) && !ruleset.FrameStableClock.IsCatchingUp.Value;
        check(at(6000)[0].IsHolding && at(6000)[1].Judged && at(6000)[1].Result.Type == HitResult.Miss,
            "ordinary paired replay holds still lose their own row when its last pick is released");
        clock.Seek(6100);
        yield return () => close(field.Clock.CurrentTime, 6100) && !ruleset.FrameStableClock.IsCatchingUp.Value;
        check(at(6000).All(n => n.IsHolding && !n.HasSharedOpenSustain),
            "undoing an ordinary tail does not turn its head into a shared sustain");

        // The same keys can be held again after the original gesture ended.
        // Matching their mask alone must not revive an old paid strum on seek.
        clock.Seek(11400);
        yield return () => close(field.Clock.CurrentTime, 11400) && !ruleset.FrameStableClock.IsCatchingUp.Value;
        check(at(9000).All(n => n.HeadHit) && at(11000).All(n => n.HeadJudged && !n.HeadHit && !n.HasSharedOpenSustain),
            "a full release followed by empty re-presses does not grant a later paired LN return during normal replay");
        clock.Seek(10000);
        yield return () => close(field.Clock.CurrentTime, 10000) && !ruleset.FrameStableClock.IsCatchingUp.Value;
        check(at(9000).All(n => n.HeadHit) && at(11000).All(n => !n.HeadJudged && !n.HasSharedOpenSustain),
            "seek after the empty re-presses retains the old successful seed without pre-judging the new LNs");
        clock.Seek(11400);
        yield return () => close(field.Clock.CurrentTime, 11400) && !ruleset.FrameStableClock.IsCatchingUp.Value;
        check(at(11000).All(n => n.HeadJudged && !n.HeadHit && !n.HasSharedOpenSustain),
            "seek cannot revive a stale strum merely because the same pick keys are held again");
        replay.Exit();
        yield return () => ScreenStack.CurrentScreen is MainMenu;
    }
}
