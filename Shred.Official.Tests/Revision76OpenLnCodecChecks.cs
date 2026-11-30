using System.Globalization;
using System.Text;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.IO;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Shred;
using osu.Game.Rulesets.Shred.Beatmaps;
using osu.Game.Rulesets.Shred.Compatibility;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Screens.Edit;
using Decoder = osu.Game.Beatmaps.Formats.Decoder;

internal static class Revision76OpenLnCodecChecks
{
	public static void Run()
	{
		int checks = 0;
		void check(bool condition, string label)
		{
			if (!condition) throw new Exception("Open LN codec: " + label);
			checks++;
			Console.WriteLine("PASS " + label);
		}

		var ruleset = new ShredRuleset();
		using var store = new Store(ruleset.RulesetInfo);
		Decoder.RegisterDependencies(store);
		var source = new Beatmap<ShredHitObject>();
		source.BeatmapInfo.Ruleset = ruleset.RulesetInfo;
		source.BeatmapInfo.DifficultyName = "Open LN codec";
		source.Metadata.AudioFile = "song.ogg";
		source.Difficulty.CircleSize = 12;
		source.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
		foreach (int row in new[] { 0, 1 })
		foreach (var articulation in new[] { ShredPracticeArticulation.Pick, ShredPracticeArticulation.HammerPull })
		{
			source.HitObjects.Add(new ShredHitObject
			{
				Row = row, Fret = 0, StartTime = 1000.125 + source.HitObjects.Count * 1500,
				Duration = 625.375, Articulation = articulation,
				HeadSnapDivisor = 12, TailSnapDivisor = 8,
				Samples = new List<HitSampleInfo>
				{
					new ConvertHitObjectParser.FileHitSampleInfo("open-custom.wav", 43),
					new HitSampleInfo(HitSampleInfo.HIT_FINISH, HitSampleInfo.BANK_SOFT, volume: 0)
				}
			});
		}
		source.HitObjects.Add(new ShredHitObject { Row = 1, Fret = 0, StartTime = 7500, HeadSnapDivisor = 4 });
		source.HitObjects.Add(new ShredHitObject { Row = 0, Fret = 3, StartTime = 8000.25, Duration = 333.125,
			HeadSnapDivisor = 6, TailSnapDivisor = 12 });
		source.HitObjects.Add(new ShredHitObject { Row = 0, Fret = 0, StartTime = 9000.5, Duration = 875.25,
			Articulation = ShredPracticeArticulation.Wham, HeadSnapDivisor = 8, TailSnapDivisor = 12 });
		string original = fingerprint(source);

		var decodedNative = ShredNativeFormat.Decode(ShredNativeFormat.Encode(source));
		check(fingerprint(decodedNative) == original, "native encoding preserves both rows' Open LN, fractional endpoints, articulation, snaps and samples");
		check(decodedNative.HitObjects.Cast<ShredHitObject>().Count(n => n.IsOpenLong) == 4,
			"Open LN remain distinct from short Open notes, fretted LN and whams");
		var playable = ruleset.CreateBeatmapConverter(decodedNative).Convert();
		check(fingerprint(playable) == original, "playable conversion keeps exact Open LN geometry");
		foreach (ShredHitObject note in playable.HitObjects)
		{
			note.ApplyDefaults(playable.ControlPointInfo, playable.Difficulty);
			check(note.NestedHitObjects.OfType<ShredHoldHead>().Count() == (note.IsLong ? 1 : 0),
				"onset judgement follows duration rather than Open/wham identity at " + note.StartTime);
		}

		// The legacy ruleset extension is still used by the development client.
		// This used to reject Open LN even though the native codec accepted them.
		using (var writer = new StringWriter(CultureInfo.InvariantCulture))
		{
			ruleset.EncodeRulesetData(writer, source);
			var extensionMap = new Beatmap();
			extensionMap.Difficulty.CircleSize = 12;
			HitObject[] carrierObjects = source.HitObjects.Select(n => (HitObject)ShredCarrierNote.From(n)).ToArray();
			ruleset.DecodeRulesetData(extensionMap, carrierObjects,
				writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToArray());
			check(fingerprint(extensionMap) == original, "development-client ruleset data roundtrip accepts Open LN without losing data");
		}

		// Use the same editor snapshots and legacy encoder as official save,
		// undo and redo, then export the restored data through native encoding.
		using var editor = new EditorBeatmap(playable);
		using var history = new BeatmapEditorChangeHandler(editor);
		_ = history.CurrentStateHash;
		string before = fingerprint(editor);
		var resized = editor.HitObjects.Cast<ShredHitObject>().First(n => n.IsOpenLong);
		editor.BeginChange();
		resized.Duration = 812.625;
		resized.TailSnapDivisor = 16;
		editor.Update(resized);
		editor.EndChange();
		string afterResize = fingerprint(editor);
		check(before != afterResize, "editing an Open LN updates its encoded duration and tail snap");
		history.RestoreState(-1);
		check(fingerprint(editor) == before, "official undo restores the original Open LN endpoints and samples");
		history.RestoreState(1);
		check(fingerprint(editor) == afterResize, "official redo restores the resized Open LN");

		resized = editor.HitObjects.Cast<ShredHitObject>().First(n => n.IsOpenLong);
		editor.BeginChange();
		resized.Duration = 0;
		editor.Update(resized);
		editor.EndChange();
		check(!resized.IsLong && resized.IsOpen, "shortening an Open LN to its head produces a short Open note");
		history.RestoreState(-1);
		check(fingerprint(editor) == afterResize, "undo recreates an Open LN from a short Open note");

		using var saved = new StringWriter(CultureInfo.InvariantCulture);
		new LegacyBeatmapEncoder(editor, null, null).Encode(saved);
		using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(saved.ToString()));
		using var reader = new LineBufferedReader(bytes);
		var reopened = ruleset.CreateBeatmapConverter(Decoder.GetDecoder<Beatmap>(reader).Decode(reader)).Convert();
		check(fingerprint(reopened) == afterResize, "official save/decode/reopen preserves Open LN after undo");
		check(fingerprint(ShredNativeFormat.Decode(ShredNativeFormat.Encode(reopened))) == afterResize,
			"reopened Open LN export back to native format with exact data");
		Console.WriteLine($"PASS v0.3.0 Open LN: {checks} codec and history checks");
	}

	private static string fingerprint(IBeatmap map)
		=> string.Join("\n", map.HitObjects.Cast<ShredHitObject>().Select(n =>
			FormattableString.Invariant($"{n.Row}|{n.Fret}|{n.Articulation}|{n.StartTime:R}|{n.Duration:R}|{n.HeadSnapDivisor}|{n.TailSnapDivisor}|")
			+ string.Join(';', ShredEditorCodec.PlayableSamples(n.Samples).Select(s =>
				$"{s.Name}|{s.Bank}|{s.Suffix}|{s.Volume}|{s.EditorAutoBank}|{s.UseBeatmapSamples}|{(s as ConvertHitObjectParser.FileHitSampleInfo)?.Filename}"))));
}
