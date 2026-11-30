#if SHRED_OFFICIAL
using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using osu.Framework.Graphics;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.IO;
using osu.Game.Screens.Edit;
using osu.Game.Skinning;
using osu.Game.Storyboards;

namespace osu.Game.Rulesets.Shred.Compatibility
{
    /// <summary>
    /// Keeps the stock storyboard and beatmap-skin readers usable for native Shred files.
    /// Only their auxiliary sections are adapted; objects and catalogue identity stay native.
    /// </summary>
    public static class ShredNativeAuxiliary
    {
        private static readonly FieldInfo editorSkin = typeof(EditorBeatmapSkin).GetField("Skin", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        public static void Register() => NativeStoryboardDecoder.RegisterNative();

        /// <summary>
        /// Called once while constructing the editor, before its initial history snapshot.
        /// The stock editor has already constructed a fresh skin from the source file.
        /// </summary>
        public static void RestoreEditorSkin(EditorBeatmap editor)
        {
            if (editor.BeatmapSkin == null || string.IsNullOrEmpty(editor.BeatmapInfo.Path)) return;
            if (editorSkin?.GetValue(editor.BeatmapSkin) is not LegacyBeatmapSkin skin)
                throw new NotSupportedException("This osu! version does not expose the editor beatmap skin required to preserve native Shred colours.");

            var store = skin.BeatmapSetResources;
            if (store == null) return;
            using var stream = store.GetStream(editor.BeatmapInfo.Path);
            if (!restoreSkin(skin, stream)) return;

            // Match EditorBeatmapSkin's rotation, whose first effective combo colour is index 1.
            // This runs before history subscriptions, so it does not create an edit/undo action.
            var colours = skin.Configuration.CustomComboColours.ToArray();
            editor.BeatmapSkin.ComboColours.Clear();
            if (colours.Length > 0)
                editor.BeatmapSkin.ComboColours.AddRange(Enumerable.Range(0, colours.Length).Select(i => (Colour4)colours[(i + 1) % colours.Length]));
        }

        /// <summary>
        /// Prepares the cached skin used by metadata synchronisation and other direct saves.
        /// </summary>
        public static void RestoreSkin(WorkingBeatmap working)
        {
            if (working.Skin is not LegacyBeatmapSkin skin || string.IsNullOrEmpty(working.BeatmapInfo.Path)) return;
            var store = skin.BeatmapSetResources;
            if (store == null) return;
            using var stream = store.GetStream(working.BeatmapInfo.Path);
            restoreSkin(skin, stream);
        }

        private static bool restoreSkin(LegacyBeatmapSkin skin, Stream source)
        {
            if (source == null) return false;
            using var reader = new StreamReader(source, Encoding.UTF8, true, 1024, leaveOpen: true);
            string text = reader.ReadToEnd();
            if (!ShredNativeFormat.IsNative(text)) return false;

            string auxiliary = ShredNativeFormat.GetLegacyAuxiliary(text) ?? "osu file format v128\n";
            using var auxiliaryStream = new MemoryStream(Encoding.UTF8.GetBytes(auxiliary));
            using var auxiliaryReader = new LineBufferedReader(auxiliaryStream);
            var decoded = new LegacySkinDecoder().Decode(auxiliaryReader);

            // Keep the original beatmap skin configuration instance: its no-default-colour
            // fallback flag and resource stores belong to LegacyBeatmapSkin.
            skin.Configuration.CustomComboColours.Clear();
            skin.Configuration.CustomComboColours.AddRange(decoded.CustomComboColours);
            skin.Configuration.CustomColours.Clear();
            foreach (var colour in decoded.CustomColours)
                skin.Configuration.CustomColours.Add(colour.Key, colour.Value);
            skin.Configuration.ConfigDictionary.Clear();
            foreach (var setting in decoded.ConfigDictionary)
                skin.Configuration.ConfigDictionary.Add(setting.Key, setting.Value);
            return true;
        }

        private sealed class NativeStoryboardDecoder : LegacyStoryboardDecoder
        {
            private AuxiliaryStoryboardDecoder auxiliaryDecoder;

            public static void RegisterNative() => AddDecoder<Storyboard>("{", _ => new NativeStoryboardDecoder());

            protected override void ParseStreamInto(LineBufferedReader stream, bool isPrimaryStream, Storyboard output)
            {
                if (!isPrimaryStream)
                {
                    if (auxiliaryDecoder != null)
                        auxiliaryDecoder.Append(stream, false, output);
                    else
                        base.ParseStreamInto(stream, false, output);
                    return;
                }

                var text = new StringBuilder();
                string line;
                while ((line = stream.ReadLine()) != null)
                    text.AppendLine(line);
                string source = text.ToString();
                if (ShredNativeFormat.IsNative(source))
                {
                    source = ShredNativeFormat.GetLegacyAuxiliary(source) ?? "osu file format v128\n";
                    using var header = new StringReader(source);
                    string versionLine = header.ReadLine();
                    const string prefix = "osu file format v";
                    int version = 128;
                    if (versionLine?.StartsWith(prefix, StringComparison.Ordinal) == true
                        && int.TryParse(versionLine[prefix.Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int originalVersion))
                        version = originalVersion;
                    auxiliaryDecoder = new AuxiliaryStoryboardDecoder(version);
                }

                // Ordinary JSON retains the stock fallback parser's behaviour. A secondary
                // standalone .osb is still decoded by the same instance after this stream.
                using var replacement = new MemoryStream(Encoding.UTF8.GetBytes(source));
                using var replacementReader = new LineBufferedReader(replacement);
                if (auxiliaryDecoder != null)
                    auxiliaryDecoder.Append(replacementReader, true, output);
                else
                    base.ParseStreamInto(replacementReader, true, output);
            }
        }

        private sealed class AuxiliaryStoryboardDecoder : LegacyStoryboardDecoder
        {
            public AuxiliaryStoryboardDecoder(int version) : base(version) { }

            public void Append(LineBufferedReader stream, bool primary, Storyboard output) => base.ParseStreamInto(stream, primary, output);
        }
    }
}
#endif
