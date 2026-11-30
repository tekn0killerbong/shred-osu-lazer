#if SHRED_OFFICIAL
using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Setup;

namespace osu.Game.Rulesets.Shred.Compatibility
{
    // Keep the stock metadata controls, bindings and confirmation dialog. The
    // native sync action bypasses Shred's editor processor for other difficulties,
    // so those save copies need the same lossless carrier as a normal editor save.
    public partial class ShredMetadataSection : MetadataSection
    {
        [Resolved]
        private BeatmapManager manager { get; set; }

        [Resolved(canBeNull: true)]
        private Editor editor { get; set; }

        [Resolved(canBeNull: true)]
        private IDialogOverlay dialogs { get; set; }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            Children.OfType<RoundedButton>().Single().Action = () =>
                dialogs?.Push(new SyncMetadataConfirmationDialog(syncMetadata));
        }

        private void syncMetadata()
        {
            // Query one fresh, detached set for the whole operation. Saving a
            // difficulty copies the entire set back to Realm; stale independent
            // snapshots could undo a previous difficulty's metadata or file hash.
            var set = manager.QueryBeatmap(b => b.ID == Beatmap.BeatmapInfo.ID)?.BeatmapSet;
            if (set == null || set.Beatmaps.Count <= 1) return;
            var source = Beatmap.Metadata.DeepClone();
            foreach (var target in set.Beatmaps)
            {
                if (target.ID == Beatmap.BeatmapInfo.ID) continue;
                try
                {
                    var working = manager.GetWorkingBeatmap(target, refetch: true);
                    var sourceMap = target.Ruleset.ShortName == "shred"
                        ? ShredNativeIdentity.ReadVerifiedSource(working)
                        : null;
                    var content = working.GetPlayableBeatmap(target.Ruleset);
                    if (target.Ruleset.ShortName == "shred")
                    {
                        if (content.HitObjects.Count != sourceMap!.HitObjects.Count)
                            throw new InvalidOperationException("The Shred difficulty could not be decoded without changing its objects.");
                        // Do not change the registered ruleset or share its
                        // writable mode with another difficulty or live session.
                        target.Ruleset = target.Ruleset.Clone();
                        target.Ruleset.OnlineID = 3;
                        foreach (var note in content.HitObjects.Cast<ShredHitObject>())
                            ShredEditorCodec.Synchronise(note);
                    }
                    var targetMetadata = target.Metadata;
                    target.Metadata = targetMetadata.DeepClone();
                    foreach (string tag in targetMetadata.UserTags)
                        target.Metadata.UserTags.Add(tag);
                    target.Metadata.ArtistUnicode = source.ArtistUnicode;
                    target.Metadata.Artist = source.Artist;
                    target.Metadata.TitleUnicode = source.TitleUnicode;
                    target.Metadata.Title = source.Title;
                    target.Metadata.Source = source.Source;
                    target.Metadata.Tags = ShredAutoImport.WithoutTag(source.Tags);
                    if (target.Ruleset.ShortName == "shred")
                        ShredNativeAuxiliary.RestoreSkin(working);
                    manager.Save(target, content, working.Skin, working.Storyboard);
                }
                catch (Exception error)
                {
                    // Earlier difficulties may already have saved. Retain their
                    // authoritative file hashes if the user later saves this
                    // editor after a genuine failure in another difficulty.
                    var persisted = manager.QueryBeatmap(b => b.ID == Beatmap.BeatmapInfo.ID)?.BeatmapSet;
                    if (persisted != null) attachCurrentEditor(persisted);
                    Logger.Error(error, $"Failed to sync metadata to {target.GetDisplayTitle()}");
                    return;
                }
            }

            // The final normal editor save must use the updated paths/hashes of
            // every other difficulty, while retaining all unsaved current edits.
            attachCurrentEditor(set);
            editor?.SaveAndReload(withDialog: false);
        }

        private void attachCurrentEditor(BeatmapSetInfo set)
        {
            var current = Beatmap.BeatmapInfo;
            for (int i = 0; i < set.Beatmaps.Count; i++)
            {
                if (set.Beatmaps[i].ID != current.ID) continue;
                set.Beatmaps[i] = current;
                current.BeatmapSet = set;
                break;
            }
        }
    }
}
#endif
