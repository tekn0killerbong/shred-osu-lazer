#if SHRED_OFFICIAL
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using osu.Framework.Extensions;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.Database;
using osu.Game.IO;
using osu.Game.IO.Archives;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Storyboards;
using osu.Game.Utils;
using Realms;
using Decoder = osu.Game.Beatmaps.Formats.Decoder;

namespace osu.Game.Rulesets.Shred.Compatibility
{
    /// <summary>
    /// Adds native Shred files to the manager's existing import pipeline. Ordinary
    /// archives, notifications, updates, external editing and transactions retain
    /// the stock implementation. No numeric custom-ruleset ID is used for routing.
    /// </summary>
    public sealed class ShredNativeImport : BeatmapImporter
    {
        private readonly ConditionalWeakTable<BeatmapSetInfo, PreparedArchive> preparedArchives = new();

        public override IEnumerable<string> HandledExtensions => base.HandledExtensions.Concat(new[] { ".osu" });

        public ShredNativeImport(Storage storage, RealmAccess realm)
            : base(storage, realm)
        {
        }

        /// <summary>
        /// The official client can start a command-line import before loading
        /// custom ruleset drawables. That already-running stock importer must
        /// reject native files rather than looking up the shared custom ID -1.
        /// Native working-beatmap loads and our prepared imports are unaffected.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void GuardStockImport()
        {
            foreach (var frame in new StackTrace().GetFrames())
            {
                var method = frame.GetMethod();
                if (method?.DeclaringType == typeof(BeatmapImporter) && method.Name == nameof(Populate))
                    throw new InvalidDataException("Shred is still loading. Import this beatmap again once the main menu is visible. The original file has been preserved.");
            }
        }

        public static bool Install(BeatmapManager manager, Storage storage, RealmAccess realm)
        {
            var field = typeof(BeatmapManager).GetField("beatmapImporter", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field?.GetValue(manager) is ShredNativeImport)
                return true;

            // Replacing an importer owned by another plugin would discard its
            // behaviour. Refuse rather than creating a second archive handler.
            if (field?.GetValue(manager) is not BeatmapImporter current || current.GetType() != typeof(BeatmapImporter))
            {
                Logger.Log("Shred native import is unavailable: the beatmap importer is not the stock importer.", LoggingTarget.Runtime, LogLevel.Important);
                return false;
            }

            try
            {
                var process = typeof(BeatmapImporter).GetProperty(nameof(ProcessBeatmap))
                    ?? throw new MissingMemberException(nameof(BeatmapImporter), nameof(ProcessBeatmap));
                var replacement = new ShredNativeImport(storage, realm)
                {
                    ProcessBeatmap = (ProcessBeatmapDelegate?)process.GetValue(current),
                    PresentImport = current.PresentImport,
                    PostNotification = current.PostNotification,
                    PauseImports = current.PauseImports,
                };
                field.SetValue(manager, replacement);
                return true;
            }
            catch (Exception ex)
            {
                Logger.Log($"Shred native import integration unavailable: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
                return false;
            }
        }

        protected override bool ShouldDeleteArchive(string path)
            => !Path.GetExtension(path).Equals(".osu", StringComparison.OrdinalIgnoreCase) && base.ShouldDeleteArchive(path);

        protected override BeatmapSetInfo? CreateModel(ArchiveReader reader, ImportParameters parameters)
        {
            var model = base.CreateModel(reader, parameters);
            if (model == null)
                return null;

            // Decode all difficulties before the stock importer can write files
            // or catalogue records. A malformed native difficulty rejects the
            // whole set; it cannot silently turn into an empty standard map.
            var prepared = prepare(reader);
            if (prepared != null)
                preparedArchives.Add(model, prepared);
            return model;
        }

        public override Live<BeatmapSetInfo>? ImportModel(BeatmapSetInfo item, ArchiveReader? archive = null,
                                                         ImportParameters parameters = default, CancellationToken cancellationToken = default)
        {
            if (archive == null)
                return base.ImportModel(item, null, parameters, cancellationToken);

            // ImportModel is also used directly by the editor and external edit
            // operations, bypassing CreateModel.
            if (!preparedArchives.TryGetValue(item, out var prepared))
            {
                prepared = prepare(archive);
                if (prepared != null)
                    preparedArchives.Add(item, prepared);
            }

            if (prepared != null && archive is SingleFileArchiveReader)
            {
                using var source = archive.GetStream(archive.Filenames.Single());
                if (source is FileStream file)
                {
                    using var resources = new StandaloneArchive(archive, file.Name, prepared.Difficulties.Single().Map);
                    return base.ImportModel(item, resources, parameters, cancellationToken);
                }
            }

            return base.ImportModel(item, archive, parameters, cancellationToken);
        }

        protected override void Populate(BeatmapSetInfo set, ArchiveReader? archive, Realm realm, CancellationToken cancellationToken = default)
        {
            if (archive == null || !preparedArchives.TryGetValue(set, out var prepared))
            {
                base.Populate(set, archive, realm, cancellationToken);
                return;
            }

            var difficulties = new List<BeatmapInfo>();
            foreach (var source in prepared.Difficulties)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (difficulties.Any(b => b.Hash == source.Hash))
                    continue;

                var decoded = source.Map;
                var decodedInfo = decoded.BeatmapInfo;
                RulesetInfo? ruleset;
                bool native = ShredNativeFormat.IsNative(decoded);
                if (native)
                {
                    ruleset = realm.Find<RulesetInfo>("shred");
                    if (ruleset?.Available != true)
                        throw new InvalidDataException("This beatmap requires the Shred ruleset. Install Shred and restart osu!lazer before importing it.");
                }
                else if (decodedInfo.Ruleset.OnlineID < 0)
                {
                    // Different custom rulesets commonly share OnlineID -1.
                    // Preserve their own identities in a mixed archive.
                    ruleset = realm.Find<RulesetInfo>(decodedInfo.Ruleset.ShortName);
                }
                else
                    ruleset = realm.All<RulesetInfo>().FirstOrDefault(r => r.OnlineID == decodedInfo.Ruleset.OnlineID);

                if (ruleset?.Available != true)
                {
                    Logger.Log($"Skipping import of {source.Filename} due to missing local ruleset {decodedInfo.Ruleset.ShortName}.", LoggingTarget.Database);
                    continue;
                }

                // Detached copies follow stock import semantics; decoded data
                // must never attach a new RulesetInfo object to Realm.
                var difficulty = decodedInfo.Difficulty.Clone();
                var metadata = decoded.Metadata.DeepClone();
                difficulties.Add(new BeatmapInfo(ruleset, difficulty, metadata)
                {
                    Hash = source.Hash,
                    MD5Hash = source.MD5Hash,
                    DifficultyName = decodedInfo.DifficultyName,
                    OnlineID = decodedInfo.OnlineID,
                    BeatDivisor = decodedInfo.BeatDivisor,
                    EndTimeObjectCount = decoded.HitObjects.Count(h => h is IHasDuration duration && (!native || duration.Duration > 0)),
                    TotalObjectCount = decoded.HitObjects.Count,
                });
            }

            if (difficulties.Count == 0)
                throw new InvalidDataException("No valid beatmap files found in the beatmap archive.");

            foreach (var difficulty in difficulties)
                set.Beatmaps.Add(difficulty);

            // Stock Populate attaches the set, validates online IDs, and retains
            // future stock checks. null prevents a second numeric-ID decode.
            base.Populate(set, null, realm, cancellationToken);
            if (archive is DirectoryArchiveReader directory)
            {
                set.DateAdded = prepared.Difficulties.Min(d => (DateTimeOffset)File.GetLastWriteTimeUtc(directory.GetFullPath(d.Filename)));
            }
        }

        private static PreparedArchive? prepare(ArchiveReader archive)
        {
            var filenames = archive.Filenames.ToArray();
            string prefix = filenames.GetCommonPrefix();
            if (!(prefix.EndsWith('/') || prefix.EndsWith('\\')))
                prefix = string.Empty;
            string[] names = filenames.Where(n => isDifficulty(n.Substring(prefix.Length))).ToArray();
            bool hasNative = false;
            foreach (string name in names)
            {
                using var stream = archive.GetStream(name);
                using var reader = new StreamReader(stream);
                // Legacy maps never need the native JSON probe.
                while (reader.Peek() >= 0 && char.IsWhiteSpace((char)reader.Peek()))
                    reader.Read();
                if (reader.Peek() == '{' && ShredNativeFormat.IsNative(reader.ReadToEnd()))
                {
                    hasNative = true;
                    break;
                }
            }

            if (!hasNative)
                return null;

            var difficulties = new List<PreparedDifficulty>();
            foreach (string name in names)
            {
                using var stream = archive.GetStream(name);
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                memory.Position = 0;
                using var reader = new LineBufferedReader(memory, true);
                if (reader.PeekLine() == null)
                    continue;
                var decoded = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
                difficulties.Add(new PreparedDifficulty(name, decoded, memory.ComputeSHA2Hash(), memory.ComputeMD5Hash()));
            }

            return new PreparedArchive(difficulties);
        }

        private static bool isDifficulty(string name)
            => !name.Replace('\\', '/').Contains('/') && name.EndsWith(".osu", StringComparison.OrdinalIgnoreCase);

        private sealed record PreparedDifficulty(string Filename, IBeatmap Map, string Hash, string MD5Hash);
        private sealed record PreparedArchive(IReadOnlyList<PreparedDifficulty> Difficulties);

        /// <summary>
        /// A standalone .osu may reference sibling media, but importing it is not
        /// permission to crawl its directory. Only explicit media paths inside
        /// that directory are included, with traversal and symlink hops rejected.
        /// </summary>
        private sealed class StandaloneArchive : ArchiveReader
        {
            private static readonly HashSet<string> audioExtensions = new(StringComparer.OrdinalIgnoreCase)
            {
                ".mp3", ".ogg", ".wav", ".flac", ".opus", ".m4a", ".aac"
            };

            private static readonly HashSet<string> imageExtensions = new(StringComparer.OrdinalIgnoreCase)
            {
                ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp"
            };

            private readonly ArchiveReader source;
            private readonly string sourceName;
            private readonly Dictionary<string, string> resources = new(StringComparer.OrdinalIgnoreCase);
            private readonly string directory;

            public StandaloneArchive(ArchiveReader source, string sourcePath, IBeatmap map)
                : base(source.Name)
            {
                this.source = source;
                sourceName = source.Filenames.Single();
                directory = Path.GetDirectoryName(Path.GetFullPath(sourcePath))!;
                // Missing media does not invalidate the difficulty. Preserve the
                // filename in its metadata and let the stock working-beatmap
                // loader handle missing audio, just as for built-in rulesets.
                add(map.Metadata.AudioFile, audioExtensions);
                add(map.Metadata.BackgroundFile, imageExtensions);
                foreach (var sample in map.HitObjects.SelectMany(h => h.Samples).OfType<ConvertHitObjectParser.FileHitSampleInfo>())
                    add(sample.Filename, audioExtensions);

                string? auxiliary = ShredNativeFormat.GetLegacyAuxiliary(map);
                if (!string.IsNullOrEmpty(auxiliary))
                {
                    using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(auxiliary));
                    using var reader = new LineBufferedReader(bytes);
                    var storyboard = new LegacyStoryboardDecoder().Decode(reader);
                    foreach (var element in storyboard.Layers.SelectMany(l => l.Elements))
                    {
                        switch (element)
                        {
                            case StoryboardVideo:
                                add(element.Path, new HashSet<string>(SupportedExtensions.VIDEO_EXTENSIONS, StringComparer.OrdinalIgnoreCase));
                                break;

                            case StoryboardSampleInfo:
                                add(element.Path, audioExtensions);
                                break;

                            case StoryboardAnimation animation:
                                if (animation.FrameCount > 10000)
                                    throw new InvalidDataException("Too many animation frames for a standalone .osu import. Export an .osz archive instead.");
                                for (int frame = 0; frame < animation.FrameCount; frame++)
                                    addImage(Path.ChangeExtension(animation.Path, null) + frame + Path.GetExtension(animation.Path));
                                break;

                            default:
                                addImage(element.Path);
                                break;
                        }
                    }
                }
            }

            private void addImage(string filename)
            {
                if (Path.HasExtension(filename))
                    add(filename, imageExtensions);
                else
                {
                    foreach (string extension in imageExtensions)
                        add(filename + extension, imageExtensions);
                }
            }

            private void add(string? filename, HashSet<string> allowedExtensions)
            {
                if (string.IsNullOrWhiteSpace(filename))
                    return;

                string normalised = filename.Replace('\\', '/');
                string[] segments = normalised.Split('/');
                if (Path.IsPathRooted(normalised) || segments.Any(s => s.Length == 0 || s == "." || s == ".." || s.Contains(':'))
                    || !allowedExtensions.Contains(Path.GetExtension(normalised)))
                    throw new InvalidDataException($"Unsafe or unsupported standalone beatmap resource: {filename}. Export an .osz archive instead.");

                string fullPath = directory;
                foreach (string segment in segments)
                {
                    fullPath = Path.Combine(fullPath, segment);
                    if ((File.Exists(fullPath) || Directory.Exists(fullPath)) && (File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException($"Linked resources are not imported from a standalone .osu: {filename}. Export an .osz archive instead.");
                }

                if (!File.Exists(fullPath))
                    return;

                resources.TryAdd(normalised, fullPath);
            }

            public override IEnumerable<string> Filenames => new[] { sourceName }.Concat(resources.Keys);

            public override Stream GetStream(string name)
                => name == sourceName ? source.GetStream(sourceName) : File.OpenRead(resources[name]);

            public override void Dispose()
            {
                // The caller owns the original archive reader.
            }
        }
    }
}
#endif
