#if SHRED_OFFICIAL
using System;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Shred.Beatmaps;
using Realms;

namespace osu.Game.Rulesets.Shred.Compatibility
{
    // The file remains the native Shred export. Only its local catalogue identity changes.
    public static class ShredNativeIdentity
    {
        public sealed class Selection
        {
            public Guid ID { get; }
            public string Hash { get; }
            public string OriginalRuleset { get; }
            internal BeatmapInfo DecodedInfo { get; }
            internal Selection(BeatmapInfo info, IBeatmap decoded)
            {
                ID = info.ID;
                Hash = info.Hash;
                OriginalRuleset = info.Ruleset.ShortName;
                DecodedInfo = new BeatmapInfo
                {
                    DifficultyName = decoded.BeatmapInfo.DifficultyName,
                    Metadata = decoded.Metadata.DeepClone()
                };
                DecodedInfo.UpdateStatisticsFromBeatmap(decoded);
            }
        }

        public static IBeatmap ReadVerifiedSource(WorkingBeatmap working)
        {
            // WorkingBeatmap returns an empty fallback on a missing/failed file.
            // It must never be mistaken for a successfully checked empty map.
            var decoded = working.Beatmap;
            if (decoded == null || string.IsNullOrEmpty(working.BeatmapInfo.Path)
                || string.IsNullOrEmpty(decoded.BeatmapInfo.Hash) || decoded.BeatmapInfo.Hash != working.BeatmapInfo.Hash)
                throw new InvalidOperationException("The original beatmap file could not be read. Select the beatmap again after importing it.");
            return decoded;
        }

        public static Selection Validate(BeatmapInfo info, IBeatmap decoded)
        {
            if (info.Ruleset.ShortName is not ("osu" or "mania" or "shred"))
                throw new InvalidOperationException("Select an authored Shred map classified as standard, mania or Shred.");
            if (string.IsNullOrEmpty(info.Hash) || !ShredAutoImport.IsAuthored(decoded))
                throw new InvalidOperationException("This map does not contain verifiable native Shred data.");
            var converter = new ShredRuleset().CreateBeatmapConverter(decoded);
            if (!converter.CanConvert() || converter.Convert().HitObjects.Count != decoded.HitObjects.Count)
                throw new InvalidOperationException("The Shred data could not be read completely.");
            return new Selection(info, decoded);
        }

        // Called inside RealmAccess.Write. No file, score, collection, or global ruleset is rewritten.
        public static void ApplyInTransaction(Realm realm, Selection selection, bool native)
        {
            if (!realm.IsInTransaction) throw new InvalidOperationException("A transaction is required.");
            var live = realm.Find<BeatmapInfo>(selection.ID) ?? throw new InvalidOperationException("Beatmap not found.");
            if (live.Hash != selection.Hash || live.Ruleset.ShortName != selection.OriginalRuleset)
                throw new InvalidOperationException("The beatmap changed. Select it again.");
            string targetName = native ? "shred" : "osu";
            var target = realm.Find<RulesetInfo>(targetName);
            if (target == null || !target.Available || target.OnlineID != (native ? -1 : 0))
                throw new InvalidOperationException("The target ruleset is unavailable.");
            bool changed = live.Ruleset.ShortName != targetName;
            if (changed) live.Ruleset = target;
            if (native) changed |= repairMissingCatalogueData(live, selection.DecodedInfo);
            if (changed) live.StarRating = -1;
            if (native && NeedsRepresentativeRepair(live))
            {
                // osu! takes the set title from its first difficulty. A genuine
                // unnamed standard template must not hide the authored Shred map.
                // Keep that template and every file; only change the representative.
                live.BeatmapSet.Beatmaps.Remove(live);
                live.BeatmapSet.Beatmaps.Insert(0, live);
            }
        }

        public static bool IsUnnamedEmpty(BeatmapInfo info)
            => info != null && info.TotalObjectCount == 0
                && string.IsNullOrWhiteSpace(info.Metadata.Title)
                && string.IsNullOrWhiteSpace(info.Metadata.TitleUnicode)
                && string.IsNullOrWhiteSpace(info.Metadata.Artist)
                && string.IsNullOrWhiteSpace(info.Metadata.ArtistUnicode)
                && string.IsNullOrWhiteSpace(info.Metadata.Author.Username)
                && string.IsNullOrWhiteSpace(info.DifficultyName);

        public static bool NeedsRepresentativeRepair(BeatmapInfo info)
            => info?.Ruleset.ShortName == "shred"
                && !string.IsNullOrWhiteSpace(info.Metadata.Title)
                && !string.IsNullOrWhiteSpace(info.Metadata.Artist)
                && IsUnnamedEmpty(info.BeatmapSet?.Beatmaps.FirstOrDefault());

        private static bool repairMissingCatalogueData(BeatmapInfo live, BeatmapInfo source)
        {
            bool changed = false;
            var metadata = live.Metadata.DeepClone();
            foreach (string tag in live.Metadata.UserTags) metadata.UserTags.Add(tag);
            var original = source.Metadata;
            string fill(string value, string recovered)
            {
                if (!string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(recovered)) return value;
                changed = true;
                return recovered;
            }
            metadata.Title = fill(metadata.Title, original.Title);
            if (metadata.Title == original.Title)
                metadata.TitleUnicode = fill(metadata.TitleUnicode, original.TitleUnicode);
            metadata.Artist = fill(metadata.Artist, original.Artist);
            if (metadata.Artist == original.Artist)
                metadata.ArtistUnicode = fill(metadata.ArtistUnicode, original.ArtistUnicode);
            metadata.Source = fill(metadata.Source, original.Source);
            metadata.Tags = fill(metadata.Tags, ShredAutoImport.WithoutTag(original.Tags));
            metadata.AudioFile = fill(metadata.AudioFile, original.AudioFile);
            metadata.BackgroundFile = fill(metadata.BackgroundFile, original.BackgroundFile);
            if (string.IsNullOrWhiteSpace(metadata.Author.Username) && !string.IsNullOrWhiteSpace(original.Author.Username))
            {
                metadata.Author = original.Author.DeepClone();
                changed = true;
            }
            // Do not mutate a metadata record that may be shared with another difficulty.
            if (changed) live.Metadata = metadata;
            live.DifficultyName = fill(live.DifficultyName, source.DifficultyName);
            if (live.TotalObjectCount <= 0 && source.TotalObjectCount > 0)
            {
                live.TotalObjectCount = source.TotalObjectCount;
                live.EndTimeObjectCount = source.EndTimeObjectCount;
                changed = true;
            }
            else if (live.EndTimeObjectCount < 0 && source.EndTimeObjectCount >= 0)
            {
                live.EndTimeObjectCount = source.EndTimeObjectCount;
                changed = true;
            }
            if (live.Length <= 0 && source.Length > 0 && double.IsFinite(source.Length))
            {
                live.Length = source.Length;
                changed = true;
            }
            if (live.BPM <= 0 && source.BPM > 0 && double.IsFinite(source.BPM))
            {
                live.BPM = source.BPM;
                changed = true;
            }
            return changed;
        }
    }
}
#endif
