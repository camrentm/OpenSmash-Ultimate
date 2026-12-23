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
        File.WriteAllText(ini,"[other]\nkeep = yes\n[theme]\ntheme_accent = invalid\n");
        var window = new MainWindow([],root,enableBackgroundActions:false);
        var surface = window.Surface;
        Check(surface.GetSetting("theme_accent")=="#7C24E2" && surface.GetSetting("theme_preset")=="builtin:OpenSmash", "invalid saved color falls back to the OpenSmash palette");
        surface.ChangeSetting("theme_preset", "builtin:Tokyo Night");
        var (cross, mark) = (new SkiaSharp.SKColor(255,204,40), new SkiaSharp.SKColor(255,255,255));
        Check(LogoPixel(surface,170,100)==cross && LogoPixel(surface,300,100)==mark, "the logo is white with a yellow cross in every palette: its bar is always black");
        Check(LogoPixel(surface,0,0).Alpha==0, "the logo preserves transparency");
        Check(File.ReadAllText(ini).Contains("keep = yes"), "theme saves preserve unrelated preferences");
        string saved = File.ReadAllText(ini);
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
        surface.ChangeSetting("theme_preset","builtin:Solarized Light");
        Check(OpenSmash.Visuals.ArtworkTheme.Luminance(((OpenSmash.Visuals.ArtworkTheme)typeof(OpenSmash.Visuals.ClassicSurface).GetField("ArtworkTheme",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(surface)!).Ready)<.3f, "status text is dark on a light palette");
        surface.ChangeSetting("theme_preset","builtin:Tokyo Night");
        surface.ChangeSetting("theme_accent","#123456");
        surface.ChangeSetting("theme_preset","builtin:No such palette");
        Check(File.ReadAllText(ini)==saved && surface.GetSetting("theme_accent")=="#7AA2F7", "only a listed palette can change the saved colors");
        var reopened = new MainWindow([],root,enableBackgroundActions:false);
        Check(reopened.Surface.GetSetting("theme_preset")=="builtin:Tokyo Night" && reopened.Surface.GetSetting("theme_background")=="#1A1B26", "theme persists after reopening");
        string script = (string)typeof(ClassicSurface).GetMethod("ThemeScript",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(reopened.Surface,null)!;
        Check(script.Contains("#7AA2F7") && script.Contains("--accent"), "marketplace receives the palette");
        reopened.Surface.ChangeSetting("theme_preset","builtin:OpenSmash");
        Check(reopened.Surface.GetSetting("theme_accent")=="#7C24E2" && reopened.Surface.GetSetting("theme_text")=="#161B20", "the OpenSmash palette restores the original colors");
        Check(surface.GetSetting("theme_accent")=="#7AA2F7", "theme changes do not leak between windows");
        reopened.Close(); window.Close();
    }
}
