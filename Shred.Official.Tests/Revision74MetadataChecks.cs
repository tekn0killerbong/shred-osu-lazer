using System.IO.Compression;
using System.Text;
using osu.Framework.Allocation;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Overlays;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Shred.Compatibility;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Menu;

internal partial class Revision54EditorRateChecks
{
    private IEnumerator<Func<bool>> runRevision74MetadataSteps()
    {
        yield return () => ScreenStack?.CurrentScreen is MainMenu;
        string path = createFixture();
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            string native;
            using (var reader = new StreamReader(zip.GetEntry("shred.osu")!.Open())) native = reader.ReadToEnd();
            foreach (string difficulty in new[] { "v74-riff", "v74-lead" })
            {
                using var writer = new StreamWriter(zip.CreateEntry(difficulty + ".osu").Open());
                writer.Write(native.Replace("Version:v54-shred", "Version:" + difficulty)
                    .Replace("\n0,0,0", "\n0,1,750"));
            }
        }
        Task import = BeatmapManager.Import(new[] { new ImportTask(File.OpenRead(path), "v74-metadata.osz") });
        yield return () => import.IsCompleted; import.GetAwaiter().GetResult();
        BeatmapInfo current = null;
        yield return () => (current = BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v54-shred"))?.Ruleset.ShortName == "shred"
            && BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v74-riff")?.Ruleset.ShortName == "shred"
            && BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v74-lead")?.Ruleset.ShortName == "shred";
        Guid setId = current.BeatmapSet!.ID;
        var realm = Dependencies.Get<RealmAccess>();
        realm.Write(r =>
        {
            foreach (var b in r.Find<BeatmapSetInfo>(setId)!.Beatmaps)
                b.Metadata.UserTags.Add("individual-" + b.DifficultyName);
        });
        current = BeatmapManager.QueryBeatmap(b => b.ID == current.ID);
        var originals = current.BeatmapSet.Beatmaps.ToDictionary(b => b.ID, b =>
            (b.Hash, b.DifficultyName, b.Ruleset.ShortName, b.Metadata.AudioFile, b.Metadata.Author.Username,
                Geometry: metadataGeometry(BeatmapManager.GetWorkingBeatmap(b, refetch: true).GetPlayableBeatmap(b.Ruleset))));

        // Reproduce the exact operation used by the stock sync button. These
        // native difficulties have never been opened in an EditorBeatmap.
        var legacyTarget = BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v74-riff");
        var legacyWorking = BeatmapManager.GetWorkingBeatmap(legacyTarget, refetch: true);
        bool rejected = false;
        try { BeatmapManager.Save(legacyTarget, legacyWorking.GetPlayableBeatmap(legacyTarget.Ruleset), legacyWorking.Skin, legacyWorking.Storyboard); }
        catch (ArgumentException error) { rejected = error.Message.Contains("legacy beatmap format", StringComparison.Ordinal); }
        check(rejected, "stock metadata sync save rejects native Shred OnlineID before compatibility preparation");
        check(BeatmapManager.QueryBeatmap(b => b.ID == legacyTarget.ID).Hash == originals[legacyTarget.ID].Hash,
            "reproduced failed save does not replace the original file");

        Beatmap.Value = BeatmapManager.GetWorkingBeatmap(current, refetch: true); Ruleset.Value = current.Ruleset;
        ScreenStack.Push(new EditorLoader());
        yield return () => ScreenStack.CurrentScreen is Editor { ReadyForUse: true };
        var editor = (Editor)ScreenStack.CurrentScreen;
        var map = editor.Dependencies.Get<EditorBeatmap>();
        map.BeginChange();
        map.Add(new ShredHitObject { StartTime = 1125.25, Duration = 333.5, Row = 1, Fret = 4,
            Articulation = ShredPracticeArticulation.HammerPull });
        map.EndChange();
        string currentGeometry = metadataGeometry(map);
        editor.Mode.Value = EditorScreenMode.SongSetup;
        yield return () => editor.ChildrenOfType<ShredMetadataSection>().Any(s => s.IsLoaded);
        var section = editor.ChildrenOfType<ShredMetadataSection>().Single();
        var boxes = section.ChildrenOfType<FormTextBox>().ToArray();
        const string newTitle = "Changed title | shared audio";
        const string newArtist = "Changed artist";
        boxes.Single(b => b.Caption.Equals(EditorSetupStrings.Title)).Current.Value = newTitle;
        boxes.Single(b => b.Caption.Equals(EditorSetupStrings.Artist)).Current.Value = newArtist;
        boxes.Single(b => b.Caption.Equals(EditorSetupStrings.Creator)).Current.Value = "current-only creator";
        boxes.Single(b => b.Caption.Equals(BeatmapsetsStrings.ShowInfoSource)).Current.Value = "sync regression";
        boxes.Single(b => b.Caption.Equals(BeatmapsetsStrings.ShowInfoMapperTags)).Current.Value = "metadata regression";
        var sync = section.ChildrenOfType<RoundedButton>().Single();
        var dialogs = editor.Dependencies.Get<IDialogOverlay>();
        sync.TriggerClick();
        yield return () => dialogs.CurrentDialog is SyncMetadataConfirmationDialog { IsLoaded: true };
        dialogs.CurrentDialog.Buttons.Last().TriggerClick();
        yield return () => dialogs.CurrentDialog == null;
        check(BeatmapManager.QueryBeatmap(b => b.ID == legacyTarget.ID).Metadata.Title != newTitle,
            "cancel keeps the stock confirmation and leaves other difficulties unchanged");
        sync.TriggerClick();
        yield return () => dialogs.CurrentDialog is SyncMetadataConfirmationDialog { IsLoaded: true };
        dialogs.CurrentDialog.Buttons.First().TriggerClick();
        yield return () => ScreenStack.CurrentScreen is Editor ready && ready != editor && ready.ReadyForUse;
        var reloaded = (Editor)ScreenStack.CurrentScreen;
        var reloadedMap = reloaded.Dependencies.Get<EditorBeatmap>();
        check(metadataGeometry(reloadedMap) == currentGeometry, "sync saves and reloads all unsaved current note edits");
        check(reloadedMap.BeatmapInfo.BeatmapSet!.ID == setId && reloadedMap.BeatmapInfo.ID == current.ID,
            "sync retains the song and current difficulty identities");

        foreach (var pair in originals)
        {
            var saved = BeatmapManager.QueryBeatmap(b => b.ID == pair.Key);
            var working = BeatmapManager.GetWorkingBeatmap(saved, refetch: true);
            var playable = working.GetPlayableBeatmap(saved.Ruleset);
            check(saved.Metadata.Title == newTitle && saved.Metadata.TitleUnicode == newTitle
                && saved.Metadata.Artist == newArtist && saved.Metadata.ArtistUnicode == newArtist,
                saved.DifficultyName + " persisted title/artist in catalogue");
            check(saved.Metadata.Source == "sync regression" && saved.Metadata.Tags == "metadata regression",
                saved.DifficultyName + " copied common source and tags");
            check(saved.DifficultyName == pair.Value.DifficultyName && saved.Ruleset.ShortName == pair.Value.ShortName
                && saved.Metadata.AudioFile == pair.Value.AudioFile,
                saved.DifficultyName + " preserves difficulty, ruleset and shared audio");
            check(saved.Metadata.Author.Username == (saved.ID == current.ID ? "current-only creator" : pair.Value.Username),
                saved.DifficultyName + " does not sync individual creator identity");
            check(metadataGeometry(playable) == (saved.ID == current.ID ? currentGeometry : pair.Value.Geometry),
                saved.DifficultyName + " retains objects, durations, articulation and samples");
            check(saved.Hash != pair.Value.Hash, saved.DifficultyName + " writes a new metadata-bearing file");
            if (saved.ID != current.ID)
                check(saved.Metadata.UserTags.SequenceEqual(new[] { "individual-" + saved.DifficultyName }),
                    saved.DifficultyName + " preserves individual online user tags");
            using var stream = working.GetStream(saved.File!.File.GetStoragePath());
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string file = reader.ReadToEnd();
            check(file.Contains("Title: " + newTitle, StringComparison.Ordinal)
                && file.Contains("Artist: " + newArtist, StringComparison.Ordinal),
                saved.DifficultyName + " metadata is present in stored file, not just the UI");
            if (saved.Ruleset.ShortName == "shred")
                check(saved.Ruleset.OnlineID == -1 && file.Contains(ShredEditorCodec.Prefix, StringComparison.Ordinal),
                    saved.DifficultyName + " keeps native catalogue identity and lossless note carrier");
        }
        check(realm.Run(r => r.Find<osu.Game.Rulesets.RulesetInfo>("shred")!.OnlineID) == -1,
            "metadata sync never changes the registered Shred ruleset identity");

        // A genuine failure after earlier saves must remain visible, without
        // letting a later Ctrl+S restore stale foreign hashes or metadata.
        var firstTarget = BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v74-riff");
        var failedTarget = BeatmapManager.QueryBeatmap(b => b.DifficultyName == "v74-lead");
        string failedHash = failedTarget.Hash;
        realm.Write(r => r.Find<BeatmapInfo>(failedTarget.ID)!.DifficultyName = "v74-riff");
        reloaded.Mode.Value = EditorScreenMode.SongSetup;
        yield return () => reloaded.ChildrenOfType<ShredMetadataSection>().Any(s => s.IsLoaded);
        section = reloaded.ChildrenOfType<ShredMetadataSection>().Single();
        section.ChildrenOfType<FormTextBox>().Single(b => b.Caption.Equals(EditorSetupStrings.Title)).Current.Value = "Second title";
        dialogs = reloaded.Dependencies.Get<IDialogOverlay>();
        section.ChildrenOfType<RoundedButton>().Single().TriggerClick();
        yield return () => dialogs.CurrentDialog is SyncMetadataConfirmationDialog { IsLoaded: true };
        dialogs.CurrentDialog.Buttons.First().TriggerClick();
        yield return () => dialogs.CurrentDialog == null;
        var firstSaved = BeatmapManager.QueryBeatmap(b => b.ID == firstTarget.ID);
        var failedSaved = BeatmapManager.QueryBeatmap(b => b.ID == failedTarget.ID);
        check(ScreenStack.CurrentScreen == reloaded && firstSaved.Metadata.Title == "Second title"
            && failedSaved.Hash == failedHash && failedSaved.Metadata.Title == newTitle,
            "real duplicate-filename failure leaves already saved targets intact and stops before reload");
        check(reloadedMap.BeatmapInfo.BeatmapSet!.Beatmaps.Single(b => b.ID == firstTarget.ID).Hash == firstSaved.Hash
            && reloadedMap.BeatmapInfo.BeatmapSet.Beatmaps.Single(b => b.ID == failedTarget.ID).Hash == failedHash,
            "failure refreshes the editor set from persisted hashes");
        bool savedCurrent = (bool)typeof(Editor).GetMethod("Save", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(reloaded, null)!;
        check(savedCurrent && BeatmapManager.QueryBeatmap(b => b.ID == firstTarget.ID).Hash == firstSaved.Hash
            && BeatmapManager.QueryBeatmap(b => b.ID == firstTarget.ID).Metadata.Title == "Second title"
            && BeatmapManager.QueryBeatmap(b => b.ID == failedTarget.ID).Hash == failedHash,
            "ordinary save after failed sync cannot revert earlier successful target saves");
        reloaded.Exit();
        yield return () => ScreenStack.CurrentScreen is MainMenu;
    }

    private static string metadataGeometry(IBeatmap beatmap) => string.Join("\n", beatmap.HitObjects.Select(note =>
    {
        string geometry = FormattableString.Invariant($"{note.StartTime:R}|{(note as IHasDuration)?.Duration:R}|{(note as IHasPosition)?.Position}");
        if (note is ShredHitObject shred)
            geometry = FormattableString.Invariant($"{shred.StartTime:R}|{shred.Duration:R}|{shred.Row}|{shred.Fret}|{shred.Articulation}|{shred.HeadSnapDivisor}|{shred.TailSnapDivisor}");
        return geometry + "|" + string.Join(";", ShredEditorCodec.PlayableSamples(note.Samples)
            .Select(sample => $"{sample.Name},{sample.Bank},{sample.Suffix},{sample.Volume},{sample.EditorAutoBank},{sample.UseBeatmapSamples}"));
    }));
}
