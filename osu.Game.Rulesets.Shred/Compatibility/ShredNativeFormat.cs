#if SHRED_OFFICIAL
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Beatmaps.Timing;
using osu.Game.IO;
using osu.Game.IO.Serialization;
using osu.Game.Models;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Shred.Beatmaps;
using osu.Game.Rulesets.Shred.Gameplay;
using osu.Game.Rulesets.Shred.Objects;

namespace osu.Game.Rulesets.Shred.Compatibility
{
    /// <summary>
    /// Native Shred data inside the normal .osu/.osz/.olz containers. The string
    /// ruleset discriminator deliberately cannot deserialize as stock RulesetInfo:
    /// a client without Shred rejects even an empty map instead of importing it
    /// as an empty standard difficulty. No assembly names or executable types
    /// are supplied by a native document.
    /// </summary>
    public static class ShredNativeFormat
    {
        public const int Version = 1;
        private const int maximum_document_length = 128 * 1024 * 1024;
        private static readonly ConditionalWeakTable<IBeatmap, NativeOrigin> origins = new();

        private sealed class NativeOrigin
        {
            public string Auxiliary;
        }

        private static JsonSerializerSettings settings() => new JsonSerializerSettings
        {
            ContractResolver = new SnakeCaseKeyContractResolver(),
            Formatting = Formatting.Indented,
            TypeNameHandling = TypeNameHandling.None,
            MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            MaxDepth = 64,
            DateParseHandling = DateParseHandling.None,
            FloatParseHandling = FloatParseHandling.Double,
        };

        public static bool IsNative(IBeatmap beatmap) => beatmap != null && origins.TryGetValue(beatmap, out _);

        // Recognise the marker independently of its value: unsupported versions
        // must fail in this decoder, never fall through to another ruleset.
        public static bool IsNative(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            try
            {
                using var input = new StringReader(text.TrimStart('\uFEFF'));
                using var reader = new JsonTextReader(input) { MaxDepth = 64, DateParseHandling = DateParseHandling.None };
                while (reader.Read())
                    if (reader.TokenType == JsonToken.PropertyName && reader.Depth == 1
                        && string.Equals(reader.Value as string, "shred_format", StringComparison.Ordinal)) return true;
                return false;
            }
            catch (JsonException) { return false; }
        }

        private static JObject parse(string text)
        {
            if (text == null || text.Length > maximum_document_length)
                throw new FormatException("Shred beatmap is too large.");
            using var input = new StringReader(text.TrimStart('\uFEFF'));
            using var reader = new JsonTextReader(input) { MaxDepth = 64, DateParseHandling = DateParseHandling.None };
            var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            while (reader.Read())
                if (reader.TokenType != JsonToken.Comment) throw new FormatException("Unexpected content after Shred beatmap.");
            return root;
        }

        public static Beatmap Decode(string text)
        {
            var output = new Beatmap();
            Populate(text, output);
            return output;
        }

        internal static void Populate(string text, Beatmap output)
        {
            JObject root = parse(text);
            if (root["shred_format"]?.Type != JTokenType.Integer || (int)root["shred_format"] != Version)
                throw new FormatException("Unsupported Shred beatmap format version.");
            if (root["beatmap_info"] is not JObject info || info["ruleset"]?.Type != JTokenType.String
                || (string)info["ruleset"] != "shred")
                throw new FormatException("Invalid native Shred ruleset identity.");
            ShredNativeImport.GuardStockImport();
            if (root.Descendants().OfType<JProperty>().Any(p => p.Name.StartsWith("$", StringComparison.Ordinal)))
                throw new FormatException("Runtime type metadata is not allowed in Shred beatmaps.");

            var document = root.ToObject<Document>(JsonSerializer.Create(settings()))
                ?? throw new FormatException("Empty Shred beatmap.");
            document.Apply(output);
            origins.Remove(output);
            origins.Add(output, new NativeOrigin { Auxiliary = extractAuxiliary(document.LegacyAuxiliary) });
            foreach (HitObject note in output.HitObjects)
                note.ApplyDefaults(output.ControlPointInfo, output.Difficulty);
        }

        public static string Encode(IBeatmap beatmap, string source = null)
        {
            ArgumentNullException.ThrowIfNull(beatmap);
            var document = Document.From(beatmap);
            if (source != null)
                document.LegacyAuxiliary = IsNative(source)
                    ? extractAuxiliary((string)parse(source)["legacy_auxiliary"])
                    : GetLegacyAuxiliary(source);
            else if (origins.TryGetValue(beatmap, out NativeOrigin origin))
                document.LegacyAuxiliary = origin.Auxiliary;
            // Validate our own output too, including finite times and note bounds.
            // This is intentionally independent of the serializer's defaults.
            document.Validate();
            string encoded = JsonConvert.SerializeObject(document, settings());
            require(encoded.Length <= maximum_document_length, "document size");
            return encoded;
        }

        /// <summary>
        /// Only legacy visual sections/settings, never a gameplay carrier. Export callers
        /// may pass either a legacy source or a previously exported native file.
        /// The returned text can be read by the stock storyboard/skin decoders.
        /// </summary>
        public static string GetLegacyAuxiliary(string source)
        {
            if (string.IsNullOrWhiteSpace(source)) return null;
            if (IsNative(source))
            {
                JObject root = parse(source);
                return extractAuxiliary((string)root["legacy_auxiliary"], (bool?)root["widescreen_storyboard"] ?? true);
            }
            return extractAuxiliary(source);
        }

        public static string GetLegacyAuxiliary(IBeatmap beatmap)
            => origins.TryGetValue(beatmap, out NativeOrigin origin) ? extractAuxiliary(origin.Auxiliary, beatmap.WidescreenStoryboard) : null;

        private static string extractAuxiliary(string source, bool? widescreenOverride = null)
        {
            if (string.IsNullOrWhiteSpace(source) && !widescreenOverride.HasValue) return null;
            var content = new StringBuilder();
            string header = "osu file format v128";
            bool include = false;
            bool general = false;
            string useSkinSprites = null;
            string widescreen = null;
            using var reader = new StringReader(source ?? "");
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                string trimmed = line.Trim();
                const string legacyHeader = "osu file format v";
                if (trimmed.StartsWith(legacyHeader, StringComparison.Ordinal)
                    && int.TryParse(trimmed.Substring(legacyHeader.Length), out int version) && version > 0)
                    header = legacyHeader + version;
                if (trimmed.StartsWith("[", StringComparison.Ordinal))
                {
                    include = trimmed == "[Events]" || trimmed == "[Colours]" || trimmed == "[Variables]";
                    general = trimmed == "[General]";
                }
                if (include) content.AppendLine(line);
                else if (general && trimmed.StartsWith("UseSkinSprites:", StringComparison.Ordinal)) useSkinSprites = trimmed;
                else if (general && trimmed.StartsWith("WidescreenStoryboard:", StringComparison.Ordinal)) widescreen = trimmed;
            }
            if (widescreenOverride.HasValue) widescreen = "WidescreenStoryboard:" + (widescreenOverride.Value ? "1" : "0");
            var flags = new StringBuilder();
            if (useSkinSprites != null || widescreen != null)
            {
                flags.AppendLine("[General]");
                if (useSkinSprites != null) flags.AppendLine(useSkinSprites);
                if (widescreen != null) flags.AppendLine(widescreen);
            }
            if (content.Length == 0 && flags.Length == 0) return null;
            return header + "\n\n" + flags + content;
        }

        private static void require(bool condition, string reason)
        {
            if (!condition) throw new FormatException("Invalid Shred beatmap: " + reason);
        }

        private static bool finite(double value) => double.IsFinite(value);

        private sealed class Document
        {
            public int ShredFormat = Version;
            public Info BeatmapInfo = new Info();
            public BeatmapDifficulty Difficulty = new BeatmapDifficulty();
            public List<Point> ControlPoints = new List<Point>();
            public List<Note> Notes = new List<Note>();
            public List<Break> Breaks = new List<Break>();
            public double AudioLeadIn;
            public float StackLeniency = 0.7f;
            public bool SpecialStyle;
            public bool LetterboxInBreaks;
            public bool WidescreenStoryboard = true;
            public bool EpilepsyWarning;
            public bool SamplesMatchPlaybackRate;
            public double DistanceSpacing = 1;
            public int GridSize;
            public double TimelineZoom = 1;
            public CountdownType Countdown;
            public int CountdownOffset;
            public int[] Bookmarks = Array.Empty<int>();
            public double[] SliderVelocityPresets = { 0.75, 1, 1.5 };
            public int BeatmapVersion = 128;
            public string LegacyAuxiliary;

            public static Document From(IBeatmap map) => new Document
            {
                BeatmapInfo = Info.From(map.BeatmapInfo), Difficulty = map.Difficulty.Clone(),
                ControlPoints = map.ControlPointInfo.AllControlPoints.Select(Point.From).ToList(),
                Notes = map.HitObjects.Select(Note.From).ToList(),
                Breaks = map.Breaks.Select(b => new Break { StartTime = b.StartTime, EndTime = b.EndTime }).ToList(),
                AudioLeadIn = map.AudioLeadIn, StackLeniency = map.StackLeniency, SpecialStyle = map.SpecialStyle,
                LetterboxInBreaks = map.LetterboxInBreaks, WidescreenStoryboard = map.WidescreenStoryboard,
                EpilepsyWarning = map.EpilepsyWarning, SamplesMatchPlaybackRate = map.SamplesMatchPlaybackRate,
                DistanceSpacing = map.DistanceSpacing, GridSize = map.GridSize, TimelineZoom = map.TimelineZoom,
                Countdown = map.Countdown, CountdownOffset = map.CountdownOffset, Bookmarks = map.Bookmarks.ToArray(),
                SliderVelocityPresets = map.SliderVelocityPresets.ToArray(), BeatmapVersion = map.BeatmapVersion,
            };

            public void Validate()
            {
                require(BeatmapInfo != null && BeatmapInfo.Ruleset == "shred" && BeatmapInfo.Metadata != null, "metadata");
                require(Difficulty != null && finite(Difficulty.DrainRate) && finite(Difficulty.CircleSize)
                    && finite(Difficulty.OverallDifficulty) && finite(Difficulty.ApproachRate)
                    && finite(Difficulty.SliderMultiplier) && finite(Difficulty.SliderTickRate), "difficulty");
                require(Notes != null && Notes.Count <= 1000000 && ControlPoints != null && ControlPoints.Count <= 1000000
                    && Breaks != null && Bookmarks != null && SliderVelocityPresets != null, "collections");
                require(finite(AudioLeadIn) && finite(StackLeniency) && finite(DistanceSpacing) && finite(TimelineZoom)
                    && SliderVelocityPresets.All(finite), "editor settings");
                require(BeatmapInfo.BeatDivisor > 0 && BeatmapInfo.BeatDivisor <= ShredObjectSnap.MaximumProvenanceDivisor
                    && (!BeatmapInfo.EditorTimestamp.HasValue || finite(BeatmapInfo.EditorTimestamp.Value)), "editor grid");
                foreach (Note note in Notes) { require(note != null, "null note"); note.Validate(); }
                foreach (Point point in ControlPoints) { require(point != null, "null control point"); point.Validate(); }
                foreach (Break pause in Breaks)
                    require(pause != null && finite(pause.StartTime) && finite(pause.EndTime) && pause.EndTime >= pause.StartTime, "break");
            }

            public void Apply(Beatmap map)
            {
                Validate();
                map.BeatmapInfo = BeatmapInfo.ToInfo();
                map.Difficulty = Difficulty;
                var controls = new LegacyControlPointInfo();
                // Group.Add retains explicitly authored redundant points too.
                foreach (Point point in ControlPoints.OrderBy(p => p.Time))
                    controls.GroupAt(point.Time, true).Add(point.ToPoint());
                map.ControlPointInfo = controls;
                map.HitObjects = Notes.Select(n => (HitObject)n.ToNote()).OrderBy(n => n.StartTime).ToList();
                map.Breaks.Clear();
                map.Breaks.AddRange(Breaks.Select(b => new BreakPeriod(b.StartTime, b.EndTime)));
                map.AudioLeadIn = AudioLeadIn; map.StackLeniency = StackLeniency; map.SpecialStyle = SpecialStyle;
                map.LetterboxInBreaks = LetterboxInBreaks; map.WidescreenStoryboard = WidescreenStoryboard;
                map.EpilepsyWarning = EpilepsyWarning; map.SamplesMatchPlaybackRate = SamplesMatchPlaybackRate;
                map.DistanceSpacing = DistanceSpacing; map.GridSize = GridSize; map.TimelineZoom = TimelineZoom;
                map.Countdown = Countdown; map.CountdownOffset = CountdownOffset; map.Bookmarks = Bookmarks;
                map.SliderVelocityPresets = SliderVelocityPresets; map.BeatmapVersion = BeatmapVersion;
            }
        }

        private sealed class Info
        {
            public string Ruleset = "shred";
            public string DifficultyName = "Normal";
            public MetadataData Metadata = new MetadataData();
            public int OnlineId = -1;
            public int? OnlineSetId;
            public int BeatDivisor = 4;
            public double? EditorTimestamp;

            public static Info From(BeatmapInfo info) => new Info
            {
                DifficultyName = info.DifficultyName, Metadata = MetadataData.From(info.Metadata),
                OnlineId = info.OnlineID, OnlineSetId = info.BeatmapSet?.OnlineID,
                BeatDivisor = info.BeatDivisor, EditorTimestamp = info.EditorTimestamp,
            };

            public BeatmapInfo ToInfo() => new BeatmapInfo
            {
                Ruleset = new ShredRuleset().RulesetInfo, DifficultyName = DifficultyName ?? "Normal",
                Metadata = Metadata.ToMetadata(), OnlineID = OnlineId, BeatDivisor = BeatDivisor, EditorTimestamp = EditorTimestamp,
                BeatmapSet = OnlineSetId.HasValue ? new BeatmapSetInfo { OnlineID = OnlineSetId.Value } : null,
            };
        }

        private sealed class MetadataData
        {
            public string Title = "";
            public string TitleUnicode = "";
            public string Artist = "";
            public string ArtistUnicode = "";
            public string Creator = "";
            public int CreatorId = 1;
            public string CreatorCountry = "Unknown";
            public string Source = "";
            public string Tags = "";
            public string[] UserTags = Array.Empty<string>();
            public int PreviewTime = -1;
            public string AudioFile = "";
            public string BackgroundFile = "";

            public static MetadataData From(BeatmapMetadata metadata) => new MetadataData
            {
                Title = metadata.Title, TitleUnicode = metadata.TitleUnicode,
                Artist = metadata.Artist, ArtistUnicode = metadata.ArtistUnicode,
                Creator = metadata.Author.Username, CreatorId = metadata.Author.OnlineID, CreatorCountry = metadata.Author.CountryString,
                Source = metadata.Source, Tags = metadata.Tags, UserTags = metadata.UserTags.ToArray(),
                PreviewTime = metadata.PreviewTime, AudioFile = metadata.AudioFile, BackgroundFile = metadata.BackgroundFile,
            };

            public BeatmapMetadata ToMetadata()
            {
                var metadata = new BeatmapMetadata(new RealmUser { Username = Creator ?? "", OnlineID = CreatorId, CountryString = CreatorCountry ?? "Unknown" })
                {
                    Title = Title ?? "", TitleUnicode = TitleUnicode ?? "", Artist = Artist ?? "", ArtistUnicode = ArtistUnicode ?? "",
                    Source = Source ?? "", Tags = Tags ?? "", PreviewTime = PreviewTime, AudioFile = AudioFile ?? "", BackgroundFile = BackgroundFile ?? "",
                };
                foreach (string tag in UserTags ?? Array.Empty<string>()) metadata.UserTags.Add(tag ?? "");
                return metadata;
            }
        }

        private sealed class Break
        {
            public double StartTime;
            public double EndTime;
        }

        private sealed class Note
        {
            public double StartTime;
            public double Duration;
            public int Row;
            public int Fret;
            public ShredPracticeArticulation Articulation;
            public int HeadSnapDivisor;
            public int TailSnapDivisor;
            public List<Sample> Samples = new List<Sample>();

            public static Note From(HitObject source)
            {
                ShredHitObject note;
                if (source is ShredHitObject authored) note = authored;
                else if (source is ShredCarrierNote carrier) note = carrier.ToShred();
                else if (!ShredEditorCodec.TryDecode(source, out note))
                    throw new FormatException("Cannot write a non-Shred hit object to a native Shred beatmap.");
                // Preserve ordinary samples exactly; expand only actual legacy envelopes.
                IEnumerable<HitSampleInfo> samples = note.Samples;
                if (ShredEditorCodec.HasNativeMarker(note)) samples = ShredEditorCodec.PlayableSamples(note.Samples);
                return new Note
                {
                    StartTime = note.StartTime, Duration = note.Duration, Row = note.Row, Fret = note.Fret,
                    Articulation = note.Articulation, HeadSnapDivisor = note.HeadSnapDivisor, TailSnapDivisor = note.TailSnapDivisor,
                    Samples = samples.Select(Sample.From).ToList(),
                };
            }

            public void Validate()
            {
                require(finite(StartTime) && finite(Duration) && Duration >= 0 && finite(StartTime + Duration), "note time");
                require(Row >= 0 && Row < 2 && Fret >= 0 && Fret <= 5 && Enum.IsDefined(Articulation), "note position/type");
                require(HeadSnapDivisor >= 0 && HeadSnapDivisor <= ShredObjectSnap.MaximumProvenanceDivisor
                    && TailSnapDivisor >= 0 && TailSnapDivisor <= ShredObjectSnap.MaximumProvenanceDivisor, "note snap divisor");
                require(Samples != null && Samples.Count <= 64, "note samples");
                foreach (Sample sample in Samples) { require(sample != null, "null sample"); sample.Validate(); }
            }

            public ShredHitObject ToNote() => new ShredHitObject
            {
                StartTime = StartTime, Duration = Duration, Row = Row, Fret = Fret, Articulation = Articulation,
                HeadSnapDivisor = HeadSnapDivisor, TailSnapDivisor = TailSnapDivisor, Samples = Samples.Select(s => s.ToSample()).ToList(),
            };
        }

        private sealed class Sample
        {
            public string Name;
            public string Bank;
            public string Suffix;
            public int Volume = 100;
            public bool AutoBank = true;
            public bool Beatmap;
            public string File;
            public int? CustomBank;
            public bool Layered;
            public bool BankSpecified = true;

            public static Sample From(HitSampleInfo sample) => new Sample
            {
                Name = sample.Name, Bank = sample.Bank, Suffix = sample.Suffix, Volume = sample.Volume,
                AutoBank = sample.EditorAutoBank, Beatmap = sample.UseBeatmapSamples,
                File = (sample as ConvertHitObjectParser.FileHitSampleInfo)?.Filename,
                CustomBank = (sample as ConvertHitObjectParser.LegacyHitSampleInfo)?.CustomSampleBank,
                Layered = (sample as ConvertHitObjectParser.LegacyHitSampleInfo)?.IsLayered ?? false,
                BankSpecified = (sample as ConvertHitObjectParser.LegacyHitSampleInfo)?.BankSpecified ?? true,
            };

            public void Validate()
            {
                require(Volume >= 0 && Volume <= 100 && (!CustomBank.HasValue || CustomBank.Value >= 0), "sample volume/bank");
                require(File == null || !File.StartsWith("shred-native-", StringComparison.Ordinal), "nested legacy sample envelope");
                require(File != null || Name != null, "sample name");
            }

            public HitSampleInfo ToSample()
            {
                if (File != null) return new ConvertHitObjectParser.FileHitSampleInfo(File, Volume);
                if (CustomBank.HasValue)
                    return new ConvertHitObjectParser.LegacyHitSampleInfo(Name, Bank, Volume, AutoBank, CustomBank.Value, Layered) { BankSpecified = BankSpecified };
                return new HitSampleInfo(Name, Bank, Suffix, Volume, AutoBank, Beatmap);
            }
        }

        private sealed class Point
        {
            public string Kind;
            public double Time;
            public double BeatLength = 1000;
            public int TimeSignature = 4;
            public bool OmitFirstBarLine;
            public bool Kiai;
            public double ScrollSpeed = 1;
            public double SliderVelocity = 1;
            public bool GenerateTicks = true;
            public string SampleBank = HitSampleInfo.BANK_NORMAL;
            public int SampleVolume = 100;
            public int? CustomSampleBank;

            public static Point From(ControlPoint point)
            {
                var result = new Point { Time = point.Time };
                switch (point)
                {
                    case TimingControlPoint timing:
                        result.Kind = "timing"; result.BeatLength = timing.BeatLength;
                        result.TimeSignature = timing.TimeSignature.Numerator; result.OmitFirstBarLine = timing.OmitFirstBarLine;
                        break;
                    case EffectControlPoint effect:
                        result.Kind = "effect"; result.Kiai = effect.KiaiMode; result.ScrollSpeed = effect.ScrollSpeed;
                        break;
                    case DifficultyControlPoint difficulty:
                        result.Kind = "difficulty"; result.SliderVelocity = difficulty.SliderVelocity; result.GenerateTicks = difficulty.GenerateTicks;
                        break;
                    case SampleControlPoint sample:
                        result.Kind = "sample"; result.SampleBank = sample.SampleBank; result.SampleVolume = sample.SampleVolume;
                        if (sample is NativeSampleControlPoint native) result.CustomSampleBank = native.CustomSampleBank;
                        else if (sample.GetType().DeclaringType == typeof(LegacyDecoder<>)
                            && sample.GetType().Name == "LegacySampleControlPoint")
                            result.CustomSampleBank = (int?)sample.GetType().GetField("CustomSampleBank")?.GetValue(sample);
                        break;
                    default: throw new FormatException("Unsupported Shred control point: " + point.GetType().Name);
                }
                return result;
            }

            public void Validate()
            {
                require(finite(Time), "control point time");
                switch (Kind)
                {
                    case "timing": require(finite(BeatLength) && BeatLength >= 6 && BeatLength <= 60000 && TimeSignature > 0, "timing point"); break;
                    case "effect": require(finite(ScrollSpeed) && ScrollSpeed >= 0.01 && ScrollSpeed <= 10, "effect point"); break;
                    case "difficulty": require(finite(SliderVelocity) && SliderVelocity >= 0.1 && SliderVelocity <= 10, "difficulty point"); break;
                    case "sample": require(SampleBank != null && SampleVolume >= 0 && SampleVolume <= 100
                            && (!CustomSampleBank.HasValue || CustomSampleBank.Value >= 0), "sample point"); break;
                    default: throw new FormatException("Unsupported native Shred control point kind.");
                }
            }

            public ControlPoint ToPoint()
            {
                switch (Kind)
                {
                    case "timing": return new TimingControlPoint { BeatLength = BeatLength, TimeSignature = new TimeSignature(TimeSignature), OmitFirstBarLine = OmitFirstBarLine };
                    case "effect": return new EffectControlPoint { KiaiMode = Kiai, ScrollSpeed = ScrollSpeed };
                    case "difficulty": return new DifficultyControlPoint { SliderVelocity = SliderVelocity, GenerateTicks = GenerateTicks };
                    case "sample":
                        if (CustomSampleBank.HasValue) return new NativeSampleControlPoint { SampleBank = SampleBank, SampleVolume = SampleVolume, CustomSampleBank = CustomSampleBank.Value };
                        return new SampleControlPoint { SampleBank = SampleBank, SampleVolume = SampleVolume };
                    default: throw new FormatException("Unsupported native Shred control point kind.");
                }
            }
        }

        // The legacy implementation is internal to osu.Game. Keep its sample
        // inheritance semantics without constructing types named by a document.
        private sealed class NativeSampleControlPoint : SampleControlPoint
        {
            public int CustomSampleBank;
            public NativeSampleControlPoint() { }
            public override HitSampleInfo ApplyTo(HitSampleInfo sample)
            {
                if (sample is ConvertHitObjectParser.LegacyHitSampleInfo legacy)
                    return legacy.With(newCustomSampleBank: legacy.CustomSampleBank > 0 ? legacy.CustomSampleBank : CustomSampleBank,
                        newVolume: sample.Volume > 0 ? sample.Volume : SampleVolume,
                        newBank: legacy.BankSpecified ? legacy.Bank : SampleBank);
                return base.ApplyTo(sample);
            }
            public override bool IsRedundant(ControlPoint existing)
                => existing is NativeSampleControlPoint native && native.CustomSampleBank == CustomSampleBank && base.IsRedundant(existing);
            public override void CopyFrom(ControlPoint other)
            {
                base.CopyFrom(other);
                CustomSampleBank = ((NativeSampleControlPoint)other).CustomSampleBank;
            }
            public override bool Equals(ControlPoint other)
                => other is NativeSampleControlPoint native && native.CustomSampleBank == CustomSampleBank && base.Equals(other);
            public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), CustomSampleBank);
        }
    }

    internal sealed class ShredNativeJsonDecoder : JsonBeatmapDecoder
    {
        protected override void ParseStreamInto(LineBufferedReader stream, bool isPrimaryStream, Beatmap output)
        {
            string source = stream.ReadToEnd();
            if (isPrimaryStream && ShredNativeFormat.IsNative(source))
            {
                ShredNativeFormat.Populate(source, output);
                return;
            }
            // Ordinary JSON maps retain their original decoder and semantics.
            using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(source));
            using var reader = new LineBufferedReader(bytes);
            base.ParseStreamInto(reader, isPrimaryStream, output);
        }
    }
}
#endif
