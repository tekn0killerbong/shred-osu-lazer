using System.Reflection;
using System.IO.Compression;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Database;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Shred;
using osu.Game.Rulesets.Shred.Input;
using osu.Game.Rulesets.Shred.Mods;
using osu.Game.Rulesets.Shred.Objects.Drawables;
using osu.Game.Rulesets.Shred.Replays;
using osu.Game.Rulesets.Shred.UI;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.GameplayTest;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Play;

internal partial class Revision54EditorRateChecks
{
	private readonly List<string> lifecycleFailures = new();
	private void lifecycleCheck(bool condition, string label)
	{
		if (condition) check(true, label);
		else { lifecycleFailures.Add(label); Console.WriteLine("FAIL " + label); }
	}
	private static T fieldValue<T>(object owner, string name)
		=> (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;
	private static IEnumerable<Drawable> flashes(ShredPlayfield field)
		=> fieldValue<Container>(field, "effects").Children.Where(d => d is not ShredWhamGrind);
	private string createLifecycleFixture()
	{
		string archive = createFixture();
		using var zip = ZipFile.Open(archive, ZipArchiveMode.Update);
		var entry = zip.GetEntry("shred.osu")!;
		string text;
		using (var reader = new StreamReader(entry.Open())) text = reader.ReadToEnd();
		int dataStart = text.IndexOf("[RulesetData]", StringComparison.Ordinal);
		string objects = text[..dataStart].Replace("64,192,19000,", "21,192,19000,") + "149,192,30000,1,0,0:0:0:0:\n362,192,30000,1,0,0:0:0:0:\n";
		string data = text[dataStart..];
		foreach (var change in new[] { (0, 0, 500), (6, 1, 0), (10, 0, 1000), (17, 4, 1000), (23, 0, 1000) })
			data = data.Replace($"\n{change.Item1},0,0\n", $"\n{change.Item1},{change.Item2},{change.Item3}\n");
		entry.Delete();
		using var writer = new StreamWriter(zip.CreateEntry("shred.osu").Open());
		writer.Write(objects + data + "50,0,0\n51,0,0\n");
		return archive;
	}

	private IEnumerator<Func<bool>> runRevision71Steps()
	{
		yield return () => ScreenStack?.CurrentScreen is MainMenu;
		Task import = BeatmapManager.Import(new[] { new ImportTask(File.OpenRead(createLifecycleFixture()), "v71.osz") });
		yield return () => import.IsCompleted;
		import.GetAwaiter().GetResult();
		DateTime importDeadline = DateTime.UtcNow.AddSeconds(10);
		var info = BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v54-shred");
		yield return () =>
		{
			if (DateTime.UtcNow > importDeadline) throw new Exception("Lifecycle fixture import failed");
			return (info = BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v54-shred"))?.Ruleset.ShortName == "shred";
		};
		Beatmap.Value = BeatmapManager.GetWorkingBeatmap(info, refetch: true);
		Ruleset.Value = info.Ruleset;
		ScreenStack.Push(new EditorLoader());
		yield return () => ScreenStack.CurrentScreen is Editor e && e.ReadyForUse;
		var editor = (Editor)ScreenStack.CurrentScreen;
		var editorClock = editor.Dependencies.Get<EditorClock>();
		editorClock.Stop();
		editorClock.Seek(25250);
		yield return () => true;
		editor.TestGameplay();
		yield return () => ScreenStack.CurrentScreen is EditorPlayer p && p.IsLoaded;
		var player = (EditorPlayer)ScreenStack.CurrentScreen;
		var field = player.ChildrenOfType<ShredPlayfield>().Single();
		yield return () => field.IsLoaded;
		var clock = player.ChildrenOfType<GameplayClockContainer>().Single();
		yield return () => !clock.IsPaused.Value;
		clock.Stop();
		lifecycleCheck(!flashes(field).Any(), "mid-map Test does not play historical hit animations");
		for (int repeat = 0; repeat < 3; repeat++)
		{
			foreach (var note in field.AllHitObjects)
			{
				note.RefreshStateTransforms();
				foreach (var head in note.NestedHitObjects) head.RefreshStateTransforms();
			}
			lifecycleCheck(!flashes(field).Any(), "skin state refresh does not emit previous judgements " + repeat);
		}
		player.Exit();
		yield return () => ScreenStack.CurrentScreen == editor;
		editor.Exit();
		yield return () => ScreenStack.CurrentScreen is MainMenu;

		var autoplay = new ShredModAutoplay();
		Beatmap.Value = BeatmapManager.GetWorkingBeatmap(info, refetch: true);
		Ruleset.Value = info.Ruleset;
		SelectedMods.Value = new Mod[] { autoplay };
		ScreenStack.Push(new PlayerLoader(() => new ReplayPlayer((map, mods) => autoplay.CreateScoreFromReplayData(map, mods),
			new PlayerConfiguration { ShowResults = false })));
		yield return () => ScreenStack.CurrentScreen is ReplayPlayer p && p.IsLoaded;
		var replay = (ReplayPlayer)ScreenStack.CurrentScreen;
		field = replay.ChildrenOfType<ShredPlayfield>().Single();
		var ruleset = replay.ChildrenOfType<DrawableShredRuleset>().Single();
		int reversedJudgements = 0;
		ruleset.NewResult += _ => { if (((IGameplayClock)field.Clock).IsRewinding) reversedJudgements++; };
		clock = replay.ChildrenOfType<GameplayClockContainer>().Single();
		yield return () => !clock.IsPaused.Value;
		clock.Stop();
		// Real replay frames are consumed through lazer's frame-stable input loop,
		// including navigation while paused and backwards across press/release edges.
		foreach (double target in new[] { 30500d, 10500, 20500, 5500, 15500, 3500 })
		{
			clock.Seek(target);
			yield return () => Math.Abs(field.Clock.CurrentTime - target) < .01;
			var strings = fieldValue<ShredStringState[]>(field, "strings");
			lifecycleCheck(strings.All(s => s.FretMask == 0 && s.PickMask == 0), "replay has no held keys between notes at " + target);
			lifecycleCheck(!flashes(field).Any(d => d.IsAlive && d.Alpha > 0), "no accumulated effects at seek destination " + target);
			var lights = fieldValue<Drawable[,]>(field, "stageLights");
			lifecycleCheck(lights.Cast<Drawable>().All(l => l.Alpha == 0), "receptor lights agree with released replay keys at " + target);
			foreach (var note in field.AllHitObjects) note.RefreshStateTransforms();
			lifecycleCheck(!flashes(field).Any(d => d.IsAlive && d.Alpha > 0), "skin refresh after seek creates no flash at " + target);
		}
		foreach (double target in new[] { 12250d, 19500, 12250, 19500, 13500, 2250, 500 })
		{
			clock.Seek(target);
			yield return () => Math.Abs(field.Clock.CurrentTime - target) < .01;
			var frame = ((ShredFramedReplayInputHandler)ruleset.ChildrenOfType<ShredInputManager>().Single().ReplayInputHandler).CurrentFrame;
			var expected = frame?.Actions.ToHashSet() ?? new();
			var strings = fieldValue<ShredStringState[]>(field, "strings");
			for (int row = 0; row < 2; row++)
			for (int action = 0; action < 9; action++)
			{
				bool held = action < 5 ? strings[row].IsFretHeld(action) : strings[row].IsPickHeld(action - 5);
				lifecycleCheck(held == expected.Contains((ShredAction)(100 + row * 9 + action)), $"held state matches replay at {target}, row={row}, key={action}");
			}
			lifecycleCheck(fieldValue<bool>(field, "whamHeld") == expected.Contains(ShredAction.Wham), "wham state matches replay at " + target);
			var heldNote = field.AllHitObjects.OfType<DrawableShredHitObject>().FirstOrDefault(n => n.HitObject.StartTime < target && n.HitObject.EndTime > target);
			if (heldNote != null) lifecycleCheck(heldNote.IsHolding, "seek inside LN/wham restores its uncompleted sustain at " + target);
		}
		lifecycleCheck(reversedJudgements == 0, "backward input edges never create new judgements");
		foreach (double rate in new[] { .5, 1, 2 })
		{
			clock.Seek(9500);
			yield return () => Math.Abs(field.Clock.CurrentTime - 9500) < .01;
			var speed = new BindableDouble(rate);
			clock.AdjustmentsFromMods.AddAdjustment(AdjustableProperty.Tempo, speed);
			clock.Start();
			yield return () => field.Clock.CurrentTime >= 10025;
			clock.Stop();
			var played = field.AllHitObjects.OfType<DrawableShredHitObject>().Single(n => n.HitObject.StartTime == 10000);
			lifecycleCheck(played.HeadHit, "autoplay still hits the next note after backward navigation");
			lifecycleCheck(flashes(field).Any(d => d.IsAlive), "new hits still produce their normal animation");
			int before = flashes(field).Count();
			foreach (var note in field.AllHitObjects)
			{
				note.RefreshStateTransforms();
				foreach (var head in note.NestedHitObjects) head.RefreshStateTransforms();
			}
			lifecycleCheck(flashes(field).Count() == before, "skin refresh during a hit does not duplicate its effect at rate " + rate);
			clock.AdjustmentsFromMods.RemoveAdjustment(AdjustableProperty.Tempo, speed);
		}
		clock.Seek(30750);
		yield return () => Math.Abs(field.Clock.CurrentTime - 30750) < .01;
		lifecycleCheck(field.AllHitObjects.OfType<DrawableShredHitObject>().Where(n => n.HitObject.StartTime == 30000).All(n => n.HeadHit), "paused forward seek reconstructs complete chords on both rows");
		clock.Start();
		yield return () => field.Clock.CurrentTime >= 31025;
		clock.Seek(12250);
		yield return () => field.Clock.CurrentTime < 15000 && !ruleset.FrameStableClock.IsCatchingUp.Value;
		clock.Stop();
		lifecycleCheck(reversedJudgements == 0, "seeking backwards during playback never judges reversed press/release edges");
		clock.Seek(13500);
		yield return () => Math.Abs(field.Clock.CurrentTime - 13500) < .01;
		clock.Seek(12250);
		yield return () => Math.Abs(field.Clock.CurrentTime - 12250) < .01;
		var sustain = field.AllHitObjects.OfType<DrawableShredHitObject>().Single(n => n.HitObject.StartTime == 12000);
		sustain.Release();
		double missEnd = sustain.LifetimeEnd;
		clock.Seek(12350);
		yield return () => Math.Abs(field.Clock.CurrentTime - 12350) < .01;
		sustain.RefreshStateTransforms();
		lifecycleCheck(close(sustain.LifetimeEnd, missEnd), "skin refresh does not move an early-missed LN's fade time");
		field.ShowWrongFret(0, 2);
		field.ShowWhamError();
		lifecycleCheck(flashes(field).Count() == 2 && flashes(field).All(d => close(d.LifetimeStart, 12350)), "miss effects have a real start time");
		clock.Seek(500);
		yield return () => Math.Abs(field.Clock.CurrentTime - 500) < .01;
		lifecycleCheck(!flashes(field).Any(), "rewinding discards all old hit and miss effects");
		lifecycleCheck(fieldValue<bool[,]>(field, "shaking").Cast<bool>().All(v => !v), "rewinding discards old receptor shakes");
		replay.Exit();
		yield return () => ScreenStack.CurrentScreen is MainMenu;
		if (lifecycleFailures.Count > 0) throw new Exception(string.Join("\n", lifecycleFailures));
	}
}
