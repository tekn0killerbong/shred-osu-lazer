#if SHRED_OFFICIAL
using System;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Threading;
using osu.Game.Overlays.Notifications;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Extensions;

namespace osu.Game.Rulesets.Shred.Compatibility
{
    // The official manager does not expose an exporter registration API. Replace
    // only its stock exporters, retaining the stock UI, archive handling, naming,
    // notifications and standard-ruleset paths. Shred uses the same native file
    // contents in .osz, .olz and individual .osu exports.
    public sealed class ShredLegacyExport : LegacyBeatmapExporter
    {
        public ShredLegacyExport(Storage storage) : base(storage) { }

        public static void Install(BeatmapManager manager, Storage storage)
        {
            var field = typeof(BeatmapManager).GetField("legacyBeatmapExporter", BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                if (field?.GetValue(manager) is LegacyBeatmapExporter current && current.GetType() == typeof(LegacyBeatmapExporter))
                    field.SetValue(manager, new ShredLegacyExport(storage) { PostNotification = current.PostNotification });
            }
            catch (Exception e)
            {
                Logger.Log($"Shred export integration unavailable: {e.Message}", LoggingTarget.Runtime, LogLevel.Important);
            }
            ShredNativeExport.Install(manager, storage);
        }

        public override void ExportToStream(BeatmapSetInfo model, Stream outputStream, ProgressNotification notification, CancellationToken cancellationToken = default)
        {
            base.ExportToStream(ShredNativeExportContents.WithRepresentativeFirst(model), outputStream, notification, cancellationToken);
        }

        protected override Stream GetFileContents(BeatmapSetInfo model, INamedFileUsage file)
        {
            if (!model.Beatmaps.Any(b => b.Hash == file.File.Hash && b.Ruleset.ShortName == "shred"))
                return base.GetFileContents(model, file);

            // Read directly from storage: the stock exporter always invokes a
            // legacy decoder and applies stable rounding before returning data.
            // Neither operation belongs on a native Shred difficulty.
            using var original = UserFileStorage.GetStream(file.File.GetStoragePath());
            if (original == null)
                return null;
            return ShredNativeExportContents.Encode(original);
        }
    }
}
#endif
