using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using osu.Framework.Platform;
using osu.Game;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Screens.Menu;

string? nativeSource = null;
if (args.Length == 2 && args[0] == "--native-source") nativeSource = Path.GetFullPath(args[1]);
else if (args.Length != 0) throw new ArgumentException("Usage: NoDllProbe [--native-source exported.osu|exported.osz|exported.olz]");
string folder = Path.Combine(Path.GetTempPath(), "shred-no-dll-" + Guid.NewGuid());
Directory.CreateDirectory(folder);
using (var config = new OsuConfigManager(new NativeStorage(folder))) config.SetValue(OsuSetting.ShowFirstRunSetup, false);
Console.WriteLine("PROFILE=" + folder);
using var host = new HeadlessGameHost("shred-no-dll-probe");
using var game = new NoDllProbe(folder, nativeSource);
host.Run(game);
if (!game.Passed) throw new Exception("Probe failed", game.Failure);
Console.WriteLine("PASS no-DLL safety probe: " + game.Checks + " checks");

sealed partial class NoDllProbe(string folder, string? nativeSource) : OsuGame
{
    public bool Passed { get; private set; }
    public Exception? Failure { get; private set; }
    public int Checks { get; private set; }
    private IEnumerator<Func<bool>>? steps;
    private Func<bool>? pending;
    private readonly DateTime start = DateTime.UtcNow;
    private readonly string? nativePayload = readNativeSource(nativeSource);
    private static string? readNativeSource(string? path)
    {
        if (path == null) return null;
        if (Path.GetExtension(path).Equals(".osu", StringComparison.OrdinalIgnoreCase)) return File.ReadAllText(path);
        using var zip = ZipFile.OpenRead(path);
        foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)))
        {
            using var reader = new StreamReader(entry.Open());
            string text = reader.ReadToEnd();
            if (text.TrimStart().StartsWith('{') && text.Contains("\"shred_format\"")) return text;
        }
        throw new InvalidDataException("Supplied archive contains no explicit native Shred .osu payload.");
    }
    protected override Storage CreateStorage(GameHost host, Storage defaultStorage) => new NativeStorage(folder);
    protected override void LoadComplete()
    {
        base.LoadComplete(); steps = run(); Scheduler.AddDelayed(tick, 20, true);
    }
    private void tick()
    {
        if (Passed || Failure != null) return;
        try
        {
            if ((DateTime.UtcNow - start).TotalSeconds > 120) throw new TimeoutException();
            if (pending != null && !pending()) return;
            if (steps!.MoveNext()) { pending = steps.Current; return; }
            Passed = true; Exit();
        }
        catch (Exception e) { Failure = e; Console.WriteLine(e); Exit(); }
    }
    private void check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        Checks++; Console.WriteLine("PASS " + name);
    }
    private string[] catalogue()
    {
        return BeatmapManager.GetAllUsableBeatmapSets().Where(s => !s.Protected)
            .SelectMany(s => s.Beatmaps).Select(b => $"{b.ID}|{b.Hash}|{b.MD5Hash}|{b.Metadata.Title}|{b.Ruleset.ShortName}|{b.TotalObjectCount}")
            .OrderBy(s => s).ToArray();
    }
    private IEnumerator<Func<bool>> run()
    {
        yield return () => ScreenStack.CurrentScreen is MainMenu;
        check(!Directory.Exists(Path.Combine(folder, "rulesets")) || !Directory.GetFiles(Path.Combine(folder, "rulesets"), "*.dll").Any(), "profile has no custom ruleset DLL");
        check(!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name!.Contains("Rulesets.Shred")), "Shred assembly was never loaded");
        Console.WriteLine("HANDLED=" + string.Join(',', HandledExtensions));
        check(!HandledExtensions.Contains(".osu"), "stock global import does not register raw .osu");
        string baseline = archive("baseline.osz", false, false);
        Task task = Import(baseline); yield return () => task.IsCompleted; task.GetAwaiter().GetResult();
        check(catalogue().Length == 1, "ordinary map imports before rejected native archives");
        string[] before = catalogue();
        if (nativeSource != null)
        {
            check(nativePayload != null && nativePayload.TrimStart().StartsWith('{') && nativePayload.Contains("\"shred_format\""), "actual supplied export contains native JSON marker");
            Console.WriteLine("NATIVE_SOURCE=" + nativeSource);
            if (!Path.GetExtension(nativeSource).Equals(".osu", StringComparison.OrdinalIgnoreCase))
            {
                string actual = Path.Combine(folder, "actual-export" + Path.GetExtension(nativeSource));
                File.Copy(nativeSource, actual);
                byte[] sourceHash = SHA256.HashData(File.ReadAllBytes(nativeSource));
                task = Import(actual); yield return () => task.IsCompleted;
                check(!task.IsFaulted, "actual exported archive rejection is handled by normal import");
                task.GetAwaiter().GetResult();
                check(File.Exists(actual) && sourceHash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(actual))), "actual rejected archive remains byte-identical");
                check(before.SequenceEqual(catalogue()), "actual exported archive leaves catalogue unchanged");
                check(ScreenStack.CurrentScreen is MainMenu, "actual exported archive leaves main menu running");
            }
        }
        Guid baselineId = BeatmapManager.GetAllUsableBeatmapSets().Single(s => !s.Protected).Beatmaps.Single().ID;
        var info = BeatmapManager.QueryBeatmap(b => b.ID == baselineId)!;
        using (var stream = BeatmapManager.GetWorkingBeatmap(info).GetStream(info.File!.File.GetStoragePath()))
            check(Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant() == info.Hash, "baseline saved bytes match catalogue hash");
        foreach (string extension in new[] { ".osz", ".olz" })
        {
            foreach (bool mixed in new[] { false, true })
            {
                string name = (mixed ? "mixed" : "native") + extension;
                string path = archive(name, true, mixed);
                byte[] archiveHash = SHA256.HashData(File.ReadAllBytes(path));
                task = Import(path); yield return () => task.IsCompleted;
                check(!task.IsFaulted, name + " rejection is handled by normal import");
                task.GetAwaiter().GetResult();
                check(File.Exists(path) && archiveHash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(path))), name + " rejected input archive remains byte-identical on disk");
                check(before.SequenceEqual(catalogue()), name + " leaves all existing identities, hashes and metadata unchanged with no partial set");
                check(ScreenStack.CurrentScreen is MainMenu, name + " leaves game running at main menu");
            }
        }
        string fromTask = archive("native-task.osz", true, false);
        task = Import(new[] { new ImportTask(File.OpenRead(fromTask), "native-task.osz") });
        yield return () => task.IsCompleted;
        check(!task.IsFaulted, "ImportTask path handles rejection without a propagated exception");
        task.GetAwaiter().GetResult();
        check(before.SequenceEqual(catalogue()), "ImportTask rejection leaves catalogue unchanged");
        string raw = Path.Combine(folder, "native.osu"); File.WriteAllText(raw, map(true, "raw-native"));
        task = Import(raw); yield return () => task.IsCompleted; task.GetAwaiter().GetResult();
        check(before.SequenceEqual(catalogue()), "unsupported raw .osu path leaves catalogue unchanged");
        string after = archive("after.osz", false, false);
        task = Import(after); yield return () => task.IsCompleted; task.GetAwaiter().GetResult();
        check(catalogue().Length == 2, "ordinary map still imports after all rejected native archives");
        check(before.All(catalogue().Contains), "original map remains intact after later valid import");
        info = BeatmapManager.QueryBeatmap(b => b.ID == baselineId)!;
        using (var stream = BeatmapManager.GetWorkingBeatmap(info, refetch: true).GetStream(info.File!.File.GetStoragePath()))
            check(Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant() == info.Hash, "original beatmap bytes still match original hash");
        check(!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name!.Contains("Rulesets.Shred")), "entire probe completed without Shred assembly");
    }
    private string archive(string name, bool native, bool mixed)
    {
        string path = Path.Combine(folder, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        if (mixed) write(zip, "first-standard.osu", map(false, "mixed-standard"));
        write(zip, native ? "native.osu" : "normal.osu", map(native, Path.GetFileNameWithoutExtension(name)));
        using var audio = zip.CreateEntry("audio.wav").Open();
        using var wav = new BinaryWriter(audio);
        const int sampleRate = 44100, bytes = sampleRate * 2 * 3;
        wav.Write(Encoding.ASCII.GetBytes("RIFF")); wav.Write(36 + bytes); wav.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        wav.Write(16); wav.Write((short)1); wav.Write((short)1); wav.Write(sampleRate); wav.Write(sampleRate * 2); wav.Write((short)2); wav.Write((short)16);
        wav.Write(Encoding.ASCII.GetBytes("data")); wav.Write(bytes); wav.Write(new byte[bytes]);
        return path;
    }
    private static void write(ZipArchive zip, string name, string content)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open()); writer.Write(content);
    }
    private string map(bool native, string title)
    {
        if (native && nativePayload != null) return nativePayload;
        string? variant = Environment.GetEnvironmentVariable("SHRED_PROBE_FORMAT");
        if (native && variant is "json-shred" or "json-empty")
        {
            string notes = variant == "json-empty" ? "[]" : "[{\"row\":0,\"fret\":1,\"time\":1000}]";
            return "{\"shred_format\":1,\"beatmap_info\":{\"ruleset\":\"shred\",\"metadata\":{\"title\":\"" + title + "\",\"artist\":\"safety-probe\"}},\"notes\":" + notes + "}";
        }
        string header = native ? (Environment.GetEnvironmentVariable("SHRED_PROBE_FORMAT") == "version-token" ? "osu file format vShred1" : "shred native format v1") : "osu file format v128";
        return $"{header}\n[General]\nAudioFilename:audio.wav\nMode:0\n[Metadata]\nTitle:{title}\nArtist:safety-probe\nCreator:test\nVersion:test\n[Difficulty]\nHPDrainRate:5\nCircleSize:4\nOverallDifficulty:5\nApproachRate:5\nSliderMultiplier:1.4\nSliderTickRate:1\n[TimingPoints]\n0,500,4,1,0,100,1,0\n[HitObjects]\n128,192,1000,1,0,0:0:0:0:\n256,192,1500,1,0,0:0:0:0:\n384,192,2000,1,0,0:0:0:0:\n";
    }
}
