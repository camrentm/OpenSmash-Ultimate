// The fighters in the launcher's menus, from the player's own game: tools/fighter_art.py takes the pictures the game shows in
// its own menus out of the installed game's files, Bntx.cs turns each into plain pixels, and a smaller copy is kept as a PNG
// in the launcher's own folder on this PC (%LOCALAPPDATA%\OpenSmash\fighter-art, ~/.local/share/OpenSmash/fighter-art on
// Linux; OPENSMASH_SETTINGS_DIR moves the OpenSmash folder, as for the fighter icons). Later starts read those. No picture
// comes with the launcher, is downloaded or is sent anywhere; without the game's files there is none, and the menus draw
// their own (Visuals/PlayScenes.cs). OPENSMASH_FIGHTER_ART=0: never.
using SkiaSharp;
namespace OpenSmash.Core;

/// <summary>a fighter's picture, premultiplied, with the middle of the figure and how large it is: the side of a square with
/// as many pixels as the figure covers. A long sword or a tail makes a picture much larger, but moves these little.</summary>
public sealed record FighterPicture(SKBitmap Image, float X, float Y, float Side)
{
    public static FighterPicture Of(SKBitmap image)
    {
        double all = 0, x = 0, y = 0;
        var pixels = image.GetPixelSpan(); int row = image.RowBytes;
        for (int j = 0; j < image.Height; j += 2) for (int i = 0; i < image.Width; i += 2) { int a = pixels[j * row + i * 4 + 3]; all += a; x += (double)a * i; y += (double)a * j; }
        return all == 0 ? new(image, image.Width / 2f, image.Height / 2f, image.Width) : new(image, (float)(x / all), (float)(y / all), (float)Math.Sqrt(all * 4 / 255));
    }
}

public static class FighterArt
{
    public const string Variable = "OPENSMASH_FIGHTER_ART";
    // The large picture of a fighter, as on the character select screen: the whole figure on nothing, cut to its edges
    // (1132 x 1212 for one fighter, 3972 x 2208 for another in 13.0.5).
    const string Kind = "3";
    // How large the figure in a kept copy is at most (FighterPicture.Side): about what the largest one in a menu needs in a
    // window that fills a 1440p screen.
    const int Side = 700, MaxSide = 4096;

    /// <summary>where the copies are kept, or null (turned off, or no folder of the user's own)</summary>
    public static string? Folder()
    {
        string? v = Environment.GetEnvironmentVariable(Variable)?.Trim();
        if (v == "0" || string.Equals(v, "off", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "false", StringComparison.OrdinalIgnoreCase)) return null;
        string? dir = Environment.GetEnvironmentVariable("OPENSMASH_SETTINGS_DIR");
        if (string.IsNullOrEmpty(dir))
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (local == "") return null;
            dir = Path.Combine(local, "OpenSmash");
        }
        return Path.Combine(dir, "fighter-art");
    }

    static string Name(string fighter) => $"chara_{Kind}_{fighter}_00";

    /// <summary>every picture there is of these fighters (the game's names, "mario"); those not kept yet are taken out of the
    /// game first. Slow the first time: not for the window's thread. Never throws for files that are missing or damaged.</summary>
    public static async Task<Dictionary<string, FighterPicture>> Load(Project project, IReadOnlyCollection<string> fighters, CancellationToken stop)
    {
        var got = new Dictionary<string, FighterPicture>();
        if (Folder() is not { } folder) return got;
        try
        {
            string Kept(string fighter) => Path.Combine(folder, Name(fighter) + ".png");
            var missing = fighters.Where(f => !File.Exists(Kept(f))).ToArray();
            if (missing.Length > 0) await Extract(project, missing, folder, stop);
            foreach (string f in fighters)
            {
                stop.ThrowIfCancellationRequested();
                if (!File.Exists(Kept(f))) continue;
                if (Open(Kept(f)) is { } picture) got[f] = FighterPicture.Of(picture);
                else File.Delete(Kept(f));   // (damaged: taken out again at the next start)
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or System.ComponentModel.Win32Exception or InvalidOperationException) { }
        return got;
    }

    static async Task Extract(Project project, string[] fighters, string folder, CancellationToken stop)
    {
        string script = project.PathIn("tools", "fighter_art.py"), python = project.Python;
        if (!File.Exists(script) || !File.Exists(project.PathIn("dump", "modules", "romfs.cfg"))) return;
        if (OperatingSystem.IsWindows() && !File.Exists(python)) return;   // (a bare "python" opens Microsoft's store)
        string work = Path.Combine(folder, "work-" + Environment.ProcessId);
        try
        {
            Directory.CreateDirectory(work);
            int code = await ProcessRunner.Run(new Command(python, [script, "--out", work, .. fighters.Select(f => Kind + ":" + f)], project.Root),
                _ => { }, stop, logPath: project.PathIn("build", "logs", "fighter_art.log"));
            if (code != 0) return;
            foreach (string f in fighters)
            {
                stop.ThrowIfCancellationRequested();
                string raw = Path.Combine(work, Name(f) + ".bntx"), made = Path.Combine(work, Name(f) + ".png");
                if (!File.Exists(raw) || Bntx.Read(await File.ReadAllBytesAsync(raw, stop)) is not { } picture) continue;
                using var small = Smaller(picture.Width, picture.Height, picture.Pixels);
                using (var to = File.Create(made)) small.Encode(to, SKEncodedImageFormat.Png, 100);
                File.Move(made, Path.Combine(folder, Name(f) + ".png"), true);
            }
        }
        finally { try { Directory.Delete(work, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }

    static SKBitmap Smaller(int w, int h, byte[] pixels)
    {
        var full = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, full.GetPixels(), pixels.Length);
        float k = Side / FighterPicture.Of(full).Side;
        if (k >= 1) return full;
        using (full) return full.Resize(new SKImageInfo(Math.Max(1, (int)(w * k)), Math.Max(1, (int)(h * k)), SKColorType.Bgra8888, SKAlphaType.Premul), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
    }

    static SKBitmap? Open(string file)
    {
        using var codec = SKCodec.Create(file);
        if (codec == null || codec.Info.Width > MaxSide || codec.Info.Height > MaxSide) return null;
        return SKBitmap.Decode(codec, new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
    }
}
