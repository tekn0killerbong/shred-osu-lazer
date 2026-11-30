using System.IO.Compression;
using System.Reflection;
using System.Text;
using Newtonsoft.Json.Linq;
using osu.Framework.Allocation;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Beatmaps.Timing;
using osu.Game.Database;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.IO;
using osu.Game.Localisation;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.Objects.Legacy;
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
    private IEnumerator<Func<bool>> runRevision75NativeSteps()
    {
        yield return () => ScreenStack?.CurrentScreen is MainMenu;
        ShredNativeImport.Install(BeatmapManager, new NativeStorage(folder), Dependencies.Get<RealmAccess>());
        ShredLegacyExport.Install(BeatmapManager, new NativeStorage(folder));
        check(BeatmapManager.HandledExtensions.Contains(".osu"), "normal manager accepts standalone .osu imports");
        checkRevision75CustomSampleBank();

        string legacyFixture = createFixture();
        var native = revision75Map("native transport", "Riff");
        var empty = revision75Map("native transport", "Empty");
        empty.HitObjects.Clear();
        const string auxiliary = "osu file format v14\n[Events]\n0,0,\"bg.png\",0,0\nSprite,Background,Centre,\"bg.png\",320,240\n F,0,0,1000,0,1\n[Colours]\nCombo1 : 100,150,200\n[Variables]\n$test=retained\n";
        string encoded = ShredNativeFormat.Encode(native, auxiliary);
        string emptyEncoded = ShredNativeFormat.Encode(empty, auxiliary);
        File.WriteAllText(Path.Combine(folder, "v75-native-source.osu"), encoded);
        File.WriteAllText(Path.Combine(folder, "v75-native-empty.osu"), emptyEncoded);
        Console.WriteLine("V75_NATIVE_SOURCE=" + Path.Combine(folder, "v75-native-source.osu"));
        Console.WriteLine("V75_NATIVE_EMPTY=" + Path.Combine(folder, "v75-native-empty.osu"));
        check(ShredNativeFormat.IsNative(encoded) && ShredNativeFormat.IsNative(emptyEncoded), "native identity exists even without objects");
        check(!encoded.Contains("shred-native-v1-", StringComparison.Ordinal) && (string)JObject.Parse(encoded)["beatmap_info"]["ruleset"] == "shred",
            "shared format has no legacy note envelopes or borrowed ruleset identity");
        checkRevision74Snapshot(revision74Snapshot(native, true), revision74Snapshot(ShredNativeFormat.Decode(encoded), true), "native codec roundtrip");
        foreach (string kind in new[] { "unknown version", "invalid fret", "negative duration", "runtime type metadata", "runtime type lookup" })
        {
            var invalid = JObject.Parse(encoded);
            if (kind == "unknown version") invalid["shred_format"] = 999;
            if (kind == "invalid fret") invalid["notes"][0]["fret"] = 99;
            if (kind == "negative duration") invalid["notes"][0]["duration"] = -1;
            if (kind == "runtime type metadata") invalid["$type"] = "System.IO.FileInfo, System.Private.CoreLib";
            if (kind == "runtime type lookup") invalid["$lookup_table"] = new JObject { ["1"] = "System.IO.FileInfo, System.Private.CoreLib" };
            bool rejected = false;
            try { ShredNativeFormat.Decode(invalid.ToString()); }
            catch (FormatException) { rejected = true; }
            check(rejected, "native parser rejects " + kind + " before catalogue import");
        }
        string duplicateMarker = encoded.Insert(encoded.IndexOf('{') + 1, "\"shred_format\":1,");
        bool duplicateRejected = false;
        try
        {
            using var reader = new LineBufferedReader(new MemoryStream(Encoding.UTF8.GetBytes(duplicateMarker)));
            Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
        }
        catch (Newtonsoft.Json.JsonException) { duplicateRejected = true; }
        catch (FormatException) { duplicateRejected = true; }
        check(duplicateRejected, "duplicate native marker never falls through to the ordinary JSON decoder");
        using (var reader = new LineBufferedReader(new MemoryStream(Encoding.UTF8.GetBytes(encoded))))
        {
            var decoded = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
            check(decoded.BeatmapInfo.Ruleset.ShortName == "shred" && decoded.HitObjects.All(n => n is ShredHitObject),
                "stock decoder registry dispatches native JSON directly to Shred objects");
            checkRevision74Snapshot(revision74Snapshot(native, true), revision74Snapshot(decoded, true), "registry native roundtrip");
            check(decoded.Bookmarks.SequenceEqual(native.Bookmarks) && decoded.GridSize == native.GridSize
                && decoded.TimelineZoom == native.TimelineZoom && decoded.AudioLeadIn == native.AudioLeadIn
                && decoded.BeatmapInfo.BeatDivisor == native.BeatmapInfo.BeatDivisor, "native editor settings survive serialization");
            var controls = decoded.ControlPointInfo.DeepClone();
            check(controls.AllControlPoints.Count() == decoded.ControlPointInfo.AllControlPoints.Count(), "native timing and sample points support editor cloning");
            var playable = new ShredRuleset().CreateBeatmapConverter(decoded).Convert();
            check(playable.HitObjects.Cast<ShredHitObject>().Select(n => (n.StartTime, n.Duration))
                .SequenceEqual(native.HitObjects.Cast<ShredHitObject>().Select(n => (n.StartTime, n.Duration))),
                "native conversion never repairs precise times when old snap provenance is absent");
            check(playable.HitObjects.Cast<ShredHitObject>().All(ShredObjectSnap.HasGrid), "native conversion infers missing snap provenance without moving notes");
        }
        string pureArchive = revision75Archive(legacyFixture, "v75-native.osz", new Dictionary<string, string>
        {
            ["riff.osu"] = encoded, ["empty.osu"] = emptyEncoded,
        });
        int beforeGuard = BeatmapManager.GetAllUsableBeatmapSets().Count();
        byte[] pureSourceBytes = File.ReadAllBytes(pureArchive);
        var stockImporter = new BeatmapImporter(new NativeStorage(folder), Dependencies.Get<RealmAccess>());
        var stockImport = stockImporter.Import(new ProgressNotification(), new[] { new ImportTask(File.OpenRead(pureArchive), pureArchive) });
        yield return () => stockImport.IsCompleted;
        check(!stockImport.GetAwaiter().GetResult().Any() && BeatmapManager.GetAllUsableBeatmapSets().Count() == beforeGuard,
            "startup stock importer safely rejects native data before native adapter installation");
        check(File.Exists(pureArchive) && File.ReadAllBytes(pureArchive).SequenceEqual(pureSourceBytes), "rejected startup import preserves the real source archive byte-for-byte");
        Task import = Import(new[] { new ImportTask(File.OpenRead(pureArchive), "v75-native.osz") });
        yield return () => import.IsCompleted; import.GetAwaiter().GetResult();
        // OsuGame's UI import wrapper starts a nested async operation. Its
        // returned Task can finish before the importer/catalogue transaction.
        BeatmapInfo info = null;
        DateTime importDeadline = DateTime.UtcNow.AddSeconds(20);
        yield return () =>
        {
            if (DateTime.UtcNow > importDeadline) throw new Exception("Normal application native import did not complete.");
            return (info = revision75Find("native transport", "Riff")) != null;
        };
        check(info != null && info.Ruleset.ShortName == "shred", "ordinary application import immediately catalogues native Shred");
        check(info.BeatmapSet.Beatmaps.Count == 2 && info.BeatmapSet.Beatmaps.All(b => b.Ruleset.ShortName == "shred"),
            "pure native set contains no phantom standard or mania difficulty");
        var emptyInfo = revision75Find("native transport", "Empty");
        check(emptyInfo != null && emptyInfo.TotalObjectCount == 0 && emptyInfo.Ruleset.ShortName == "shred", "empty native difficulty remains Shred");
        checkRevision74Snapshot(revision74Snapshot(native, true), revision74Snapshot(BeatmapManager.GetWorkingBeatmap(info, refetch: true).Beatmap, true), "native importer");
        check(info.TotalObjectCount == native.HitObjects.Count && info.Hash.Length > 0, "native catalogue has populated object count and file identity");

        foreach (string extension in new[] { ".osz", ".olz" })
        {
            string exported = null;
            Task export = extension == ".osz" ? BeatmapManager.ExportLegacy(info.BeatmapSet) : BeatmapManager.Export(info.BeatmapSet);
            yield return () => export.IsCompleted; export.GetAwaiter().GetResult();
            exported = revision75LatestExport(extension);
            using var zip = ZipFile.OpenRead(exported);
            check(zip.Entries.Count(e => e.FullName.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)) == 2,
                extension + " exports both empty and nonempty native difficulties");
            foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)))
            {
                using var text = new StreamReader(entry.Open());
                string source = text.ReadToEnd();
                check(ShredNativeFormat.IsNative(source), extension + " exports genuine native .osu data: " + entry.Name);
                var decoded = ShredNativeFormat.Decode(source);
                checkRevision74Snapshot(revision74Snapshot(decoded.BeatmapInfo.DifficultyName == "Empty" ? empty : native, true), revision74Snapshot(decoded, true), extension + " export");
                check(ShredNativeFormat.GetLegacyAuxiliary(source).Contains("Combo1", StringComparison.Ordinal), extension + " keeps auxiliary beatmap skin data");
            }
            Console.WriteLine("V75_NATIVE_EXPORT" + extension.ToUpperInvariant() + "=" + exported);
        }
        Task singleExport = BeatmapManager.ExportLegacy(info);
        yield return () => singleExport.IsCompleted; singleExport.GetAwaiter().GetResult();
        string single = revision75LatestExport(".osu");
        check(ShredNativeFormat.IsNative(File.ReadAllText(single)), "single difficulty .osu export is native");
        checkRevision74Snapshot(revision74Snapshot(native, true), revision74Snapshot(ShredNativeFormat.Decode(File.ReadAllText(single)), true), "single difficulty export");

        // A direct .olz import must use the same native path, without relying on
        // selection-time repair or on a previous .osz import of the same hash.
        var olzMap = revision75Map("native olz", "Lead");
        string olz = revision75Archive(legacyFixture, "v75-direct.olz", new Dictionary<string, string> { ["lead.osu"] = ShredNativeFormat.Encode(olzMap, auxiliary) });
        import = BeatmapManager.Import(new[] { new ImportTask(File.OpenRead(olz), "v75-direct.olz") });
        yield return () => import.IsCompleted; import.GetAwaiter().GetResult();
        var olzInfo = revision75Find("native olz", "Lead");
        check(olzInfo?.Ruleset.ShortName == "shred", "direct .olz import is native before selection");
        checkRevision74Snapshot(revision74Snapshot(olzMap, true), revision74Snapshot(BeatmapManager.GetWorkingBeatmap(olzInfo, refetch: true).Beatmap, true), "direct .olz import");

        // Native and ordinary files can coexist; ordinary .olz files and all
        // resources must remain byte-for-byte equal to their input.
        var mixedNative = revision75Map("mixed transport", "Shred");
        var mixedFiles = new Dictionary<string, string> { ["native.osu"] = ShredNativeFormat.Encode(mixedNative, auxiliary) };
        using (var zip = ZipFile.OpenRead(legacyFixture))
            foreach (string mode in new[] { "osu", "mania" })
            {
                using var reader = new StreamReader(zip.GetEntry(mode + ".osu")!.Open());
                mixedFiles[mode + ".osu"] = reader.ReadToEnd().Replace("Title:v54 rate tests", "Title:mixed transport");
            }
        string mixedArchive = revision75Archive(legacyFixture, "v75-mixed.osz", mixedFiles);
        beforeGuard = BeatmapManager.GetAllUsableBeatmapSets().Count();
        stockImport = stockImporter.Import(new ProgressNotification(), new[] { new ImportTask(File.OpenRead(mixedArchive), "v75-mixed.osz") });
        yield return () => stockImport.IsCompleted;
        check(!stockImport.GetAwaiter().GetResult().Any() && BeatmapManager.GetAllUsableBeatmapSets().Count() == beforeGuard,
            "startup stock importer rolls back mixed native and ordinary archive without partial catalogue entries");
        import = BeatmapManager.Import(new[] { new ImportTask(File.OpenRead(mixedArchive), "v75-mixed.osz") });
        yield return () => import.IsCompleted; import.GetAwaiter().GetResult();
        var mixedInfo = revision75Find("mixed transport", "Shred");
        check(mixedInfo?.Ruleset.ShortName == "shred" && mixedInfo.BeatmapSet.Beatmaps.Select(b => b.Ruleset.ShortName).Order().SequenceEqual(new[] { "mania", "osu", "shred" }),
            "mixed archive resolves each actual ruleset independently");
        Task mixedExport = BeatmapManager.Export(mixedInfo.BeatmapSet);
        yield return () => mixedExport.IsCompleted; mixedExport.GetAwaiter().GetResult();
        using (var zip = ZipFile.OpenRead(revision75LatestExport(".olz")))
        {
            foreach (string ordinary in new[] { "osu.osu", "mania.osu" })
            {
                using var reader = new StreamReader(zip.GetEntry(ordinary)!.Open());
                check(reader.ReadToEnd() == mixedFiles[ordinary], "ordinary .olz content remains unchanged: " + ordinary);
            }
            using var source = ZipFile.OpenRead(mixedArchive);
            foreach (string resource in new[] { "tone.wav", "bg.png" })
                check(revision75Bytes(zip.GetEntry(resource)!).SequenceEqual(revision75Bytes(source.GetEntry(resource)!)), "resources remain byte-identical: " + resource);
        }

        // A standalone .osu should import its explicitly referenced sibling
        // resources, never unrelated files, and never consume the user's source.
        string standaloneFolder = Path.Combine(folder, "standalone");
        Directory.CreateDirectory(standaloneFolder);
        var standalone = revision75Map("native standalone", "Solo");
        string standalonePath = Path.Combine(standaloneFolder, "standalone.osu");
        File.WriteAllText(standalonePath, ShredNativeFormat.Encode(standalone, auxiliary));
        using (var zip = ZipFile.OpenRead(pureArchive))
            foreach (string resource in new[] { "tone.wav", "bg.png" })
                File.WriteAllBytes(Path.Combine(standaloneFolder, resource), revision75Bytes(zip.GetEntry(resource)!));
        File.WriteAllText(Path.Combine(standaloneFolder, "unrelated.txt"), "not a beatmap resource");
        string standaloneBefore = File.ReadAllText(standalonePath);
        import = Import(standalonePath);
        yield return () => import.IsCompleted; import.GetAwaiter().GetResult();
        BeatmapInfo standaloneInfo = null;
        importDeadline = DateTime.UtcNow.AddSeconds(20);
        yield return () =>
        {
            if (DateTime.UtcNow > importDeadline) throw new Exception("Normal application standalone native import did not complete.");
            return (standaloneInfo = revision75Find("native standalone", "Solo")) != null;
        };
        check(standaloneInfo?.Ruleset.ShortName == "shred", "normal file import accepts standalone native .osu");
        check(File.Exists(standalonePath) && File.ReadAllText(standalonePath) == standaloneBefore, "standalone source file is preserved byte-for-byte");
        check(standaloneInfo.BeatmapSet.GetFile("tone.wav") != null && standaloneInfo.BeatmapSet.GetFile("bg.png") != null,
            "standalone import includes referenced audio and background");
        check(standaloneInfo.BeatmapSet.GetFile("unrelated.txt") == null, "standalone import excludes unrelated sibling files");

        // Missing media is not a malformed difficulty. Match ordinary mode
        // imports: retain the map and its references, then let the stock loader
        // report missing audio when the user tries to load the song.
        foreach (bool includeBackground in new[] { true, false })
        {
            string missingTitle = "native missing audio " + includeBackground;
            string missingFolder = Path.Combine(folder, "missing-audio-" + includeBackground);
            Directory.CreateDirectory(missingFolder);
            var missingAudio = revision75Map(missingTitle, "Solo");
            string missingPath = Path.Combine(missingFolder, "standalone.osu");
            string missingSource = ShredNativeFormat.Encode(missingAudio, auxiliary);
            File.WriteAllText(missingPath, missingSource);
            if (includeBackground)
                File.Copy(Path.Combine(standaloneFolder, "bg.png"), Path.Combine(missingFolder, "bg.png"));
            File.WriteAllText(Path.Combine(missingFolder, "unrelated.txt"), "not a beatmap resource");

            var notification = new ProgressNotification();
            var missingImport = BeatmapManager.Import(notification, new[] { new ImportTask(missingPath) });
            yield return () => missingImport.IsCompleted;
            check(missingImport.GetAwaiter().GetResult().Count() == 1 && notification.State == ProgressNotificationState.Completed,
                missingTitle + " completes normally instead of reporting an import failure");
            var missingInfo = revision75Find(missingTitle, "Solo");
            check(missingInfo?.Ruleset.ShortName == "shred" && missingInfo.TotalObjectCount == missingAudio.HitObjects.Count,
                missingTitle + " keeps the native catalogue identity and object count");
            check(missingInfo.BeatmapSet.GetFile("tone.wav") == null,
                missingTitle + " does not invent audio or borrow it from another imported set");
            check((missingInfo.BeatmapSet.GetFile("bg.png") != null) == includeBackground
                && missingInfo.BeatmapSet.GetFile("unrelated.txt") == null,
                missingTitle + " includes only available referenced sibling resources");
            check(File.Exists(missingPath) && File.ReadAllText(missingPath) == missingSource,
                missingTitle + " preserves the original difficulty byte-for-byte");
            check(missingInfo.Hash == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(missingSource))).ToLowerInvariant(),
                missingTitle + " retains the exact difficulty file hash");
            checkRevision74Snapshot(revision74Snapshot(missingAudio, true),
                revision74Snapshot(BeatmapManager.GetWorkingBeatmap(missingInfo, refetch: true).Beatmap, true), missingTitle);
        }

        // Installing the Shred importer must not change the ordinary decoder's
        // behaviour for the same incomplete standalone-file scenario.
        string maniaFolder = Path.Combine(folder, "mania-missing-audio");
        Directory.CreateDirectory(maniaFolder);
        string maniaPath = Path.Combine(maniaFolder, "mania.osu");
        string maniaSource = mixedFiles["mania.osu"].Replace("Title:mixed transport", "Title:mania missing audio");
        File.WriteAllText(maniaPath, maniaSource);
        var maniaNotification = new ProgressNotification();
        var maniaImport = BeatmapManager.Import(maniaNotification, new[] { new ImportTask(maniaPath) });
        yield return () => maniaImport.IsCompleted;
        check(maniaImport.GetAwaiter().GetResult().Count() == 1 && maniaNotification.State == ProgressNotificationState.Completed,
            "ordinary mania standalone import still succeeds without audio");
        var maniaInfo = revision75Find("mania missing audio", "v54-mania");
        check(maniaInfo?.Ruleset.ShortName == "mania" && maniaInfo.TotalObjectCount > 0 && maniaInfo.BeatmapSet.GetFile("tone.wav") == null,
            "ordinary mania retains its own ruleset and objects without a fabricated audio file");
        check(File.Exists(maniaPath) && File.ReadAllText(maniaPath) == maniaSource,
            "ordinary mania standalone source is preserved");

        // Opening, saving and syncing native input must work through official
        // editor internals, then still export the native public format.
        Beatmap.Value = BeatmapManager.GetWorkingBeatmap(info, refetch: true); Ruleset.Value = info.Ruleset;
        ScreenStack.Push(new EditorLoader());
        yield return () => ScreenStack.CurrentScreen is Editor e && e.ReadyForUse;
        var editor = (Editor)ScreenStack.CurrentScreen;
        editor.ChildrenOfType<ShredHitObjectComposer>().Single().StepRecorder.Enabled.Value = false;
        var map = editor.Dependencies.Get<EditorBeatmap>();
        editor.Dependencies.Get<EditorClock>().Stop();
        // Native objects may omit old snap provenance. The editor may infer
        // that metadata, but may never repair their already precise times.
        var expectedEditorMap = ShredNativeFormat.Decode(encoded);
        foreach (var note in expectedEditorMap.HitObjects.Cast<ShredHitObject>())
            ShredObjectSnap.Initialise(note, expectedEditorMap.ControlPointInfo);
        var loadedExpected = revision74Snapshot(expectedEditorMap, true);
        var loadedActual = revision74Snapshot(map, true);
        if (!loadedExpected.Notes.SequenceEqual(loadedActual.Notes))
        {
            Console.WriteLine("V75_EDITOR_EXPECTED=" + System.Text.Json.JsonSerializer.Serialize(loadedExpected.Notes));
            Console.WriteLine("V75_EDITOR_ACTUAL=" + System.Text.Json.JsonSerializer.Serialize(loadedActual.Notes));
        }
        checkRevision74Snapshot(loadedExpected, loadedActual, "editor loaded native map");
        map.BeginChange(); map.Metadata.Title = "native edited title";
        map.Add(new ShredHitObject { Row = 1, Fret = 5, StartTime = 15000.125, Duration = 250.5, HeadSnapDivisor = 12, TailSnapDivisor = 8 });
        map.EndChange();
        var editedExpected = revision74Snapshot(map, true);
        check((bool)typeof(Editor).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(editor, null)!, "native input saves through actual editor");
        info = BeatmapManager.QueryBeatmap(b => b.ID == info.ID);
        checkRevision74Snapshot(editedExpected, revision74Snapshot(BeatmapManager.GetWorkingBeatmap(info, refetch: true).Beatmap, true), "editor saved native data");
        editor.Mode.Value = EditorScreenMode.SongSetup;
        yield return () => editor.ChildrenOfType<ShredMetadataSection>().Any(s => s.IsLoaded);
        var section = editor.ChildrenOfType<ShredMetadataSection>().Single();
        section.ChildrenOfType<FormTextBox>().Single(b => b.Caption.Equals(EditorSetupStrings.Title)).Current.Value = "native synced title";
        section.ChildrenOfType<RoundedButton>().Single().TriggerClick();
        var dialogs = editor.Dependencies.Get<IDialogOverlay>();
        yield return () => dialogs.CurrentDialog is SyncMetadataConfirmationDialog { IsLoaded: true };
        dialogs.CurrentDialog.Buttons.First().TriggerClick();
        yield return () => ScreenStack.CurrentScreen is Editor next && next != editor && next.ReadyForUse;
        editor = (Editor)ScreenStack.CurrentScreen;
        info = BeatmapManager.QueryBeatmap(b => b.ID == info.ID);
        check(info.BeatmapSet.Beatmaps.All(b => b.Metadata.Title == "native synced title" && b.Ruleset.ShortName == "shred"),
            "native metadata sync persists every difficulty including empty native input");
        Task afterSaveExport = BeatmapManager.ExportLegacy(info.BeatmapSet);
        yield return () => afterSaveExport.IsCompleted; afterSaveExport.GetAwaiter().GetResult();
        string afterSave = revision75LatestExport(".osz");
        using (var zip = ZipFile.OpenRead(afterSave))
            foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)))
            {
                using var reader = new StreamReader(entry.Open());
                string text = reader.ReadToEnd();
                check(ShredNativeFormat.IsNative(text), "editor-saved difficulty reexports as genuine native format");
                var decoded = ShredNativeFormat.Decode(text);
                check(decoded.Metadata.Title == "native synced title", "reexport persists synchronized title in file");
                string visual = ShredNativeFormat.GetLegacyAuxiliary(text);
                check(visual != null && visual.Contains("Combo1", StringComparison.Ordinal) && visual.Contains("Sprite", StringComparison.Ordinal),
                    "editor save and metadata sync retain native skin colours and storyboard objects");
                if (decoded.BeatmapInfo.DifficultyName == "Riff")
                    check(editedExpected.Notes.SequenceEqual(revision74Snapshot(decoded, true).Notes), "editor save and metadata sync preserve every note exactly");
            }
        editor.Exit(); yield return () => ScreenStack.CurrentScreen is MainMenu;

        // ImportAsUpdate bypasses application import registration. It still
        // needs to use the exact same native importer and stock update lifecycle.
        olzMap.Metadata.Title = "native olz updated";
        olzMap.HitObjects.Add(new ShredHitObject { Row = 0, Fret = 2, StartTime = 17000.25 });
        string updatePath = revision75Archive(legacyFixture, "v75-update.osz", new Dictionary<string, string> { ["lead.osu"] = ShredNativeFormat.Encode(olzMap, auxiliary) });
        var update = BeatmapManager.ImportAsUpdate(new ProgressNotification(), new ImportTask(File.OpenRead(updatePath), "v75-update.osz"), olzInfo.BeatmapSet);
        yield return () => update.IsCompleted; update.GetAwaiter().GetResult();
        var updated = revision75Find("native olz updated", "Lead");
        check(updated?.Ruleset.ShortName == "shred" && updated.BeatmapSet.DateAdded == olzInfo.BeatmapSet.DateAdded
            && !BeatmapManager.GetAllUsableBeatmapSets().Any(s => s.ID == olzInfo.BeatmapSet.ID),
            "direct native import-as-update preserves import date and retires the replaced set");
        checkRevision74Snapshot(revision74Snapshot(olzMap, true), revision74Snapshot(BeatmapManager.GetWorkingBeatmap(updated, refetch: true).Beatmap, true), "native import-as-update");
    }

    private BeatmapInfo revision75Find(string title, string difficulty)
    {
        // The optimised set-list detacher deliberately omits Files. Fetch the
        // matched difficulty again through the full query used by real screens.
        var lightweight = BeatmapManager.GetAllUsableBeatmapSets().SelectMany(s => s.Beatmaps)
            .FirstOrDefault(b => b.Metadata.Title == title && b.DifficultyName == difficulty);
        if (lightweight == null) return null;
        Guid id = lightweight.ID;
        return BeatmapManager.QueryBeatmap(b => b.ID == id);
    }

    private void checkRevision75CustomSampleBank()
    {
        var map = new Beatmap
        {
            BeatmapInfo = new BeatmapInfo(new ShredRuleset().RulesetInfo),
            ControlPointInfo = new LegacyControlPointInfo(),
        };
        map.Metadata.Title = "Native sample control point";
        map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
        // Use the actual stock legacy point type: its containing decoder is
        // generic, which must not prevent preservation of custom sample indices.
        Type pointType = typeof(LegacyDecoder<Beatmap>).GetNestedType("LegacySampleControlPoint", BindingFlags.NonPublic)!.MakeGenericType(typeof(Beatmap));
        var point = (SampleControlPoint)Activator.CreateInstance(pointType, true)!;
        point.SampleBank = HitSampleInfo.BANK_DRUM;
        point.SampleVolume = 70;
        pointType.GetField("CustomSampleBank")!.SetValue(point, 3);
        map.ControlPointInfo.Add(0, point);
        map.HitObjects.Add(new ShredHitObject { StartTime = 1000.25, Row = 0, Fret = 1,
            Samples = new[] { new HitSampleInfo(HitSampleInfo.HIT_NORMAL, volume: 0) } });
        map.HitObjects.Add(new ShredHitObject { StartTime = 2000.125, Row = 1, Fret = 2 });
        string encoded = ShredNativeFormat.Encode(map);
        check(JObject.Parse(encoded)["control_points"].Any(p => (string)p["kind"] == "sample" && (int?)p["custom_sample_bank"] == 3),
            "legacy custom sample bank index survives native serialization");
        var decoded = ShredNativeFormat.Decode(encoded);
        check(decoded.HitObjects[0].Samples.Single().Volume == 0, "native defaults preserve an explicitly silent sample");
        check(decoded.HitObjects[1].Samples.Count == 0, "native defaults preserve an empty sample list");
        var controls = (LegacyControlPointInfo)decoded.ControlPointInfo;
        var applied = (ConvertHitObjectParser.LegacyHitSampleInfo)controls.SamplePointAt(0)
            .ApplyTo(new ConvertHitObjectParser.LegacyHitSampleInfo(HitSampleInfo.HIT_NORMAL));
        check(applied.CustomSampleBank == 3 && applied.Volume == 70 && applied.Bank == HitSampleInfo.BANK_DRUM,
            "native sample control point preserves bank, volume and custom sample inheritance");
        decoded.ControlPointInfo = controls.DeepClone();
        check(encoded == ShredNativeFormat.Encode(decoded), "sample control point deep clone preserves exact native encoding");
        var converted = new ShredRuleset().CreateBeatmapConverter(decoded).Convert();
        check(converted.HitObjects[0].StartTime == 1000.25 && converted.HitObjects[1].StartTime == 2000.125,
            "native custom-sample map conversion preserves precise note times");
        check(converted.HitObjects[0].Samples.Single().Volume == 0 && converted.HitObjects[1].Samples.Count == 0,
            "native conversion preserves both silent and empty sample lists");
    }

    private string revision75LatestExport(string extension) => Directory.GetFiles(Path.Combine(folder, "exports"), "*" + extension)
        .OrderByDescending(File.GetLastWriteTimeUtc).First();

    private string revision75Archive(string resourceArchive, string name, Dictionary<string, string> maps)
    {
        string path = Path.Combine(folder, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using var resources = ZipFile.OpenRead(resourceArchive);
        using (var output = zip.CreateEntry("tone.wav").Open())
        using (var input = resources.GetEntry("tone.wav")!.Open()) input.CopyTo(output);
        using (var output = zip.CreateEntry("bg.png").Open())
            output.Write(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGNocFAAAAIkAOGrWWInAAAAAElFTkSuQmCC"));
        foreach (var pair in maps)
        {
            using var writer = new StreamWriter(zip.CreateEntry(pair.Key).Open(), new UTF8Encoding(false));
            writer.Write(pair.Value);
        }
        return path;
    }

    private static byte[] revision75Bytes(ZipArchiveEntry entry)
    {
        using var input = entry.Open(); using var output = new MemoryStream(); input.CopyTo(output); return output.ToArray();
    }

    private static Beatmap revision75Map(string title, string difficulty)
    {
        var map = new Beatmap { BeatmapInfo = new BeatmapInfo(new ShredRuleset().RulesetInfo) { DifficultyName = difficulty, BeatDivisor = 6 }, GridSize = 8, TimelineZoom = 1.75, Bookmarks = new[] { 2000, 11000 }, AudioLeadIn = 123.25 };
        map.Metadata.Title = title; map.Metadata.TitleUnicode = title + " 漢字";
        map.Metadata.Artist = "Shred regression"; map.Metadata.ArtistUnicode = "Équipe: Shred";
        map.Metadata.Author.Username = "shred-tests"; map.Metadata.AudioFile = "tone.wav"; map.Metadata.BackgroundFile = "bg.png";
        map.Metadata.Source = "Native format regression"; map.Metadata.Tags = "native portable"; map.Metadata.PreviewTime = 4567;
        map.Difficulty.DrainRate = 7;
        map.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
        map.ControlPointInfo.Add(10000.25, new TimingControlPoint { BeatLength = 400, TimeSignature = new TimeSignature(3), OmitFirstBarLine = true });
        map.ControlPointInfo.Add(4000, new EffectControlPoint { ScrollSpeed = 1.5, KiaiMode = true });
        map.ControlPointInfo.Add(12000, new EffectControlPoint { ScrollSpeed = .75 });
        map.HitObjects.AddRange(new[]
        {
            new ShredHitObject { Row = 0, Fret = 1, StartTime = 2000.25, HeadSnapDivisor = 4, Samples = new List<HitSampleInfo>() { new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_NORMAL, volume: 63) } },
            new ShredHitObject { Row = 1, Fret = 3, StartTime = 2500.125, Articulation = ShredPracticeArticulation.HammerPull, HeadSnapDivisor = 6, Samples = new List<HitSampleInfo>() { new HitSampleInfo(HitSampleInfo.HIT_CLAP, HitSampleInfo.BANK_SOFT, volume: 42) } },
            new ShredHitObject { Row = 0, Fret = 5, StartTime = 5000.5, Duration = 1333.125, HeadSnapDivisor = 12, TailSnapDivisor = 8, Samples = new List<HitSampleInfo>() { new HitSampleInfo(HitSampleInfo.HIT_WHISTLE, HitSampleInfo.BANK_DRUM, volume: 27) } },
            new ShredHitObject { Row = 1, Fret = 2, StartTime = 5000.5, Duration = 1500.25, Articulation = ShredPracticeArticulation.HammerPull, HeadSnapDivisor = 12, TailSnapDivisor = 6, Samples = new List<HitSampleInfo>() { new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_NORMAL, volume: 0) } },
            new ShredHitObject { Row = 0, Fret = 0, StartTime = 7000.25, Duration = 750.125, HeadSnapDivisor = 8, TailSnapDivisor = 12, Samples = new List<HitSampleInfo>() { new HitSampleInfo(HitSampleInfo.HIT_FINISH, HitSampleInfo.BANK_SOFT, volume: 43) } },
            new ShredHitObject { Row = 1, Fret = 0, StartTime = 8000.5, Duration = 625.25, Articulation = ShredPracticeArticulation.HammerPull, HeadSnapDivisor = 12, TailSnapDivisor = 6, Samples = new List<HitSampleInfo>() { new HitSampleInfo(HitSampleInfo.HIT_FINISH, HitSampleInfo.BANK_NORMAL, volume: 0) } },
            new ShredHitObject { Row = 1, Fret = 0, StartTime = 11000, Samples = new List<HitSampleInfo>() { new HitSampleInfo(HitSampleInfo.HIT_FINISH, HitSampleInfo.BANK_NORMAL, volume: 58) } },
            new ShredHitObject { Row = 0, Fret = 0, StartTime = 13000.5, Duration = 1111.25, Articulation = ShredPracticeArticulation.Wham, Samples = new List<HitSampleInfo>() { new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_NORMAL, volume: 35), new HitSampleInfo(HitSampleInfo.HIT_CLAP, HitSampleInfo.BANK_DRUM, volume: 29) } },
        });
        return map;
    }
}
