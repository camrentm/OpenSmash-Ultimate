using System.Drawing;
using System.Globalization;
using System.Text.Json;

namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    static (string Key, string Value)[] ThemeDefaults() =>
        [("theme_accent", "#7C24E2"), ("theme_background", "#F0F1F4"), ("theme_text", "#161B20")];

    static bool ValidThemeColor(string value) => value.Length == 7 && value[0] == '#'
        && int.TryParse(value.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _);

    bool _logoColored;
    void ApplyLogoTheme()
    {
        if (_logoColored) return;
        using var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://OpenSmash.Avalonia/Assets/emblem-white.png"));
        using var source = SkiaSharp.SKBitmap.Decode(stream);
        var pixels = source.Pixels;
        for (int i = 0; i < pixels.Length; i++)
        {
            var pixel = pixels[i];
            // Separate the original white mark from its red cross, keeping edge coverage: the cross is yellow, as the main buttons.
            int white = Math.Min(pixel.Red, Math.Min(pixel.Green, pixel.Blue));
            int red = pixel.Red - white;
            byte Channel(byte cross) => (byte)((white * 255 + red * cross + 127) / 255);
            pixels[i] = new SkiaSharp.SKColor(Channel(255), Channel(204), Channel(40), pixel.Alpha);
        }
        var themed = new SkiaSharp.SKBitmap(source.Width, source.Height, source.ColorType, source.AlphaType) { Pixels = pixels };
        _logo?.Dispose();
        _logo = new Bitmap(themed);
        _logoColored = true;
        _themeWindowIcon = null;
    }

    Color Tint
    {
        get
        {
            var b = ArtworkTheme.Bg; float top = Math.Max(1f, Math.Max(b.R, Math.Max(b.G, b.B)));
            return ArtworkTheme.Mix(Color.FromArgb(255, (int)(b.R * 255 / top), (int)(b.G * 255 / top), (int)(b.B * 255 / top)), ArtworkTheme.Text, .25f);
        }
    }

    bool _smash = true;   // (the launcher's own colours: each page has its colour)

    void ApplyTheme()
    {
        Color Read(string key, string fallback) => Color.FromArgb(255,
            Color.FromArgb(int.Parse(_iniValues.GetValueOrDefault(key, fallback)[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
        ArtworkTheme.Accent = Read("theme_accent", "#7C24E2");
        ArtworkTheme.Bg = Read("theme_background", "#F0F1F4");
        ArtworkTheme.Text = Read("theme_text", "#161B20");
        bool defaults = ThemeDefaults().All(item => _iniValues.GetValueOrDefault(item.Key, item.Value) == item.Value);
        ArtworkTheme.Bg2 = defaults ? Color.FromArgb(252,252,253) : ArtworkTheme.Luminance(ArtworkTheme.Bg) > .5f ? ArtworkTheme.Mix(ArtworkTheme.Bg, Color.White, .75f) : ArtworkTheme.Mix(ArtworkTheme.Bg, Tint, .09f);
        ArtworkTheme.Bg3 = defaults ? Color.FromArgb(220,227,234) : ArtworkTheme.Mix(ArtworkTheme.Bg, Tint, .17f);
        ArtworkTheme.Muted = defaults ? Color.FromArgb(70,80,88) : ArtworkTheme.Mix(ArtworkTheme.Bg, ArtworkTheme.Text, .73f);
        ArtworkTheme.Dim = defaults ? Color.FromArgb(110,120,128) : ArtworkTheme.Mix(ArtworkTheme.Bg, ArtworkTheme.Text, .55f);
        ArtworkTheme.Accent2 = defaults ? Color.FromArgb(98,24,186) : ArtworkTheme.Mix(ArtworkTheme.Accent, ArtworkTheme.Bg, .2f);
        // the status colors, dark enough to read on a light palette
        bool light = ArtworkTheme.Luminance(ArtworkTheme.Bg) > .5f;
        ArtworkTheme.Ready = light ? Color.FromArgb(14,122,62) : Color.FromArgb(61,255,138);
        ArtworkTheme.Bad = light ? Color.FromArgb(196,36,28) : Color.FromArgb(255,107,97);
        ArtworkTheme.Warn = light ? Color.FromArgb(148,92,0) : Color.FromArgb(255,194,26);
        _smash = defaults; ArtworkTheme.Line = ArtworkTheme.Fade(ArtworkTheme.Text, .14f);
        ApplyLogoTheme();
        ApplyWindowIcon();
        _settingEdit.Background = Avalonia.Media.Brush.Parse(Hex(ArtworkTheme.Bg2));
        _settingEdit.Foreground = Avalonia.Media.Brush.Parse(Hex(ArtworkTheme.Text)); _username.Foreground = Avalonia.Media.Brush.Parse(Hex(OptInk));
        _settingEdit.SelectionBrush = _username.SelectionBrush = Avalonia.Media.Brush.Parse(Hex(PillYellow));
        _settingEdit.PlaceholderForeground = Avalonia.Media.Brush.Parse(Hex(ArtworkTheme.Dim));
        OwnBox(_settingEdit); OwnBox(_username);
        if (_marketplaceReady) _ = MarketplaceScript(ThemeScript());
        InvalidateVisual();
    }

    // The page draws the boxes to write in: under the pointer and while written in, the theme would lay its own black one with a red edge over them.
    static void OwnBox(Avalonia.Controls.TextBox box)
    {
        foreach (string state in new[] { "PointerOver", "Focused" })
        {
            box.Resources["TextControlBackground" + state] = box.Background;
            box.Resources["TextControlForeground" + state] = box.Foreground;
            box.Resources["TextControlBorderBrush" + state] = Avalonia.Media.Brushes.Transparent;
        }
        box.Resources["TextControlBorderThemeThicknessFocused"] = new Avalonia.Thickness(0);
    }
    static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    string ThemeScript()
    {
        var colors = new Dictionary<string,string>
        {
            ["--bg"] = Hex(ArtworkTheme.Bg), ["--bg-2"] = Hex(ArtworkTheme.Bg2), ["--bg-3"] = Hex(ArtworkTheme.Bg3),
            ["--text"] = Hex(ArtworkTheme.Text), ["--muted"] = Hex(ArtworkTheme.Muted), ["--dim"] = Hex(ArtworkTheme.Dim),
            ["--accent"] = Hex(ArtworkTheme.Accent), ["--accent2"] = Hex(ArtworkTheme.Accent2), ["--on-accent"] = Hex(ArtworkTheme.OnAccent),
            ["--ok"] = Hex(ArtworkTheme.Ready), ["--bad"] = Hex(ArtworkTheme.Bad), ["--amber"] = Hex(ArtworkTheme.Warn)
        };
        return "Object.entries(" + JsonSerializer.Serialize(colors) + ").forEach(([key,value])=>document.documentElement.style.setProperty(key,value));";
    }
}
