// The posts as the game shows them (OpenSmash.Core/NewsExport.cs has the format, runtime/gpu_menu.c news_draw shows it): a
// full-screen card a post, in the News page's look: the title and the words left, the picture right, on the plain page. The
// game draws the buttons itself, animated, at the places Hits gives; with no slant (Cut 0) they are straight, as this
// launcher's are. Their words, the page number, the NEWS tab's word and the pad buttons' letters go as small pictures in a
// strip under the card. (LauncherForm.Notices.cs NewsCard is the Windows launcher's, in its look.)
using System.Drawing;
using System.Runtime.InteropServices;
using OpenSmash.Core;
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    /// <summary>a small picture of the strip, straight alpha</summary>
    sealed record NewsInk(int W, int H, byte[] Rgba);

    /// <summary>The posts for the game. One whose page this launcher does not have (Ranked, where SSBU Arena has no build)
    /// goes without it: the game's button then opens the post's link, as the News page's does.</summary>
    internal List<Notice> NewsForGame() => _news.Select(n => n.Page == "" || NewsPageHere(n.Page) ? n : new Notice
    {
        Id = n.Id, Title = n.Title, Subtitle = n.Subtitle, Text = n.Text, Button = n.Button, Url = n.Url, Image = n.Image, From = n.From, Until = n.Until,
    }).ToList();

    /// <summary>the card of post i, W x H pixels (NewsExport.CardSize) and its strip</summary>
    internal NewsExport.Card NewsCard(IReadOnlyList<Notice> posts, int i, int W, int H)
    {
        var post = posts[i];
        float s = H / 720f, k = H / 1080f;   // (k: the game's news is laid out in 1080 lines)
        bool button = post.Page != "" || Notices.SafeLink(post.Url) != "";
        float left = 96 * s, right = W - 96 * s, top = 150 * s, bottom = 600 * s;
        var hits = new List<NewsExport.Hit>();
        var pics = new List<NewsExport.Pic>();
        bool picture = _newsImages.TryGetValue(post.Id, out var img);
        float tw = (picture ? 464 : 880) * s, titlePx = picture ? 36 : 44, textPx = picture ? 18 : 20;   // (without a picture the words are the page: larger)
        var ink = NewsStrip(post, button, i, posts.Count, k, tw - 96 * k);
        int strip = PackNewsStrip(ink, W, H, pics);

        using var bmp = new Bitmap(W, H + strip);
        using (var g = Graphics.FromImage(bmp))
        {
            // (4 rows of background under the card: its bottom edge is sampled with them)
            using (var b = new SolidBrush(ArtworkTheme.Bg)) g.FillRectangle(b, 0, 0, W, H + 4);
            var at = g.Save();
            g.TranslateTransform(left, 72 * s - TitleTop(46 * s));
            using (var b = new SolidBrush(ArtworkTheme.Text)) g.FillPath(b, TitlePath("News", 46 * s));
            g.Restore(at);

            if (picture)
            {
                float ix = left + tw + 48 * s, iw = right - ix, ih = Math.Min(iw * img!.Height / img.Width, bottom - top);
                float z = Math.Max(iw / img.Width, ih / img.Height), dw = img.Width * z, dh = img.Height * z;
                using var clip = ArtworkTheme.RoundRect(ix, top, iw, ih, ArtworkTheme.PanelRadius * s);
                at = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                g.DrawImage(img, new RectangleF(ix + (iw - dw) / 2, top + (ih - dh) / 2, dw, dh), 1);
                g.Restore(at);
            }

            float y = top, bh = 46 * s, end = button ? bottom - bh - 24 * s : bottom;
            // (a long title or text in smaller letters rather than cut)
            for (float px = titlePx; post.Title != ""; px -= 4)
            {
                var tf = FB(px * s, true);
                var lines = Wrap2(g, post.Title, tf, tw);
                if (px > 20 && lines[^1].EndsWith('…') && !post.Title.EndsWith('…')) continue;
                foreach (string line in lines) { DrawNewsLine(g, line, tf, ArtworkTheme.Text, left, y, (px + 6) * s); y += (px + 8) * s; }
                break;
            }
            if (post.Subtitle != "") { var f = FB(textPx * s, true); DrawNewsLine(g, Fit(g, post.Subtitle, f, tw), f, ArtworkTheme.Muted, left, y + 2 * s, 24 * s); y += 32 * s; }
            y += 16 * s;
            var bf = FB(textPx * s);
            float textH = 0;
            for (float px = textPx; px >= 14; px--)
            {
                bf = FB(px * s);
                textH = g.MeasureString(post.Text, bf, (int)tw).Height + 4 * s;
                if (textH <= end - y) break;
            }
            textH = Math.Min(textH, end - y);
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit })
            using (var b = new SolidBrush(ArtworkTheme.Text)) g.DrawString(post.Text, bf, b, new RectangleF(left - 2 * s, y, tw, textH), sf);
            y += textH;
            // (as wide as the words, and the A picture and the mark the game adds, need)
            if (button) hits.Add(new("act", left, y + 24 * s, ink["label.act"].W + 96 * k, bh, 0));
        }

        // the foot: Close, then Previous and Next, whose places are kept when one is not there
        float fx = left, fh = 38 * s, fy = 642 * s;
        void Foot(string name, string words, bool there)
        {
            float w = Math.Max(150 * k, (there ? ink["label." + name].W : NewsWords(words, 24 * k).W) + 84 * k);
            if (there) hits.Add(new(name, fx, fy, w, fh, 0));
            fx += w + 14 * s;
        }
        Foot("close", "Close", true);
        if (posts.Count > 1)
        {
            fx += 14 * s;
            Foot("back", "Previous", i > 0);
            Foot("fwd", "Next", i < posts.Count - 1);
        }

        int stride = bmp.Native.RowBytes, rows = H + strip;
        var bgra = new byte[stride * rows];
        Marshal.Copy(bmp.Native.GetPixels(), bgra, 0, bgra.Length);
        var rgba = NewsExport.FromBgra(bgra, W, rows, stride);   // (the card is opaque and the strip still clear: premultiplied or not is the same)
        foreach (var q in pics)
            for (int row = 0; row < q.H; row++) Buffer.BlockCopy(ink[q.Name].Rgba, row * q.W * 4, rgba, ((q.Y + row) * W + q.X) * 4, q.W * 4);
        return new(W, rows, rgba, hits, H, pics);
    }

    // The strip's pictures (NewsExport.Pics) at the sizes the game draws them (runtime/gpu_menu.c news_buttons, news_tab_draw,
    // news_letter), in 1080 lines times k.
    Dictionary<string, NewsInk> NewsStrip(Notice post, bool button, int i, int count, float k, float actMax)
    {
        var o = new Dictionary<string, NewsInk>();
        if (button)
        {
            string words = post.Button != "" ? post.Button : UiLocale.Text("Open");
            var act = NewsWords(words, 26 * k, localize: false);
            o["label.act"] = act.W <= actMax ? act : NewsWords(words, 26 * k * (actMax - 8) / act.W, localize: false);
        }
        o["label.close"] = NewsWords("Close", 24 * k);
        if (i > 0) o["label.back"] = NewsWords("Previous", 24 * k);
        if (i < count - 1) o["label.fwd"] = NewsWords("Next", 24 * k);
        if (count > 1) o["page"] = NewsWords($"{i + 1} / {count}", 24 * k, localize: false);
        o["word.news"] = NewsWords("NEWS", 32 * 1.35f * k, 5 * 1.35f * k, localize: false);
        o["letter.Y"] = NewsWords("Y", 16 * 1.35f * 1.15f * k, localize: false);
        o["letter.X"] = NewsWords("X", 16 * 1.35f * 1.15f * k, localize: false);
        o["letter.A"] = NewsWords("A", 13 * 1.15f * k, localize: false);
        return o;
    }

    // Words in bold letters em pixels high, white on clear (the game colours them), cropped to them with 3 pixels round;
    // as far above the capitals' middle as below it, since the game centres them (a "y" would push its word up);
    // edge: a dark rim that wide under the white. The clear pixels have the outer colour, so that the game's smoothing blends
    // no dark fringe in.
    NewsInk NewsWords(string text, float em, float edge = 0, bool localize = true)
    {
        if (localize) text = UiLocale.Text(text);
        using var font = ArtworkTheme.Body(em, true);
        using var path = new GraphicsPath();
        path.AddString(text, font.FontFamily, (int)font.Style, em, PointF.Empty, ArtworkTheme.Typo);
        var b = path.GetBounds();
        var (cap, top) = ArtworkTheme.Caps(font);
        float pad = 3 + edge / 2, middle = top + cap / 2, half = Math.Max(middle - b.Top, b.Bottom - middle);
        int w = Math.Max(1, (int)Math.Ceiling(b.Width + 2 * pad)), h = Math.Max(1, (int)Math.Ceiling(2 * (half + pad)));
        using var bmp = new Bitmap(w, h);
        const int Rim = 17;
        using (var g = Graphics.FromImage(bmp))
        {
            g.TranslateTransform(pad - b.X, h / 2f - middle);
            if (edge > 0) using (var pen = new Pen(Color.FromArgb(Rim, Rim, Rim), edge)) g.DrawPath(pen, path);
            using var white = new SolidBrush(Color.White);
            g.FillPath(white, path);
        }
        int stride = bmp.Native.RowBytes;
        var px = new byte[stride * h];
        Marshal.Copy(bmp.Native.GetPixels(), px, 0, px.Length);
        var rgba = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {   // (grey only: one channel says it; premultiplied back to straight)
                int from = y * stride + x * 4, to = (y * w + x) * 4, a = px[from + 3];
                byte c = a == 0 ? (byte)(edge > 0 ? Rim : 255) : (byte)Math.Min(255, (px[from] * 255 + a / 2) / a);
                rgba[to] = rgba[to + 1] = rgba[to + 2] = c; rgba[to + 3] = (byte)a;
            }
        return new(w, h, rgba);
    }

    // The pictures in rows under the card, 8 pixels apart; what does not fit NewsExport.MaxStrip is left out. Returns the
    // strip's height.
    static int PackNewsStrip(Dictionary<string, NewsInk> ink, int W, int H, List<NewsExport.Pic> pics)
    {
        int x = 8, y = H + 8, row = 0, bottom = H + 16;
        foreach (string name in NewsExport.Pics)
        {
            if (!ink.TryGetValue(name, out var p)) continue;
            if (x + p.W + 8 > W) { x = 8; y += row + 8; row = 0; }
            if (p.W + 16 > W || y + p.H + 8 > H + NewsExport.MaxStrip) continue;
            pics.Add(new(name, x, y, p.W, p.H));
            x += p.W + 8;
            row = Math.Max(row, p.H);
            bottom = Math.Max(bottom, y + p.H + 8);
        }
        return bottom - H;
    }
}
