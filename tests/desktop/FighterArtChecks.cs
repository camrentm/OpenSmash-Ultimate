using System.Buffers.Binary;
using System.Reflection;
using Avalonia;
using Avalonia.Headless;
using OpenSmash;
using OpenSmash.Core;
using SkiaSharp;

// The fighters in the menus' pictures (Core/Bntx.cs, Core/FighterArt.cs, Visuals/FighterScenes.cs), with made-up picture
// files and made-up figures: nothing here is from the game.
static class FighterArtChecks
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception("FAIL " + what); Console.WriteLine("PASS " + what); }

    // A picture file with the fields Bntx.cs reads, its pixels given in the file's own order.
    static byte[] Picture(int w, int h, int format, int tall, byte[] data)
    {
        var f = new byte[0x1000 + data.Length];
        void I(int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(f.AsSpan(at), v);
        void L(int at, long v) => BinaryPrimitives.WriteInt64LittleEndian(f.AsSpan(at), v);
        "BNTX"u8.CopyTo(f); "NX  "u8.CopyTo(f.AsSpan(0x20)); I(0x24, 1); L(0x28, 0x180); L(0x180, 0x1F8);
        "BRTI"u8.CopyTo(f.AsSpan(0x1F8)); I(0x1F8 + 0x1C, format); I(0x1F8 + 0x24, w); I(0x1F8 + 0x28, h); I(0x1F8 + 0x34, tall);
        L(0x1F8 + 0x70, 0x498); L(0x498, 0x1000);
        data.CopyTo(f, 0x1000);
        return f;
    }

    static void Decoder()
    {
        // One made-up block of each BC7 mode; the colours of its first and last pixel are what Pillow 13's decoder gives.
        foreach (var (block, first, last) in new[] {
            ("FFE42279F3BD068366A852C1BB9651F3", "62B169FF", "219410FF"),
            ("CE18EC08F6A4E724D26FACD2AEB0DAF2", "899E61FF", "C14C20FF"),
            ("AC72CD3FA02FD44F487078DE451F5F6C", "CEFF10FF", "DE8B6BFF"),
            ("286DEE453351E4D3CA3ACA414C46C168", "737257FF", "737257FF"),
            ("30FAD1A4022CB28C6202F315321D0E07", "BBA552D6", "C3682099"),
            ("203297DD2E3CE6C0A49C7FD69AC2C389", "61ED8836", "61ED8833"),
            ("40994AD13A4C69540AD5E273A876D6C9", "5F2B407D", "574C879B"),
            ("8019B91F242D9E4D2E0CDA1F0C701874", "53769045", "53769045"),
        })
        {
            var to = new byte[64]; Bntx.Bc7(Convert.FromHexString(block), to);
            Check(Convert.ToHexString(to, 0, 4) == first && Convert.ToHexString(to, 60, 4) == last, "BC7 block " + block[..2]);
        }
        // 40 x 20 plain pixels: three columns and three rows of 64 x 8 byte tiles, two tiles high a block, each byte pair's place counted by hand
        var data = new byte[3 * 2 * 2 * 512];
        void Set(int at) => new byte[] { 200, 100, 50, 255 }.CopyTo(data, at);
        Set(0);                       // (0, 0)
        Set(0x10);                    // (0, 1): the next 16 bytes are the row below
        Set(0x20);                    // (4, 0)
        Set(0x100);                   // (8, 0)
        Set(512);                     // (0, 8): the tile below
        Set(1024);                    // (16, 0): the next block
        Set(3 * 1024);                // (0, 16): the next row of blocks
        var read = Bntx.Read(Picture(40, 20, 0x0B01, 1, data));
        Check(read is { Width: 40, Height: 20 }, "a picture file's size is read");
        var lit = Enumerable.Range(0, 800).Where(i => read!.Value.Pixels[i * 4 + 3] != 0).Select(i => (i % 40, i / 40)).ToHashSet();
        Check(lit.SetEquals([(0, 0), (0, 1), (4, 0), (8, 0), (0, 8), (16, 0), (0, 16)]) && read!.Value.Pixels[0] == 50 && read.Value.Pixels[2] == 200, "a picture's pixels are put in their places");
        var whole = Picture(40, 20, 0x0B01, 1, data);
        Check(Bntx.Read(whole[..^600]) == null && Bntx.Read(whole[..0x300]) == null && Bntx.Read(new byte[0x2000]) == null && Bntx.Read([]) == null && Bntx.Read(Picture(40, 20, 0x1A01, 1, data)) == null, "a picture file cut short, empty or of another kind is no picture");
        for (int at = 0x180; at < 0x4A0; at++) { var odd = (byte[])whole.Clone(); odd[at] = 0xFF; Bntx.Read(odd); }
        Check(true, "a damaged picture file is no crash");
    }

    // A made-up figure, for the pictures' composition: a mannequin in one colour, in one of a few poses.
    static SKBitmap Figure(string name, int n)
    {
        int w = 620 + n * 97 % 330, h = 760 + n * 53 % 240;
        var image = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul); image.Erase(SKColors.Transparent);
        using var g = new SKCanvas(image);
        var main = SKColor.FromHsl(n * 47 % 360, 70, 52); var shade = SKColor.FromHsl(n * 47 % 360, 70, 34); var skin = SKColor.FromHsl(28, 60, 74);
        float cx = w * .5f, r = h * .13f;
        void Limb(SKColor c, float width, params SKPoint[] at) { using var p = new SKPaint { Color = c, IsStroke = true, StrokeWidth = width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, IsAntialias = true }; using var path = new SKPath(); path.MoveTo(at[0]); foreach (var q in at.Skip(1)) path.LineTo(q); g.DrawPath(path, p); }
        float reach = w * .5f - r * .45f, up = n % 3 == 0 ? .1f : n % 3 == 1 ? .34f : .56f;
        Limb(shade, r * .72f, new(cx, h * .6f), new(cx - w * .2f, h * .78f), new(cx - w * .24f, h * .95f));
        Limb(shade, r * .72f, new(cx, h * .6f), new(cx + w * .2f, h * .76f), new(cx + w * .3f, h * .93f));
        Limb(main, r * 1.5f, new(cx, h * .4f), new(cx, h * .58f));
        Limb(main, r * .6f, new(cx, h * .36f), new(cx - reach * .6f, h * .46f), new(cx - reach, h * up)); Limb(main, r * .6f, new(cx, h * .36f), new(cx + reach * .55f, h * .42f), new(cx + reach, h * (.9f - up)));
        using (var p = new SKPaint { Color = skin, IsAntialias = true }) { g.DrawCircle(cx - reach, h * up, r * .42f, p); g.DrawCircle(cx + reach, h * (.9f - up), r * .42f, p); g.DrawCircle(cx, r * 1.12f, r, p); }
        using (var p = new SKPaint { Color = main, IsAntialias = true }) g.DrawArc(new SKRect(cx - r * 1.1f, 0, cx + r * 1.1f, r * 2.1f), 180, 180, true, p);
        using (var p = new SKPaint { Color = new SKColor(20, 20, 30), IsAntialias = true }) { g.DrawCircle(cx - r * .3f, r * 1.3f, r * .12f, p); g.DrawCircle(cx + r * .3f, r * 1.3f, r * .12f, p); }
        return image;
    }

    static async Task Files(string root)
    {
        // a project whose tool is a made-up one: it writes the picture files it was asked for, but one
        string home = Path.Combine(root, "art-project"), keep = Path.Combine(root, "art-settings");
        foreach (string d in new[] { "runtime", "tools", Path.Combine("dump", "modules") }) Directory.CreateDirectory(Path.Combine(home, d));
        File.WriteAllText(Path.Combine(home, "tools", "os_mods.py"), "");
        var project = new Project(home, Project.CurrentPlatform);
        string? before = Environment.GetEnvironmentVariable("OPENSMASH_SETTINGS_DIR");
        Environment.SetEnvironmentVariable("OPENSMASH_SETTINGS_DIR", keep);
        try
        {
            string folder = FighterArt.Folder()!;
            Check(folder == Path.Combine(keep, "fighter-art"), "the fighters' pictures are kept in the launcher's own folder");
            Check((await FighterArt.Load(project, ["mario"], default)).Count == 0 && !Directory.Exists(folder), "without the game's files there are no fighters, and nothing is written");
            Directory.CreateDirectory(folder);
            using (var made = Figure("", 1)) using (var to = File.Create(Path.Combine(folder, "chara_3_mario_00.png"))) made.Encode(to, SKEncodedImageFormat.Png, 100);
            File.WriteAllText(Path.Combine(folder, "chara_3_link_00.png"), "not a picture");
            var got = await FighterArt.Load(project, ["mario", "link", "kirby"], default);
            Check(got.Keys.SequenceEqual(["mario"]) && got["mario"].Image.Width > 100 && !File.Exists(Path.Combine(folder, "chara_3_link_00.png")), "a kept picture is used again and a damaged one removed");
            foreach (var picture in got.Values) picture.Image.Dispose();
            Environment.SetEnvironmentVariable(FighterArt.Variable, "0");
            Check(FighterArt.Folder() == null && (await FighterArt.Load(project, ["mario"], default)).Count == 0, "OPENSMASH_FIGHTER_ART=0 turns the fighters off");
        }
        finally { Environment.SetEnvironmentVariable("OPENSMASH_SETTINGS_DIR", before); Environment.SetEnvironmentVariable(FighterArt.Variable, null); }
    }

    public static async Task Run(string root)
    {
        Decoder();
        await Files(root);
    }

    /// <summary>--fighter-art &lt;folder for the pages&gt; [&lt;folder with a launcher's kept pictures&gt;]: only the menus with fighters,
    /// the second folder's in place of the made-up figures, to look at on one's own PC</summary>
    public static void Pages(string pages, string? own)
    {
        string root = Path.Combine(Path.GetTempPath(), "OpenSmash art test " + Guid.NewGuid().ToString("N"));
        foreach (string d in new[] { "runtime", "tools", "config" }) Directory.CreateDirectory(Path.Combine(root, d));
        File.WriteAllText(Path.Combine(root, "tools", "os_mods.py"), ""); File.WriteAllText(Path.Combine(root, "config", "version.ini"), "1");
        string game = new Project(root, Project.CurrentPlatform).GameExecutable;
        Directory.CreateDirectory(Path.GetDirectoryName(game)!); File.WriteAllText(game, "synthetic test fixture");
        Directory.CreateDirectory(pages);
        try
        {
            AppBuilder.Configure<App>().WithInterFont().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
            Render(root, pages, own);
        }
        finally { Directory.Delete(root, true); }
    }

    // (on the window's thread, which `await` above leaves)
    public static void Render(string root, string? screenshotDir, string? own = null)
    {
        var window = new MainWindow([], root, enableBackgroundActions: false);
        window.Show(); window.Width = 1440; window.Height = 810;
        var surface = window.Surface; surface.FrozenTime = 10; surface.ArenaSupported = true;
        SKBitmap Who(string name, int i)
        {
            string file = Path.Combine(own ?? "", $"chara_3_{name}_00.png");
            return own != null && File.Exists(file) ? SKBitmap.Decode(file, SKBitmap.DecodeBounds(file).WithColorType(SKColorType.Bgra8888).WithAlphaType(SKAlphaType.Premul)) : Figure(name, i);
        }
        byte[] Frame(string? name)
        {
            for (int i = 0; i < 2; i++) { surface.FrozenTime += 5; surface.InvalidateVisual(); window.CaptureRenderedFrame()?.Dispose(); }   // (the first shows the change's flash)
            surface.InvalidateVisual();
            using var frame = window.CaptureRenderedFrame();
            if (screenshotDir != null && name != null) frame!.Save(Path.Combine(screenshotDir, name + ".png"));
            using var bytes = new MemoryStream(); frame!.Save(bytes); return bytes.ToArray();
        }
        surface.Navigate("play");
        surface.Activate("play:open:vanilla"); Frame("fighters-none-menu"); surface.Activate("play:back");
        byte[] without = Frame("fighters-none");
        var names = OpenSmash.Visuals.ClassicSurface.ArtFighters;
        surface.SetFighterArt(names.Take(1).Select((f, i) => (f, i)).ToDictionary(f => f.f, f => FighterPicture.Of(Figure(f.f, f.i))));
        Check(Frame(null).SequenceEqual(without), "a picture whose fighters are not all there stays as it was");
        surface.SetFighterArt(names.Select((f, i) => (f, i)).ToDictionary(f => f.f, f => FighterPicture.Of(Who(f.f, f.i))));
        Check(!Frame("fighters-play").SequenceEqual(without), "the fighters arrive on a page that is already open");
        var hits = (List<(string Id, System.Drawing.RectangleF R)>)typeof(OpenSmash.Visuals.ClassicSurface).GetField("_hits", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(surface)!;
        var hover = typeof(OpenSmash.Visuals.ClassicSurface).GetField("_hover", BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (string menu in hits.Select(h => h.Id).Concat(["play:open:mods", "play:open:hdr", "play:open:arena"]).Where(id => id.StartsWith("play:open:")).Distinct().ToArray())
        {
            surface.Navigate("play"); hover.SetValue(surface, menu); Frame("fighters-" + menu[10..]);
            surface.Activate(menu);
            surface.FrozenTime += 5; hover.SetValue(surface, ""); Frame("fighters-" + menu[10..] + "-menu");
            foreach (string item in hits.Select(h => h.Id).Where(id => id.StartsWith("play:" + menu[10..] + ":")).ToArray())
            { hover.SetValue(surface, item); Frame("fighters-" + item[5..].Replace(':', '-')); }
            hover.SetValue(surface, ""); surface.Activate("play:back");
        }
        foreach (var (w, h) in new[] { (960, 540), (800, 1000), (960, 1040) })
        { window.Width = w; window.Height = h; surface.Navigate("play"); hover.SetValue(surface, ""); Frame($"fighters-play-{w}x{h}"); }
        window.Close();
    }
}
