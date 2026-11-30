using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using osu.Framework.Allocation;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Timing;
using osu.Game.Database;
using osu.Game.IO;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Shred;
using osu.Game.Rulesets.Shred.Beatmaps;
using osu.Game.Rulesets.Shred.Compatibility;
using osu.Game.Rulesets.Shred.Edit;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Menu;
using Decoder = osu.Game.Beatmaps.Formats.Decoder;

internal partial class Revision54EditorRateChecks
{
    private IEnumerator<Func<bool>> runRevision74ImportSteps()
    {
        yield return () => ScreenStack?.CurrentScreen is MainMenu;
        if (!string.IsNullOrEmpty(revision74ArchivePath))
        {
            check(BeatmapManager.GetAllUsableBeatmapSets().All(set => set.Protected),
                "import verification starts with no user maps (built-in tutorials are permitted)");
            check(readRevision74Archive(revision74ArchivePath).All(entry => BeatmapManager.QueryBeatmap(b => b.Hash == entry.Hash) == null),
                "none of the tested archive difficulties already exist in this profile");
            var external = verifyRevision74ArchiveImport(Path.GetFullPath(revision74ArchivePath));
            while (external.MoveNext()) yield return external.Current;

            string sharedAudio = createRevision74SharedAudioCopy(revision74ArchivePath);
            var second = verifyRevision74ArchiveImport(sharedAudio);
            while (second.MoveNext()) yield return second.Current;
            var originalMaps = readRevision74Archive(revision74ArchivePath).Where(m => m.Native).ToArray();
            var copiedMaps = readRevision74Archive(sharedAudio).Where(m => m.Native).ToArray();
            check(originalMaps.Length == copiedMaps.Length, "shared-audio copy contains the same native difficulties");
            for (int i = 0; i < originalMaps.Length; i++)
            {
                var original = BeatmapManager.QueryBeatmap(b => b.Hash == originalMaps[i].Hash);
                var copy = BeatmapManager.QueryBeatmap(b => b.Hash == copiedMaps[i].Hash);
                check(original != null && copy != null && original.ID != copy.ID,
                    "maps with identical audio retain distinct identities: " + originalMaps[i].Name);
                check(original.Metadata.Title != copy.Metadata.Title && original.DifficultyName != copy.DifficultyName,
                    "shared audio never overwrites another map's title/difficulty");
                check(original.BeatmapSet.GetFile(original.Metadata.AudioFile)?.File.Hash
                    == copy.BeatmapSet.GetFile(copy.Metadata.AudioFile)?.File.Hash,
                    "shared-audio regression actually uses identical resource bytes");
                check(originalMaps[i].Snapshot.Notes.SequenceEqual(copiedMaps[i].Snapshot.Notes),
                    "shared-audio maps retain the same note data independently");
            }
            yield break;
        }

        string fixture = createFixture();
        Task import = BeatmapManager.Import(new[] { new ImportTask(File.OpenRead(fixture), "v74-fixture.osz") });
        yield return () => import.IsCompleted; import.GetAwaiter().GetResult();
        var fixtureMaps = readRevision74Archive(fixture);
        DateTime deadline = DateTime.UtcNow.AddSeconds(15);
        BeatmapInfo info = null;
        yield return () =>
        {
            if (DateTime.UtcNow > deadline) throw new Exception("Native fixture was not classified as Shred.");
            return (info = BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v54-shred"))?.Ruleset.ShortName == "shred";
        };
        foreach (var ordinary in fixtureMaps.Where(m => !m.Native)) checkRevision74ImportedMap(ordinary);

        Beatmap.Value = BeatmapManager.GetWorkingBeatmap(info, refetch: true); Ruleset.Value = info.Ruleset;
        ScreenStack.Push(new EditorLoader());
        yield return () => ScreenStack.CurrentScreen is Editor e && e.ReadyForUse;
        var editor = (Editor)ScreenStack.CurrentScreen;
        var composer = editor.ChildrenOfType<ShredHitObjectComposer>().Single();
        composer.StepRecorder.Enabled.Value = false;
        var map = editor.Dependencies.Get<EditorBeatmap>();
        editor.Dependencies.Get<EditorClock>().Stop();
        map.BeginChange(); map.Clear();
        map.Metadata.Title = "v74 title: riff | é";
        map.Metadata.TitleUnicode = "v74 Titre Unicode: 漢字";
        map.Metadata.Artist = "shred-tests";
        map.Metadata.ArtistUnicode = "Équipe: 播放";
        map.Metadata.Author.Username = "shred-tests";
        map.Metadata.Source = "Regression: portable archive";
        map.Metadata.Tags = "test portable";
        map.BeatmapInfo.DifficultyName = "v74-authored";
        map.BeatmapInfo.Difficulty.DrainRate = 7;
        map.ControlPointInfo.Clear();
        map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
        map.ControlPointInfo.Add(10000, new TimingControlPoint { BeatLength = 400, TimeSignature = new TimeSignature(3), OmitFirstBarLine = true });
        map.ControlPointInfo.Add(4000, new EffectControlPoint { ScrollSpeed = 1.5, KiaiMode = true });
        map.ControlPointInfo.Add(12000, new EffectControlPoint { ScrollSpeed = .75 });
        map.Add(new ShredHitObject { Row = 0, Fret = 1, StartTime = 2000.25, HeadSnapDivisor = 4,
            Samples = new List<HitSampleInfo> { new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_NORMAL, volume: 63) } });
        map.Add(new ShredHitObject { Row = 1, Fret = 3, StartTime = 2500.125, Articulation = ShredPracticeArticulation.HammerPull,
            HeadSnapDivisor = 6, Samples = new List<HitSampleInfo> { new HitSampleInfo(HitSampleInfo.HIT_CLAP, HitSampleInfo.BANK_SOFT, volume: 42) } });
        map.Add(new ShredHitObject { Row = 0, Fret = 5, StartTime = 5000.5, Duration = 1333.125,
            HeadSnapDivisor = 12, TailSnapDivisor = 8, Samples = new List<HitSampleInfo> { new HitSampleInfo(HitSampleInfo.HIT_WHISTLE, HitSampleInfo.BANK_DRUM, volume: 27) } });
        map.Add(new ShredHitObject { Row = 1, Fret = 2, StartTime = 5000.5, Duration = 1500.25,
            Articulation = ShredPracticeArticulation.HammerPull, HeadSnapDivisor = 12, TailSnapDivisor = 6,
            Samples = new List<HitSampleInfo> { new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_NORMAL, volume: 0) } });
        map.Add(new ShredHitObject { Row = 1, Fret = 0, StartTime = 11000,
            Samples = new List<HitSampleInfo> { new HitSampleInfo(HitSampleInfo.HIT_FINISH, HitSampleInfo.BANK_NORMAL, volume: 58) } });
        map.Add(new ShredHitObject { Row = 0, Fret = 0, StartTime = 13000.5, Duration = 1111.25,
            Articulation = ShredPracticeArticulation.Wham,
            Samples = new List<HitSampleInfo> { new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_NORMAL, volume: 35),
                new HitSampleInfo(HitSampleInfo.HIT_CLAP, HitSampleInfo.BANK_DRUM, volume: 29) } });
        map.EndChange();
        var expected = revision74Snapshot(map, true);
        check((bool)typeof(Editor).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(editor, null)!,
            "native fixture saves through the actual editor");
        info = BeatmapManager.QueryBeatmap(b => b.ID == info.ID);
        checkRevision74Snapshot(expected, revision74Snapshot(BeatmapManager.GetWorkingBeatmap(info, refetch: true).Beatmap, true),
            "saved native difficulty");
        var export = BeatmapManager.ExportLegacy(info.BeatmapSet);
        yield return () => export.IsCompleted; export.GetAwaiter().GetResult();
        string exported = Directory.GetFiles(Path.Combine(folder, "exports"), "*.osz").Single();
        var exportedMaps = readRevision74Archive(exported);
        var authored = exportedMaps.Single(m => m.Native);
        checkRevision74Snapshot(expected, authored.Snapshot, "exported native difficulty");
        check(ShredNativeFormat.IsNative(authored.Text), "new archive uses native Shred format");
        check(!authored.Text.Split('\n').Any(l => l.TrimStart().StartsWith("Tags:", StringComparison.Ordinal)
            && l.Contains(ShredAutoImport.Tag)), "new export never adds the visible shred-native-v1 tag");
        var stockExporter = new Revision74StockExporter(new NativeStorage(folder));
        foreach (var ordinary in exportedMaps.Where(m => !m.Native))
        {
            var original = info.BeatmapSet.Beatmaps.Single(m => m.DifficultyName == ordinary.Snapshot.Difficulty);
            using var stream = stockExporter.Read(info.BeatmapSet, original.File);
            using var bytes = new MemoryStream(); stream.CopyTo(bytes);
            // Stock export normalises ordinary modes: taiko, for example,
            // encodes every hit at X=256 regardless of the imported X coordinate.
            // Compare against that actual stock path, rather than treating its
            // intentional format conversion as a Shred regression.
            check(Encoding.UTF8.GetString(bytes.ToArray()) == ordinary.Text,
                "ordinary export is byte-for-byte identical to the stock exporter: " + ordinary.Snapshot.Ruleset);
            bytes.Position = 0;
            using var reader = new LineBufferedReader(bytes);
            var decoded = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
            checkRevision74Snapshot(revision74Snapshot(decoded, false), ordinary.Snapshot,
                "ordinary export " + ordinary.Snapshot.Ruleset);
        }
        check(exportedMaps.Any(m => m.Snapshot.Ruleset == "osu") && exportedMaps.Any(m => m.Snapshot.Ruleset == "mania"),
            "archive covers unrelated standard and mania difficulties alongside Shred");
        Console.WriteLine("V74_EXPORT_ARCHIVE=" + exported);
        editor.Exit(); yield return () => ScreenStack.CurrentScreen is MainMenu;
    }

    private IEnumerator<Func<bool>> verifyRevision74ArchiveImport(string archive)
    {
        var expected = readRevision74Archive(archive);
        check(expected.Any(m => m.Native && m.Snapshot.Notes.Length > 0), "archive contains verified Shred objects: " + Path.GetFileName(archive));
        Task import = BeatmapManager.Import(new[] { new ImportTask(File.OpenRead(archive), Path.GetFileName(archive)) });
        yield return () => import.IsCompleted; import.GetAwaiter().GetResult();
        DateTime deadline = DateTime.UtcNow.AddSeconds(15);
        yield return () =>
        {
            if (DateTime.UtcNow > deadline) throw new Exception("Imported native maps did not reach the Shred catalogue: " + archive);
            return expected.All(e => BeatmapManager.QueryBeatmap(b => b.Hash == e.Hash)?.Ruleset.ShortName == e.Snapshot.Ruleset);
        };
        // Inspect stored catalogue metadata before selecting/playing the map:
        // a lazy playable conversion must not conceal an empty imported title.
        foreach (var item in expected) checkRevision74ImportedMap(item);
        using var zip = ZipFile.OpenRead(archive);
        string firstEntry = zip.Entries.First(e => e.FullName.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)).FullName;
        var first = expected.Single(e => e.Name == firstEntry);
        if (!first.Native && first.Snapshot.Notes.Length == 0
            && first.Snapshot.Metadata.Split('\n').Take(4).All(string.IsNullOrWhiteSpace))
        {
            var native = expected.First(e => e.Native && e.Snapshot.Notes.Length > 0);
            var info = BeatmapManager.QueryBeatmap(b => b.Hash == native.Hash);
            var representative = info.BeatmapSet.Beatmaps.First();
            check(representative.Ruleset.ShortName == "shred" && !string.IsNullOrWhiteSpace(representative.Metadata.Title)
                && !string.IsNullOrWhiteSpace(representative.Metadata.Artist),
                "blank standard template no longer hides the native title in the set representative");
            var export = BeatmapManager.ExportLegacy(info.BeatmapSet);
            yield return () => export.IsCompleted; export.GetAwaiter().GetResult();
            string exported = Directory.GetFiles(Path.Combine(folder, "exports"), "*.osz")
                .OrderByDescending(File.GetLastWriteTimeUtc).First();
            using var exportedZip = ZipFile.OpenRead(exported);
            var firstExported = exportedZip.Entries.First(e => e.FullName.EndsWith(".osu", StringComparison.OrdinalIgnoreCase));
            using var stream = firstExported.Open();
            using var reader = new LineBufferedReader(stream);
            var decoded = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
            check(ShredAutoImport.IsAuthored(decoded) && !string.IsNullOrWhiteSpace(decoded.Metadata.Title),
                "re-export writes a useful native difficulty before the blank standard template");
            check(readRevision74Archive(exported).Length == expected.Length,
                "representative repair preserves every difficulty including the empty standard template");
        }
    }

    private void checkRevision74ImportedMap(Revision74ArchiveMap item)
    {
        var info = BeatmapManager.QueryBeatmap(b => b.Hash == item.Hash);
        check(info != null, "catalogue retains exact archive entry " + item.Name);
        check(revision74Metadata(info) == item.Snapshot.Metadata, "catalogue metadata is complete before playback: " + item.Name);
        check(info.DifficultyName == item.Snapshot.Difficulty && info.Ruleset.ShortName == item.Snapshot.Ruleset,
            "catalogue difficulty and ruleset agree with native data: " + item.Name);
        check(info.TotalObjectCount == item.Snapshot.Notes.Length, "catalogue object count is accurate: " + item.Name);
        check(close(info.Difficulty.DrainRate, item.Snapshot.HpDrain), "catalogue HP remains intact: " + item.Name);
        var working = BeatmapManager.GetWorkingBeatmap(info, refetch: true);
        checkRevision74Snapshot(item.Snapshot, revision74Snapshot(working.Beatmap, item.Native), "imported " + item.Name);
        if (item.Native)
        {
            var playable = working.GetPlayableBeatmap(new ShredRuleset().RulesetInfo);
            check(playable.HitObjects.All(h => h is ShredHitObject) && playable.HitObjects.Count == item.Snapshot.Notes.Length,
                "native import produces playable Shred objects: " + item.Name);
            check(!string.IsNullOrWhiteSpace(info.Metadata.Title) && !string.IsNullOrWhiteSpace(info.Metadata.Artist),
                "native catalogue title and artist are not blank");
        }
    }

    private sealed record Revision74ArchiveMap(string Name, string Hash, string Text, bool Native, Revision74MapSnapshot Snapshot);
    private sealed record Revision74MapSnapshot(string Metadata, string Difficulty, string Ruleset, float HpDrain,
        string[] Notes, string[] Timing, string[] Effects);

    private sealed class Revision74StockExporter : LegacyBeatmapExporter
    {
        public Revision74StockExporter(Storage storage) : base(storage) { }
        public Stream Read(BeatmapSetInfo set, INamedFileUsage file) => base.GetFileContents(set, file);
    }

    private static Revision74ArchiveMap[] readRevision74Archive(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        return zip.Entries.Where(e => e.FullName.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)).Select(entry =>
        {
            using var stream = entry.Open(); using var bytes = new MemoryStream(); stream.CopyTo(bytes);
            byte[] content = bytes.ToArray();
            using var reader = new LineBufferedReader(new MemoryStream(content));
            var decoded = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
            bool native = ShredAutoImport.IsAuthored(decoded);
            return new Revision74ArchiveMap(entry.FullName, Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant(),
                Encoding.UTF8.GetString(content), native, revision74Snapshot(decoded, native));
        }).OrderBy(m => m.Name, StringComparer.Ordinal).ToArray();
    }

    private static Revision74MapSnapshot revision74Snapshot(IBeatmap map, bool native)
    {
        IBeatmap notes = map;
        if (native && map.HitObjects.Any(n => n is not ShredHitObject))
            notes = new ShredRuleset().CreateBeatmapConverter(map).Convert();
        string number(double n) => n.ToString("R", CultureInfo.InvariantCulture);
        string samples(HitObject n) => string.Join(";", ShredEditorCodec.PlayableSamples(n.Samples)
            .Select(s => $"{s.Name}|{s.Bank}|{s.Suffix}|{s.Volume}|{s.EditorAutoBank}|{s.UseBeatmapSamples}"));
        var signatures = notes.HitObjects.Select(n =>
        {
            if (n is ShredHitObject shred)
                return $"{number(n.StartTime)}|{shred.Row}|{shred.Fret}|{shred.Articulation}|{number(shred.Duration)}|{shred.HeadSnapDivisor}|{shred.TailSnapDivisor}|{samples(n)}";
            double duration = n is IHasDuration hold ? hold.Duration : 0;
            double x = n is IHasXPosition position ? position.X : 0;
            return $"{n.GetType().Name}|{number(n.StartTime)}|{number(duration)}|{number(x)}|{samples(n)}";
        }).ToArray();
        return new Revision74MapSnapshot(revision74Metadata(map.BeatmapInfo), map.BeatmapInfo.DifficultyName,
            native ? "shred" : map.BeatmapInfo.Ruleset.ShortName, map.Difficulty.DrainRate, signatures,
            map.ControlPointInfo.TimingPoints.Select(p => $"{number(p.Time)}|{number(p.BeatLength)}|{p.TimeSignature.Numerator}|{p.OmitFirstBarLine}").ToArray(),
            map.ControlPointInfo.EffectPoints.Select(p => $"{number(p.Time)}|{number(p.ScrollSpeed)}|{p.KiaiMode}").ToArray());
    }

    private static string revision74Metadata(BeatmapInfo info)
    {
        var m = info.Metadata;
        return string.Join("\n", new[] { m.Title, m.TitleUnicode, m.Artist, m.ArtistUnicode, m.Author.Username,
            m.Source, m.Tags, m.AudioFile, m.BackgroundFile, m.PreviewTime.ToString(CultureInfo.InvariantCulture) });
    }

    private void checkRevision74Snapshot(Revision74MapSnapshot expected, Revision74MapSnapshot actual, string label)
    {
        check(expected.Metadata == actual.Metadata, label + " metadata including Unicode and colons");
        check(expected.Difficulty == actual.Difficulty && expected.Ruleset == actual.Ruleset && close(expected.HpDrain, actual.HpDrain),
            label + " difficulty identity and HP");
        check(expected.Notes.SequenceEqual(actual.Notes), label + " note positions, fractions, articulation, LN/wham lengths, snap grids and samples");
        check(expected.Timing.SequenceEqual(actual.Timing), label + " timing offsets, BPM and meter");
        check(expected.Effects.SequenceEqual(actual.Effects), label + " kiai and scroll speeds");
    }

    private string createRevision74SharedAudioCopy(string archive)
    {
        string output = Path.Combine(folder, "v74-shared-audio.osz");
        using var input = ZipFile.OpenRead(archive);
        using var zip = ZipFile.Open(output, ZipArchiveMode.Create);
        foreach (var entry in input.Entries)
        {
            using var source = entry.Open(); using var target = zip.CreateEntry(entry.FullName).Open();
            if (!entry.FullName.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)) { source.CopyTo(target); continue; }
            using var reader = new StreamReader(source); using var writer = new StreamWriter(target, new UTF8Encoding(false));
            bool metadata = false;
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.StartsWith("[", StringComparison.Ordinal)) metadata = line.Trim() == "[Metadata]";
                if (metadata && (line.StartsWith("Title:", StringComparison.Ordinal) || line.StartsWith("TitleUnicode:", StringComparison.Ordinal)
                    || line.StartsWith("Version:", StringComparison.Ordinal))) line += " (shared audio)";
                writer.WriteLine(line);
            }
        }
        return output;
    }
}
