using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Shred;
using osu.Game.Rulesets.Shred.Beatmaps;
using osu.Game.Rulesets.Shred.Compatibility;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Scoring;
using Realms;

internal static class Revision74NativeRecoveryChecks
{
    public static void Run()
    {
        string directory = Path.Combine(Path.GetTempPath(), "shred-recovery-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        var configuration = new RealmConfiguration(Path.Combine(directory, "recovery.realm"));
        try
        {
            using var realm = Realm.GetInstance(configuration);
            var standard = new osu.Game.Rulesets.Osu.OsuRuleset().RulesetInfo;
            var mania = new osu.Game.Rulesets.Mania.ManiaRuleset().RulesetInfo;
            var shred = new ShredRuleset().RulesetInfo;
            realm.Write(() => { realm.Add(standard); realm.Add(mania); realm.Add(shred); });

            foreach (var ruleset in new[] { standard, mania, shred })
            {
                var source = sourceBeatmap();
                var info = new BeatmapInfo
                {
                    Ruleset = ruleset,
                    Hash = "original-hash-" + ruleset.ShortName,
                    MD5Hash = "original-md5-" + ruleset.ShortName,
                    TotalObjectCount = 0,
                    EndTimeObjectCount = 0,
                    Length = 0,
                    BPM = 97,
                    StarRating = 0
                };
                info.Difficulty.CircleSize = ruleset.ShortName == "osu" ? 10 : 12;
                info.Metadata.BackgroundFile = "existing-background.png";
                info.Metadata.PreviewTime = 12345;
                info.Metadata.UserTags.Add("preserve-user-tag");
                var set = new BeatmapSetInfo();
                info.BeatmapSet = set;
                set.Beatmaps.Add(info);
                var score = new ScoreInfo(info, shred) { TotalScore = 456789 };
                var collection = new BeatmapCollection("saved collection", new[] { info.MD5Hash });
                realm.Write(() => { realm.Add(set); realm.Add(score); realm.Add(collection); });
                var selection = ShredNativeIdentity.Validate(info, source);
                realm.Write(() => ShredNativeIdentity.ApplyInTransaction(realm, selection, true));

                check(info.Ruleset.ShortName == "shred", ruleset.ShortName + " carrier receives native identity");
                check(info.Metadata.Title == "Source title" && info.Metadata.Artist == "Source artist"
                    && info.Metadata.Author.Username == "Source mapper" && info.DifficultyName == "Riff",
                    "blank imported catalogue metadata is recovered from decoded source");
                check(set.Metadata.Title == "Source title", "song-select set metadata sees repaired difficulty metadata");
                check(info.TotalObjectCount == 2 && info.EndTimeObjectCount == 1 && info.Length == 1500,
                    "empty imported object statistics are recovered, including sustain length");
                check(info.BPM == 97 && info.Metadata.BackgroundFile == "existing-background.png"
                    && info.Metadata.PreviewTime == 12345 && info.Metadata.UserTags.SequenceEqual(new[] { "preserve-user-tag" }),
                    "existing catalogue information and user tags are preserved");
                check(info.Hash == "original-hash-" + ruleset.ShortName && info.MD5Hash == "original-md5-" + ruleset.ShortName
                    && score.BeatmapInfo.ID == info.ID && score.TotalScore == 456789
                    && collection.BeatmapMD5Hashes.Single() == info.MD5Hash && info.BeatmapSet.ID == set.ID,
                    "source hashes, scores, collections and set identity remain unchanged");
                check(source.Metadata.Title == "Source title" && source.HitObjects.Count == 2,
                    "recovery leaves authoritative source objects and metadata unchanged");

                realm.Write(() =>
                {
                    info.Metadata.Title = "My edited title";
                    info.Metadata.Artist = "My edited artist";
                    info.Metadata.Author.Username = "My edited mapper";
                    info.DifficultyName = "My edited difficulty";
                    info.Metadata.TitleUnicode = "";
                });
                var again = ShredNativeIdentity.Validate(info, source);
                realm.Write(() => ShredNativeIdentity.ApplyInTransaction(realm, again, true));
                check(info.Metadata.Title == "My edited title" && info.Metadata.Artist == "My edited artist"
                    && info.Metadata.Author.Username == "My edited mapper" && info.DifficultyName == "My edited difficulty"
                    && info.Metadata.TitleUnicode == "",
                    "native recovery never overwrites non-empty metadata edits");

                var restore = ShredNativeIdentity.Validate(info, source);
                realm.Write(() =>
                {
                    ShredNativeIdentity.ApplyInTransaction(realm, restore, false);
                    ShredAutoImport.SetManualChoice(realm, info, false);
                });
                check(ShredAutoImport.IsSuppressed(realm, info), "manual standard choice remains suppressed for the same hash");
                realm.Write(() => info.Hash += "-new-file");
                check(!ShredAutoImport.IsSuppressed(realm, info), "a changed source file is eligible for verification again");
                rejects(() => realm.Write(() => ShredNativeIdentity.ApplyInTransaction(realm, again, true)),
                    "stale classification snapshot is rejected");
            }

            // Exact archive layout reported by the user: a real blank standard
            // template followed by a complete authored difficulty sharing its audio.
            var placeholder = new BeatmapInfo { Ruleset = standard, Hash = "template-source", TotalObjectCount = 0 };
            placeholder.Metadata.AudioFile = "audio.mp3";
            placeholder.Metadata.BackgroundFile = "bg.png";
            var authored = new BeatmapInfo { Ruleset = mania, Hash = "authored-source", Metadata = sourceBeatmap().Metadata.DeepClone(), DifficultyName = "Absolute" };
            var mixedSet = new BeatmapSetInfo();
            placeholder.BeatmapSet = mixedSet;
            authored.BeatmapSet = mixedSet;
            mixedSet.Beatmaps.Add(placeholder);
            mixedSet.Beatmaps.Add(authored);
            realm.Write(() => realm.Add(mixedSet));
            check(ShredNativeIdentity.IsUnnamedEmpty(placeholder) && mixedSet.Metadata.Title == "",
                "unnamed standard companion reproduces the blank song-select title");
            var nativeSelection = ShredNativeIdentity.Validate(authored, sourceBeatmap());
            realm.Write(() => ShredNativeIdentity.ApplyInTransaction(realm, nativeSelection, true));
            check(mixedSet.Beatmaps.First().ID == authored.ID && mixedSet.Metadata.Title == "Source title"
                && mixedSet.Beatmaps.Count == 2 && mixedSet.Beatmaps[1].ID == placeholder.ID,
                "verified native difficulty becomes representative without removing the template");
            check(placeholder.Ruleset.ShortName == "osu" && placeholder.Hash == "template-source"
                && placeholder.TotalObjectCount == 0 && placeholder.Metadata.Title == ""
                && placeholder.Metadata.AudioFile == "audio.mp3" && placeholder.Metadata.BackgroundFile == "bg.png",
                "real blank standard template retains its identity, metadata and resources");
            realm.Write(() =>
            {
                mixedSet.Beatmaps.Remove(placeholder);
                mixedSet.Beatmaps.Insert(0, placeholder);
            });
            check(ShredNativeIdentity.NeedsRepresentativeRepair(authored),
                "already classified native map can repair an older set representative at startup");
            var alreadyNative = ShredNativeIdentity.Validate(authored, sourceBeatmap());
            realm.Write(() => ShredNativeIdentity.ApplyInTransaction(realm, alreadyNative, true));
            check(mixedSet.Beatmaps.First().ID == authored.ID, "same-ruleset classification repairs representative too");
            realm.Write(() =>
            {
                placeholder.Metadata.Title = "An intentional separate standard difficulty";
                mixedSet.Beatmaps.Remove(placeholder);
                mixedSet.Beatmaps.Insert(0, placeholder);
            });
            check(!ShredNativeIdentity.NeedsRepresentativeRepair(authored), "named standard representative is left alone");

            var merelyUnknownCount = new BeatmapInfo { TotalObjectCount = -1 };
            check(!ShredNativeIdentity.IsUnnamedEmpty(merelyUnknownCount), "unknown object count cannot prove an empty template");
            var unicodeOnly = new BeatmapInfo { TotalObjectCount = 0 };
            unicodeOnly.Metadata.TitleUnicode = "タイトル";
            check(!ShredNativeIdentity.IsUnnamedEmpty(unicodeOnly), "Unicode-only title is not an unnamed template");

            foreach (var ruleset in new[] { standard, mania })
            {
                var info = new BeatmapInfo { Ruleset = ruleset, Hash = "ordinary" };
                info.Difficulty.CircleSize = 12;
                var ordinary = new Beatmap();
                ordinary.Difficulty.CircleSize = 12;
                rejects(() => ShredNativeIdentity.Validate(info, ordinary), "CS12 alone cannot classify an ordinary map as Shred");
                var mixed = sourceBeatmap();
                mixed.HitObjects.Add(new osu.Game.Rulesets.Osu.Objects.HitCircle { StartTime = 3000 });
                rejects(() => ShredNativeIdentity.Validate(info, mixed), "partially native data is not reclassified");
            }
            var missing = new FlatWorkingBeatmap(new Beatmap());
            rejects(() => ShredNativeIdentity.ReadVerifiedSource(missing), "empty fallback from an unavailable source remains retryable");
            check(!ShredAutoImport.IsAuthored(null), "failed decoder result is not authored Shred data");
        }
        finally
        {
            Realm.DeleteRealm(configuration);
            Directory.Delete(directory, true);
        }
    }

    private static Beatmap sourceBeatmap()
    {
        var beatmap = new Beatmap();
        beatmap.Metadata.Title = "Source title";
        beatmap.Metadata.TitleUnicode = "Source unicode title";
        beatmap.Metadata.Artist = "Source artist";
        beatmap.Metadata.ArtistUnicode = "Source unicode artist";
        beatmap.Metadata.Author.Username = "Source mapper";
        beatmap.Metadata.AudioFile = "audio.mp3";
        beatmap.Metadata.BackgroundFile = "source-background.png";
        beatmap.Metadata.Source = "Source attribution";
        beatmap.Metadata.Tags = "authored " + ShredAutoImport.Tag;
        beatmap.BeatmapInfo.DifficultyName = "Riff";
        beatmap.HitObjects.Add(ShredCarrierNote.From(new ShredHitObject { StartTime = 1000, Row = 0, Fret = 1 }));
        beatmap.HitObjects.Add(ShredCarrierNote.From(new ShredHitObject { StartTime = 2000, Duration = 500, Row = 1, Fret = 3 }));
        return beatmap;
    }

    private static void rejects(Action action, string message)
    {
        try { action(); }
        catch (InvalidOperationException) { check(true, message); return; }
        throw new Exception(message);
    }

    private static void check(bool success, string message)
    {
        if (!success) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }
}
