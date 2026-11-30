#if SHRED_OFFICIAL
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.IO;
using osu.Game.Overlays.Notifications;
using Decoder = osu.Game.Beatmaps.Formats.Decoder;

namespace osu.Game.Rulesets.Shred.Compatibility
{
    // Lazer's .olz exporter normally copies stored files unchanged. Older Shred
    // files can still use legacy carriers internally, so export them through the
    // native codec too. All other maps and resources keep the stock copy path.
    public sealed class ShredNativeExport : BeatmapExporter
    {
        public ShredNativeExport(Storage storage) : base(storage) { }

        public static void Install(BeatmapManager manager, Storage storage)
        {
            try
            {
                var field = typeof(BeatmapManager).GetField("beatmapExporter", BindingFlags.Instance | BindingFlags.NonPublic);
                if (field?.GetValue(manager) is BeatmapExporter current && current.GetType() == typeof(BeatmapExporter))
                    field.SetValue(manager, new ShredNativeExport(storage) { PostNotification = current.PostNotification });
            }
            catch (Exception e)
            {
                Logger.Log($"Shred native archive export integration unavailable: {e.Message}", LoggingTarget.Runtime, LogLevel.Important);
            }
        }

        public override void ExportToStream(BeatmapSetInfo model, Stream outputStream, ProgressNotification notification, CancellationToken cancellationToken = default)
            => base.ExportToStream(ShredNativeExportContents.WithRepresentativeFirst(model), outputStream, notification, cancellationToken);

        protected override Stream GetFileContents(BeatmapSetInfo model, INamedFileUsage file)
        {
            var original = base.GetFileContents(model, file);
            if (original == null || !model.Beatmaps.Any(b => b.Hash == file.File.Hash && b.Ruleset.ShortName == "shred"))
                return original;
            using (original)
                return ShredNativeExportContents.Encode(original);
        }
    }

    internal static class ShredNativeExportContents
    {
        public static Stream Encode(Stream original)
        {
            using var sourceReader = new StreamReader(original, Encoding.UTF8, true, 1024, leaveOpen: true);
            string source = sourceReader.ReadToEnd();
            using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(source));
            using var reader = new LineBufferedReader(bytes);
            var beatmap = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);

            // The codec handles both native objects and verified historical
            // carriers without converting, snapping or deduplicating the map.
            // Embedded storyboard/skin sections are retained by the source
            // overload, including across subsequent native re-exports.
            string native = ShredNativeFormat.Encode(beatmap, source);
            return new MemoryStream(Encoding.UTF8.GetBytes(native));
        }

        public static BeatmapSetInfo WithRepresentativeFirst(BeatmapSetInfo model)
        {
            var firstFile = model.Files.FirstOrDefault(f => f.Filename.EndsWith(".osu", StringComparison.OrdinalIgnoreCase));
            var firstMap = model.Beatmaps.FirstOrDefault(b => b.Hash == firstFile?.File.Hash);
            var representative = model.Beatmaps.FirstOrDefault(b => b.Ruleset.ShortName == "shred"
                && !string.IsNullOrWhiteSpace(b.Metadata.Title) && !string.IsNullOrWhiteSpace(b.Metadata.Artist));
            if (firstMap == null || representative == null || !ShredNativeIdentity.IsUnnamedEmpty(firstMap))
                return model;

            // Import derives the set title from the first .osu entry. Retain an
            // unnamed starter difficulty, but let the authored Shred difficulty
            // represent this archive. The catalogue and source lists stay intact.
            var export = new BeatmapSetInfo(model.Beatmaps)
            {
                ID = model.ID,
                OnlineID = model.OnlineID,
                Hash = model.Hash
            };
            foreach (var file in model.Files.OrderByDescending(f => f.File.Hash == representative.Hash))
                export.Files.Add(file);
            return export;
        }
    }
}
#endif
