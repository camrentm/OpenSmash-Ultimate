using System.Reflection;
using OpenSmash;
using OpenSmash.Core;
using OpenSmash.Visuals;

static class ThemeChecks
{
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS " + message); }
    static SkiaSharp.SKColor LogoPixel(ClassicSurface surface, int x, int y)
    {
        var logo = typeof(ClassicSurface).GetField("_logo", BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(surface)!;
        var bitmap = (SkiaSharp.SKBitmap)logo.GetType().GetProperty("Native")!.GetValue(logo)!;
        return bitmap.GetPixel(x,y);
    }

    public static void Run(string temporary)
    {
        string root = Path.Combine(temporary, "theme-checks");
        Directory.CreateDirectory(Path.Combine(root,"tools"));
        Directory.CreateDirectory(Path.Combine(root,"runtime"));
        File.WriteAllText(Path.Combine(root,"tools","os_mods.py"), "");
        var project = new Project(root, Project.CurrentPlatform);
        string ini = project.ConfigFile("launcher.ini");
        // (colours chosen in an earlier version: left in the file, no longer used)
        string saved = "[other]\nkeep = yes\n[theme]\ntheme_accent = #88C0D0\ntheme_background = #2E3440\ntheme_text = #ECEFF4\npreset = builtin%3ANord\n";
        File.WriteAllText(ini,saved);
        var window = new MainWindow([],root,enableBackgroundActions:false);
        var surface = window.Surface; surface.GetSetting("volume");
        var colors = (ArtworkTheme)typeof(ClassicSurface).GetField("ArtworkTheme",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(surface)!;
        Check(colors.Bg.ToArgb()==System.Drawing.Color.FromArgb(240,241,244).ToArgb() && colors.Text.ToArgb()==System.Drawing.Color.FromArgb(22,27,32).ToArgb(), "there is one look: colors saved by an earlier version are not used");
        var rows = ((Array)typeof(ClassicSurface).GetField("_settings",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(surface)!).Cast<object>().Select(r => (string)r.GetType().GetField("Key")!.GetValue(r)!).ToArray();
        Check(rows.Length > 20 && !rows.Any(r => r.StartsWith("theme")), "Settings has no Theme row");
        var (cross, mark) = (new SkiaSharp.SKColor(255,204,40), new SkiaSharp.SKColor(255,255,255));
        Check(LogoPixel(surface,170,100)==cross && LogoPixel(surface,300,100)==mark, "the logo is white with a yellow cross");
        Check(LogoPixel(surface,0,0).Alpha==0, "the logo preserves transparency");
        if(OperatingSystem.IsWindows())
        {
            // GDI+ must draw each weight's own face: another one, or a thickened regular one, has other widths.
            var body=((OpenSmash.Visuals.ArtworkTheme)typeof(OpenSmash.Visuals.ClassicSurface).GetField("ArtworkTheme",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(surface)!);
            using var bitmap=new System.Drawing.Bitmap(8,8);using var g=System.Drawing.Graphics.FromImage(bitmap);
            foreach(var (face,font) in new[]{("Medium",body.Body(100)),("ExtraBold",body.Body(100,true)),("Black",body.Heavy(100))})
            {
                using var paint=font.Paint(System.Drawing.Color.White);
                float drawn=g.MeasureString("Display and Graphics",font.Windows,100000,System.Drawing.StringFormat.GenericTypographic).Width,meant=paint.MeasureText("Display and Graphics");
                Check(Math.Abs(drawn-meant)<meant*.02f, $"Windows draws M PLUS 1p {face} itself ({drawn:0} wide, the face is {meant:0})");
                font.Dispose();
            }
        }
        Check(ArtworkTheme.Luminance(colors.Ready)<.3f, "status text is dark on the light page");
        byte[] bytes = (byte[])typeof(ClassicSurface).GetMethod("MakeThemeIcon",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(surface,null)!;
        using (var reader = new BinaryReader(new MemoryStream(bytes)))
        {
            Check(reader.ReadUInt16()==0 && reader.ReadUInt16()==1 && reader.ReadUInt16()==6, "Windows icon contains six resolutions");
            reader.BaseStream.Position=6+5*16+8;
            int length=reader.ReadInt32(), offset=reader.ReadInt32();
            using var bitmap = SkiaSharp.SKBitmap.Decode(bytes.AsSpan(offset,length).ToArray());
            Check(bitmap.Width==256 && bitmap.GetPixel(85,50)==cross, "Windows icon pixels use the logo's yellow");
        }
        Check(File.ReadAllText(ini)==saved, "launcher.ini is left as it was");
        window.Close();
    }
}
