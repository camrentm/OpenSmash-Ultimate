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
        Check(surface.GetSetting("theme_accent")=="#FF3B30" && surface.GetSetting("theme_preset")=="builtin:OpenSmash", "invalid saved color falls back to the OpenSmash palette");
        surface.ChangeSetting("theme_preset", "builtin:Tokyo Night");
        Check(LogoPixel(surface,170,100)==new SkiaSharp.SKColor(0x7A,0xA2,0xF7), "logo cross follows the palette's accent");
        Check(LogoPixel(surface,300,100)==new SkiaSharp.SKColor(0xC0,0xCA,0xF5), "logo mark follows the palette's text color");
        Check(LogoPixel(surface,0,0).Alpha==0, "themed logo preserves transparency");
        Check(File.ReadAllText(ini).Contains("keep = yes"), "theme saves preserve unrelated preferences");
        string saved = File.ReadAllText(ini);
        if(OperatingSystem.IsWindows())
        {
            // GDI+ must draw the bold face itself: a thickened regular face is narrower than it.
            var body=((OpenSmash.Visuals.ArtworkTheme)typeof(OpenSmash.Visuals.ClassicSurface).GetField("ArtworkTheme",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(surface)!);
            using var bold=body.Body(100,true);using var paint=bold.Paint(System.Drawing.Color.White);
            using var bitmap=new System.Drawing.Bitmap(8,8);using var g=System.Drawing.Graphics.FromImage(bitmap);
            float drawn=g.MeasureString("Display and Graphics",bold.Windows,100000,System.Drawing.StringFormat.GenericTypographic).Width,meant=paint.MeasureText("Display and Graphics");
            Check(Math.Abs(drawn-meant)<meant*.02f, $"Windows draws Inter Bold for bold text ({drawn:0} wide, the face is {meant:0})");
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
        Check(reopened.Surface.GetSetting("theme_accent")=="#FF3B30" && reopened.Surface.GetSetting("theme_text")=="#F4F4F2", "the OpenSmash palette restores the original colors");
        Check(surface.GetSetting("theme_accent")=="#7AA2F7", "theme changes do not leak between windows");
        Check(LogoPixel(reopened.Surface,170,100)==new SkiaSharp.SKColor(255,59,48), "logo returns to the default accent");
        reopened.Close(); window.Close();
    }
}
