// Letters the launcher's own font does not have (a name in Japanese in the English launcher, an emoji) come from a system font
// that has them, as Windows' own drawing does by itself. Everything Skia draws or measures goes through here.
using System.Collections.Concurrent;
using System.Drawing;
using SkiaSharp;
namespace OpenSmash.Visuals;
static class Faces
{
    static readonly ConcurrentDictionary<(IntPtr Face, int Letter), SKTypeface> For = new();

    /// <summary>what a line too long ends in: three full stops, or the sign that Chinese, Japanese and Korean have for it</summary>
    public static string Dots => OpenSmash.Launcher.UiLocale.Language is "ja" or "ko" or "zh-CN" ? "\u2026" : "...";

    /// <summary>a text's own ellipsis, which our font has at half height, as those full stops</summary>
    public static string Stops(string text) => text.Contains('\u2026') && Dots != "\u2026" ? text.Replace("\u2026", Dots) : text;

    static bool Has(SKPaint p, string text)
    {
        foreach (char c in text) if (c >= 0x250) return p.ContainsGlyphs(text);
        return true;
    }
    // Half of an emoji is left where a name was cut to its room, or came that way: Skia draws and measures nothing at all of such a text.
    static string Whole(string text)
    {
        static bool Half(string t, int i) => char.IsHighSurrogate(t[i]) ? i + 1 >= t.Length || !char.IsLowSurrogate(t[i + 1]) : char.IsLowSurrogate(t[i]) && (i == 0 || !char.IsHighSurrogate(t[i - 1]));
        for (int i = 0; i < text.Length; i++) if (char.IsSurrogate(text[i]) && Half(text, i)) return string.Concat(text.Where((_, at) => !char.IsSurrogate(text[at]) || !Half(text, at)));
        return text;
    }
    static SKTypeface FaceFor(SKTypeface own, int letter) => For.GetOrAdd((own.Handle, letter), _ =>
        own.ContainsGlyph(letter) ? own : SKFontManager.Default.MatchCharacter(null, own.FontStyle, [OpenSmash.Launcher.UiLocale.Language], letter) ?? own);
    static IEnumerable<(string Text, SKTypeface Face)> Runs(SKTypeface own, string text)
    {
        int from = 0; SKTypeface? face = null;
        for (int i = 0; i < text.Length;)
        {
            bool pair = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);
            var its = FaceFor(own, pair ? char.ConvertToUtf32(text[i], text[i + 1]) : text[i]);
            if (face != null && its.Handle != face.Handle) { yield return (text[from..i], face); from = i; }
            face = its; i += pair ? 2 : 1;
        }
        if (face != null) yield return (text[from..], face);
    }

    public static float Wide(this SKPaint p, string text)
    {
        text = Whole(text);
        if (Has(p, text)) return p.MeasureText(text);
        var own = p.Typeface; float w = 0;
        try { foreach (var (run, face) in Runs(own, text)) { p.Typeface = face; w += p.MeasureText(run); } } finally { p.Typeface = own; }
        return w;
    }
    public static void Write(this SKCanvas canvas, string text, float x, float y, SKPaint p)
    {
        text = Whole(text);
        if (Has(p, text)) { canvas.DrawText(text, x, y, p); return; }
        var own = p.Typeface;
        try { foreach (var (run, face) in Runs(own, text)) { p.Typeface = face; canvas.DrawText(run, x, y, p); x += p.MeasureText(run); } } finally { p.Typeface = own; }
    }
    public static SKPath Outline(this SKPaint p, string text, float x, float y)
    {
        text = Whole(text);
        if (Has(p, text)) return p.GetTextPath(text, x, y);
        var own = p.Typeface; var all = new SKPath();
        try { foreach (var (run, face) in Runs(own, text)) { p.Typeface = face; using var one = p.GetTextPath(run, x, y); all.AddPath(one); x += p.MeasureText(run); } } finally { p.Typeface = own; }
        return all;
    }
}
