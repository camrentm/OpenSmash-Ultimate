// The News page: posts from the OpenSmash team (OpenSmash.Core/Notices.cs, fetched once at start by MainWindow.News.cs), laid
// out as the game's own News: a black top with an envelope and a yellow line under it, a wall of pictures with their titles,
// and a page for the opened post with its picture on the left, its text on the right and at most one button. A post without a
// picture gets one drawn here (its version in large figures, or a mark). A post is read (config/news_read.txt, shared with
// the game) once it is opened; until then it wears a "New" tag, and News in the header a dot.
using System.Drawing;
using Avalonia.Input;
using OpenSmash.Core;
using SkiaSharp;
namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    List<Notice> _news = [];
    HashSet<string> _newsRead = [], _newsSeen = [];
    readonly Dictionary<string, Bitmap> _newsImages = [];
    int _newsSel;
    double _newsSelAt;

    Notice? NewsPost => _newsSel >= 0 && _newsSel < _news.Count ? _news[_newsSel] : null;
    bool NewsUnseen => _news.Any(n => !_newsRead.Contains(n.Id));

    public void SetNews(List<Notice> posts)
    {
        _news = posts;
        NewsReadReload();
        if (_view == "news") NewsEnter();
        InvalidateVisual();
    }

    /// <summary>a post's picture (a PNG of a checked size: Notices.FetchImage)</summary>
    public void SetNewsImage(string id, byte[] png)
    {
        if (SKBitmap.Decode(png) is not { } decoded) return;
        if (_newsImages.Remove(id, out var old)) old.Dispose();
        _newsImages[id] = new Bitmap(decoded);
        InvalidateVisual();
    }

    /// <summary>which posts were read, from the files again: the game's own news writes them too</summary>
    public void NewsReadReload()
    {
        if (Project == null) return;
        _newsRead = Notices.Seen(Project.ConfigFile(Notices.ReadFile));
        _newsSeen = Notices.Seen(Project.ConfigFile(Notices.SeenFile));
        InvalidateVisual();
    }

    // ---- the wall and the opened post ----
    static readonly Color NewsYellow = Color.FromArgb(255, 255, 241, 0), NewsOrange = Color.FromArgb(255, 255, 146, 22);
    const float NewsBand = 56, NewsRule = 6, NewsGap = 10, NewsMove = .24f;
    bool _newsOpen;
    double _newsOpenAt = -9;
    float _newsScroll, _newsScrollShown;
    double _newsScrollAt;
    string _newsHover = "";

    // the first post not read yet, else the one last looked at
    void NewsEnter()
    {
        _newsOpen = false; _newsOpenAt = -9; _newsHover = _hover;
        int unread = _news.FindIndex(n => !_newsRead.Contains(n.Id));
        SelectNews(unread >= 0 ? unread : _newsSel);
        _newsScrollShown = _newsScroll;
    }

    void SelectNews(int i, bool show = true)
    {
        if (_news.Count == 0) return;
        _newsSel = Math.Clamp(i, 0, _news.Count - 1);
        _newsSelAt = Now;
        if (show) NewsShowSelected();
        InvalidateVisual();
    }

    void OpenNewsPost(int i)
    {
        if (_news.Count == 0) return;
        bool turned = _newsOpen;   // (from one post to the next: no flight from the wall)
        SelectNews(i);
        _newsOpen = true; if (!turned) _newsOpenAt = Now;
        string id = _news[_newsSel].Id;
        if (Project != null && _newsSeen.Add(id)) Notices.MarkSeen(Project.ConfigFile(Notices.SeenFile), id);
        if (Project != null && _newsRead.Add(id)) Notices.MarkRead(Project.ConfigFile(Notices.ReadFile), id);
    }

    /// <summary>from an opened post back to the wall; false when none is open</summary>
    bool NewsBack()
    {
        if (!_newsOpen) return false;
        _newsOpen = false; _newsOpenAt = Now; _newsHover = _hover;
        InvalidateVisual();
        return true;
    }

    // The post's button: the page of this launcher it names when there is one here, else its link.
    bool NewsPageHere(string? page) => page == "ranked" && RankedShown;
    bool NewsOpensPage => NewsPageHere(NewsPost?.Page);
    bool NewsHasButton => NewsPost is { Button.Length: > 0 } && (NewsOpensPage || NewsPost.Url.Length > 0);

    bool ActivateNews(string id)
    {
        if (id == "nav:back" && _view == "news") return NewsBack();
        if (!id.StartsWith("news:")) return false;
        if (id == "news:open")
        {
            if (NewsOpensPage) OpenNewsPage(NewsPost!.Page);
            else if (NewsHasButton) ActionRequested?.Invoke("newslink");
        }
        else if (int.TryParse(id.AsSpan(5), out int i)) OpenNewsPost(i);
        return true;
    }
    /// <summary>a post's page (Notices.Pages), from the News page or the game's news: Ranked's menu under Play</summary>
    internal void OpenNewsPage(string page)
    {
        if (!NewsPageHere(page) || IsInstaller || HasPrompt) return;
        OpenPlayPage(); _keys = true; _hover = ""; OpenPlayMenu("arena");
    }
    /// <summary>the shown post's link (https, one of the project's own sites: Notices.SafeLink)</summary>
    public string NewsLink => Notices.SafeLink(NewsPost?.Url ?? "");

    bool HandleNewsKey(Key key)
    {
        if (_newsOpen)
        {
            if (key is Key.Left or Key.Right) { int to = _newsSel + (key == Key.Left ? -1 : 1); if (to >= 0 && to < _news.Count) OpenNewsPost(to); }
            else if (key == Key.Enter) Activate("news:open");
            else if (key == Key.Back) NewsBack();
            else return false;
            return true;
        }
        int cols = NewsColumns, at = _newsSel;
        if (key == Key.Left) at--;
        else if (key == Key.Right) at++;
        else if (key == Key.Up) at = at >= cols ? at - cols : at;
        else if (key == Key.Down) at = at + cols < _news.Count ? at + cols : at / cols < (_news.Count - 1) / cols ? _news.Count - 1 : at;
        else if (key == Key.Enter) { OpenNewsPost(at); return true; }
        else return false;
        if (at != _newsSel && at >= 0 && at < _news.Count) SelectNews(at);
        return true;
    }

    void NewsWheel(double dy) { if (!_newsOpen) _newsScroll = Math.Clamp(_newsScroll - (float)dy * 60, 0, NewsScrollMax); }

    // ---- where things are ----
    float NewsTop => HeaderH + NewsBand + NewsRule;
    // (three pictures side by side, as in the game; two larger ones when there are no more than two posts)
    int NewsColumns => Math.Clamp((int)((ClientSize.Width / _s - 2 * Gutter + NewsGap) / (250 + NewsGap)), 1, _news.Count <= 2 ? 2 : 3);
    (float W, float Picture, float H) NewsCardSize
    {
        get
        {
            int cols = NewsColumns;
            float cw = ClientSize.Width / _s - 2 * Gutter, w = (cw - (cols - 1) * NewsGap) / cols, picture = w * 9 / 16;
            return (w, picture, picture + (w < 320 ? 64 : cols == 3 ? 46 : 54));   // (narrow cards: titles in two lines)
        }
    }
    float NewsRoom => ClientSize.Height / _s - StatusH - NewsTop;
    float NewsScrollMax => _news.Count == 0 ? 0 : Math.Max(0, 18 + ((_news.Count - 1) / NewsColumns + 1) * (NewsCardSize.H + NewsGap) - NewsGap + 18 - NewsRoom);
    RectangleF NewsCardPlace(int i)
    {
        float s = _s; var (w, _, h) = NewsCardSize; int cols = NewsColumns;
        return new((Gutter + i % cols * (w + NewsGap)) * s, (NewsTop + 18 + i / cols * (h + NewsGap) - _newsScrollShown) * s, w * s, h * s);
    }
    void NewsShowSelected()
    {
        if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
        float h = NewsCardSize.H, y = _newsSel / NewsColumns * (h + NewsGap);
        _newsScroll = Math.Clamp(Math.Clamp(_newsScroll, y + h + 36 - NewsRoom, Math.Max(y, y + h + 36 - NewsRoom)), 0, NewsScrollMax);
    }

    // ---- painting ----
    // (a post's own words are drawn as they are, never looked up for a translation; a letter the heavy face lacks: all bold)
    Font NewsHeavy(string text, float px) => FH(px) is var f && f.FontFamily.Face.ContainsGlyphs(text) ? f : FB(px, true);
    string NewsFit(Graphics g, string text, Font f, float max)
    {   // (with three full stops: the heavy face draws "…" at half height)
        if (ArtworkTheme.TextWidth(g, text, f, 0, false) <= max) return text;
        while (text.Length > 1 && ArtworkTheme.TextWidth(g, text + "...", f, 0, false) > max) text = text[..^1];
        return text.TrimEnd() + "...";
    }
    void DrawNewsLine(Graphics g, string text, Font f, Color ink, float x, float y, float h, float middle = 0)
    {
        var (cap, top) = ArtworkTheme.Caps(f);
        if (middle > 0) x += (middle - ArtworkTheme.TextWidth(g, text, f, 0, false)) / 2;
        using var b = new SolidBrush(ink);
        g.DrawString(text, f, b, x, y + (h - cap) / 2 - top, ArtworkTheme.Typo);
    }

    void PaintNews(Graphics g, int W, int H)
    {
        float s = _s, bottom = H - StatusH * s;
        // the wall follows the wheel and the arrows quickly, not at once
        float dt = (float)Math.Clamp(Now - _newsScrollAt, 0, 1); _newsScrollAt = Now;
        _newsScroll = Math.Clamp(_newsScroll, 0, NewsScrollMax);
        _newsScrollShown += (_newsScroll - _newsScrollShown) * (1 - MathF.Exp(-dt * 18));
        if (Math.Abs(_newsScroll - _newsScrollShown) < .3f) _newsScrollShown = _newsScroll;

        float move = Clamp01((float)(Now - _newsOpenAt) / NewsMove), open = ArtworkTheme.Ease(_newsOpen ? move : 1 - move);
        if (open < 1) PaintNewsWall(g, W, bottom, !_newsOpen);
        if (NewsPost is { } post && open > 0) PaintNewsPost(g, post, W, bottom, open);
        _alpha = 1;
    }

    void PaintNewsWall(Graphics g, int W, float bottom, bool live)
    {
        float s = _s, top = NewsTop * s;
        using (var b = new SolidBrush(Color.FromArgb(255, 235, 235, 235))) g.FillRectangle(b, 0, HeaderH * s, W, bottom - HeaderH * s);
        if (_news.Count == 0) PaintNoNews(g, W, top, bottom);
        else
        {
            if (live && _hover != _newsHover) { _newsHover = _hover; if (_hover.StartsWith("news:") && int.TryParse(_hover.AsSpan(5), out int under) && under != _newsSel) SelectNews(under, false); }
            var st = g.Save();
            g.SetClip(new RectangleF(0, top, W, bottom - top));
            for (int i = 0; i < _news.Count; i++) if (i != _newsSel) PaintNewsCard(g, i, top, bottom, live);
            PaintNewsCard(g, _newsSel, top, bottom, live);   // (last: its frame lies over its neighbours)
            g.Restore(st);
            if (live && NewsPost is { } post) _help = post.Subtitle;
        }
        PaintNewsBand(g, W);
    }

    // The black top: the envelope and the page's name in yellow, dots growing towards the right, a yellow line below.
    void PaintNewsBand(Graphics g, int W)
    {
        float s = _s, y = HeaderH * s - 1, h = NewsBand * s + 1;
        g.DrawImage(Drawn("news:band", W, h, (to, w, h) =>
        {
            using (var b = new SolidBrush(Color.Black)) to.FillRectangle(b, 0, 0, w, h);
            NewsDots(to, w, h, Color.FromArgb(255, 74, 74, 74), 13.5f * s, (x, _) => (x / w - .52f) / .44f);
        }), new RectangleF(0, y, W, h), _alpha);
        using (var b = new SolidBrush(A(NewsYellow))) g.FillRectangle(b, 0, y + h, W, NewsRule * s);
        for (int i = 0; i < 5; i++) using (var b = new SolidBrush(A(ArtworkTheme.Fade(Color.Black, .11f - .02f * i)))) g.FillRectangle(b, 0, y + h + (NewsRule + i) * s, W, s);
        float cy = y + h / 2, u = 46 * s / 48, x = Gutter * s, px = 29 * s;
        DrawMark(g, "news", (a, b) => new(x + a * u, cy + (b - 24) * u), NewsYellow);
        PaintName(g, "News", x + 62 * s + NameWidth("News", px) / 2, cy, px, NewsYellow, 0, Color.Transparent);
    }

    // Dots in staggered rows; `size` from 0 (none) to 1 (they touch and run together).
    void NewsDots(Graphics g, float w, float h, Color c, float step, Func<float, float, float> size)
    {
        using var p = new GraphicsPath();
        float row = step / 2; bool any = false;
        for (int j = 0; j * row < h + step; j++)
            for (float x = j % 2 * step / 2; x < w + step; x += step)
            {
                float r = Clamp01(size(x, j * row)) * step * .46f;
                if (r < .5f) continue;
                p.AddEllipse(new RectangleF(x - r, j * row - r, 2 * r, 2 * r)); any = true;
            }
        if (any) using (var b = new SolidBrush(c)) g.FillPath(b, p);
    }

    void PaintNewsCard(Graphics g, int i, float top, float bottom, bool live)
    {
        float s = _s; var r = NewsCardPlace(i); var post = _news[i]; bool on = i == _newsSel;
        if (r.Bottom < top - 12 * s || r.Y > bottom + 12 * s) return;
        float t = (float)(Now - _viewAt), late = .03f + Math.Min(5, i - (int)(_newsScrollShown / (NewsCardSize.H + NewsGap)) * NewsColumns) * .03f;
        var st = PushFade(g, ArtworkTheme.Ease(Clamp01((t - late) / .2f)), 26 * s);
        float since = (float)(Now - _newsSelAt), ph = NewsCardSize.Picture * s;
        for (int k = 3; k > 0; k--) using (var b = new SolidBrush(A(ArtworkTheme.Fade(Color.Black, .07f)))) g.FillRectangle(b, r.X - k * .6f * s, r.Y + .5f * s, r.Width + k * 1.2f * s, r.Height + k * .9f * s);
        if (on)
        {   // (the frame closes in on it)
            float o = (8 + 9 * (1 - ArtworkTheme.Ease(Clamp01(since / .18f)))) * s;
            using var b = new SolidBrush(A(NewsOrange)); g.FillRectangle(b, r.X - o, r.Y - o, r.Width + 2 * o, r.Height + 2 * o);
        }
        using (var b = new SolidBrush(A(Color.White))) g.FillRectangle(b, r.X, r.Y, r.Width, r.Height);
        g.DrawImage(NewsPicture(post, r.Width, ph), new RectangleF(r.X, r.Y, MathF.Ceiling(r.Width), MathF.Ceiling(ph)), _alpha);
        bool narrow = r.Width < 320 * s; float px = (NewsColumns == 3 || narrow ? 17 : 20) * s, lh = 24 * s; var f = NewsHeavy(post.Title, px);
        List<string> title = narrow ? NewsLines(g, post.Title, f, r.Width - 28 * s) : [post.Title];
        if (title.Count > 2) title = [title[0], string.Join(' ', title.Skip(1))];
        float ty = r.Y + ph + (r.Height - ph - title.Count * lh) / 2;
        foreach (string line in title) { DrawNewsLine(g, NewsFit(g, line, f, r.Width - 28 * s), f, A(Color.FromArgb(255, 12, 12, 12)), r.X, ty, lh, r.Width); ty += lh; }
        if (!_newsRead.Contains(post.Id)) PaintNewsTag(g, r.Right - 9 * s, r.Y + 9 * s);
        if (on)
        {
            float k = 5 * s;
            using (var pen = new Pen(A(Color.Black), k)) g.DrawRectangle(pen, r.X + k / 2, r.Y + k / 2, r.Width - k, r.Height - k);
            if (since < .16f) using (var b = new SolidBrush(A(ArtworkTheme.Fade(Color.White, .7f * (1 - since / .16f))))) g.FillRectangle(b, r.X, r.Y, r.Width, r.Height);
        }
        PopFade(g, st);
        var seen = RectangleF.Intersect(r, new RectangleF(0, top, ClientSize.Width, bottom - top));
        if (live && seen.Height > 1) AddHit("news:" + i, seen.X, seen.Y, seen.Width, seen.Height);
    }

    // The tag of a post not read yet, its top right corner at (right, y).
    void PaintNewsTag(Graphics g, float right, float y)
    {
        float s = _s, px = 16 * s, h = 25 * s, w = NameWidth("New", px) + 26 * s;
        using (var p = ArtworkTheme.RoundRect(right - w, y, w, h, h / 2)) using (var b = new SolidBrush(A(Color.FromArgb(255, 246, 222, 88)))) g.FillPath(b, p);
        PaintName(g, "New", right - w / 2, y + h / 2, px, Color.FromArgb(255, 128, 88, 8), 0, Color.Transparent);
    }

    static readonly System.Text.RegularExpressions.Regex VersionNumber = new(@"\b\d+(\.\d+){1,3}\b");
    // A post's picture at this size: its own, cut to fill, or one drawn for it.
    Bitmap NewsPicture(Notice post, float w, float h)
    {
        if (_newsImages.TryGetValue(post.Id, out var img)) return Drawn("news:image:" + post.Id + img.GetHashCode(), w, h, (g, w, h) =>
        {
            float k = Math.Max(w / img.Width, h / img.Height), iw = img.Width * k, ih = img.Height * k;
            g.DrawImage(img, new RectangleF((w - iw) / 2, (h - ih) / 2, iw, ih));
        });
        if (VersionNumber.Match(post.Title) is { Success: true } number) return Drawn("news:version:" + number.Value, w, h, (g, w, h) => PaintVersion(g, number.Value, w, h));
        return SceneImage(post.Page == "ranked" ? "arena" : "news", post.Page == "ranked" ? RankedOrange : VanillaRed, w, h);
    }

    // "Ver. 0.6.0" in large white letters over a slanted line, on black stripes.
    void PaintVersion(Graphics g, string number, float w, float h)
    {
        using (var b = new SolidBrush(Color.Black)) g.FillRectangle(b, 0, 0, w, h);
        float step = h / 13.5f;
        using (var pen = new Pen(Color.FromArgb(255, 30, 30, 30), step * .42f)) for (float x = -h; x < w + h; x += step) g.DrawLine(pen, x, h + 2, x + h + 4, -2);
        // (the two parts closer together than a space sets them)
        const string word = "Ver."; float Wide(float at) => NameWidth(word, at) + at * .2f + NameWidth(number, at);
        float px = h * .46f * Math.Min(1, w * .87f / Wide(h * .46f)), tw = Wide(px), cy = h * .48f, vw = NameWidth(word, px), nw = NameWidth(number, px);
        PaintName(g, word, w / 2 - tw / 2 + vw / 2, cy, px, Color.White, 0, Color.Transparent);
        PaintName(g, number, w / 2 + tw / 2 - nw / 2, cy, px, Color.White, 0, Color.Transparent);
        float y = cy + px * .5f, l = w / 2 - tw / 2 - h * .02f, r = w / 2 + tw / 2 + h * .02f, thick = h * .022f;
        using var white = new SolidBrush(Color.White);
        g.FillPolygon(white, [new(l + thick, y), new(r + thick, y), new(r - thick * .4f, y + thick), new(l - thick * .4f, y + thick)]);
    }

    void PaintNoNews(Graphics g, int W, float top, float bottom)
    {
        float s = _s, cx = W / 2f, cy = (top + bottom) / 2 - 30 * s, u = 120 * s / 48; Color grey = Color.FromArgb(255, 186, 188, 190), ink = Color.FromArgb(255, 40, 42, 44);
        var st = PushFade(g, ArtworkTheme.Ease(Clamp01((float)(Now - _viewAt - .03f) / .2f)), 26 * s);
        DrawMark(g, "news", (a, b) => new(cx + (a - 24) * u, cy - 30 * s + (b - 24) * u), grey);
        PaintName(g, "No news right now", cx, cy + 56 * s, 30 * s, ink, 0, Color.Transparent);
        ArtworkTheme.Label(g, "Updates from the OpenSmash team show up here.", FB(17 * s), A(ink), 0, cy + 84 * s, 26 * s, 0, StringAlignment.Center, W);
        PopFade(g, st);
    }

    List<string> NewsLines(Graphics g, string text, Font f, float w)
    {
        var lines = new List<string>();
        foreach (string part in text.Split('\n'))
        {
            string line = "";
            foreach (string word in part.Split(' '))
            {
                string next = line == "" ? word : line + " " + word;
                if (line != "" && ArtworkTheme.TextWidth(g, next, f, 0, false) > w) { lines.Add(line); next = word; }
                while (next.Length > 1 && ArtworkTheme.TextWidth(g, next, f, 0, false) > w)
                {   // (a word, or a line without spaces, longer than the column)
                    int n = next.Length - 1; while (n > 1 && ArtworkTheme.TextWidth(g, next[..n], f, 0, false) > w) n--;
                    lines.Add(next[..n]); next = next[n..];
                }
                line = next;
            }
            lines.Add(line);
        }
        return lines;
    }

    // An opened post's page: white with dots in its lower right corner, under a black striped top headH high.
    void PaintNewsSheet(Graphics g, float w, float h, float headH, float s)
    {
        using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, 0, 0, w, h);
        NewsDots(g, w, h, Color.FromArgb(255, 240, 240, 240), 17 * s, (x, y) => 1.25f - MathF.Sqrt((w - x) * (w - x) + (h - y) * (h - y) * 1.7f) / (h * .95f));
        PaintNewsStripes(g, 0, w, headH, s);
        for (int i = 0; i < 4; i++) using (var b = new SolidBrush(Color.FromArgb(34 - 8 * i, 0, 0, 0))) g.FillRectangle(b, 0, headH + i * s, w, s);
    }
    void PaintNewsStripes(Graphics g, float y, float w, float h, float s)
    {
        var st = g.Save(); g.SetClip(new RectangleF(0, y, w, h));
        using (var b = new SolidBrush(Color.FromArgb(255, 24, 24, 24))) g.FillRectangle(b, 0, y, w, h);
        using (var pen = new Pen(Color.FromArgb(255, 38, 38, 38), 3.6f * s)) for (float at = -h; at < w; at += 9 * s) g.DrawLine(pen, at, y + h + 1, at + h * .7f, y - 1);
        g.Restore(st);
    }

    // An opened post. `open` runs from 0 (its card on the wall) to 1: the picture flies from the card to its place here.
    void PaintNewsPost(Graphics g, Notice post, int W, float bottom, float open)
    {
        float s = _s, x = Gutter * s, cw = W - 2 * x, y = HeaderH * s - 1, headH = 88 * s, top = y + headH + 32 * s;
        bool wide = cw >= 760 * s, live = open >= 1;
        if (open < .12f) return;   // (the top changes at once: two titles never lie over each other)
        _alpha = Math.Min(1, open * 1.5f);
        var page = Drawn("news:page", W, bottom - y, (to, w, h) => PaintNewsSheet(to, w, h, headH, s));
        g.DrawImage(page, new RectangleF(0, y, W, bottom - y), _alpha);
        _alpha = 1;
        if (!live) { var st = g.Save(); g.SetClip(new RectangleF(0, y, W, headH)); g.DrawImage(page, new RectangleF(0, y, W, bottom - y)); g.Restore(st); }

        // the top: the way back, the yellow bar, the title and the line under it
        float bx = Math.Max(x - 52 * s, 6 * s), size = 40 * s, tx = Math.Max(x, bx + size + 12 * s), hv = ArtworkTheme.Ease(Hov("nav:back", _hover == "nav:back"));
        if (hv > 0) using (var p = ArtworkTheme.RoundRect(bx, y + headH / 2 - size / 2, size, size, 4 * s)) using (var b = new SolidBrush(A(ArtworkTheme.Fade(Color.White, .2f * hv)))) g.FillPath(b, p);
        if (live) { PaintBackArrow(g, bx + size / 2, y + headH / 2); AddHit("nav:back", bx, y + headH / 2 - size / 2, size, size); }
        using (var b = new SolidBrush(A(NewsYellow))) g.FillRectangle(b, tx, y + 14 * s, 8 * s, headH - 28 * s);
        float hx = tx + 26 * s, hw = W - x - hx, tpx = 27 * s; var tf = NewsHeavy(post.Title, tpx);
        float tw = ArtworkTheme.TextWidth(g, post.Title, tf, 0, false);
        if (tw > hw) { tpx = Math.Max(tpx * hw / tw, 18 * s); tf = NewsHeavy(post.Title, tpx); }
        bool sub = post.Subtitle != "";
        DrawNewsLine(g, NewsFit(g, post.Title, tf, hw), tf, A(Color.White), hx, y + (sub ? 16 : 26) * s, 36 * s);
        if (sub) DrawNewsLine(g, NewsFit(g, post.Subtitle, FB(17 * s), hw), FB(17 * s), A(Color.FromArgb(255, 176, 176, 176)), hx, y + 50 * s, 24 * s);

        // the text's place, then the picture's
        float bh = 58 * s, foot = bottom - 28 * s - (NewsHasButton ? bh + 22 * s : 0), pw = wide ? cw * .485f : cw, ph = pw * 9 / 16, gap = 34 * s;
        float textX = wide ? x + pw + gap : x, textW = wide ? cw - pw - gap : cw, fpx = 20 * s;
        List<string> lines; float lh;
        while (true)
        {   // (long texts: smaller letters, then in a narrow window a smaller picture, before anything is cut)
            var f = FB(fpx); lines = post.Text == "" ? [] : NewsLines(g, post.Text, f, textW); lh = fpx * 1.55f;
            float room = foot - top - (wide ? 0 : Math.Min(ph, 150 * s) + 22 * s);
            if (lines.Count * lh <= room || fpx <= 14 * s) break;
            fpx -= s;
        }
        if (!wide && top + ph + 22 * s + lines.Count * lh > foot) ph = Math.Max(150 * s, foot - top - 22 * s - lines.Count * lh);
        float textY = wide ? top - (lh - fpx) / 2 : top + ph + 22 * s, turn = _newsOpen ? ArtworkTheme.Ease(Clamp01((float)(Now - _newsSelAt) / .2f)) : 1;
        _alpha = open * turn;
        for (int i = 0; i < lines.Count && textY + lh <= foot + 4 * s; i++, textY += lh)
            DrawNewsLine(g, textY + 2 * lh > foot + 4 * s && i < lines.Count - 1 ? NewsFit(g, lines[i] + " " + lines[i + 1], FB(fpx), textW) : lines[i], FB(fpx), A(Color.FromArgb(255, 20, 20, 20)), textX, textY, lh);

        var from = NewsCardPlace(_newsSel); float fh = NewsCardSize.Picture * s;
        float L(float a, float b) => a + (b - a) * open;
        var place = new RectangleF(L(from.X, x), L(from.Y, top), L(from.Width, pw), L(fh, ph));
        _alpha = live ? turn : 1;
        using (var b = new SolidBrush(A(ArtworkTheme.Fade(Color.Black, .16f)))) g.FillRectangle(b, place.X - s, place.Y - .5f * s, place.Width + 2.5f * s, place.Height + 3 * s);
        g.Moving = !live;
        g.DrawImage(NewsPicture(post, pw, ph), live ? new RectangleF(x, top, MathF.Ceiling(pw), MathF.Ceiling(ph)) : place, _alpha);
        g.Moving = false;

        _alpha = open;
        if (NewsHasButton) PaintNewsButton(g, post.Button, W - x, bottom - 28 * s - bh, bh, wide ? cw * .3f : cw * .5f, cw, live);
        if (live && NewsHasButton && !NewsOpensPage) _help = UiLocaleText("Opens in your browser.");
        _alpha = 1;
    }

    // The post's button, as the game's OK: orange in an orange and black frame, white letters with a black outline.
    void PaintNewsButton(Graphics g, string text, float right, float y, float h, float least, float most, bool live)
    {
        float s = _s, px = 28 * s, o = 7 * s, k = 4 * s; bool heavy = FH(px).FontFamily.Face.ContainsGlyphs(text);
        float tw = heavy ? NameWidth(text, px) : ArtworkTheme.TextWidth(g, text, FB(px, true), 0, false), w = Math.Clamp(tw + 72 * s, least, most);
        if (tw > w - 32 * s) { px *= (w - 32 * s) / tw; }
        float x = right - w, hv = ArtworkTheme.Ease(Hov("news:open", _hover == "news:open")), down = Press("news:open");
        void Box(float d, Color c) { using var b = new SolidBrush(A(c)); g.FillRectangle(b, x - d, y - d, w + 2 * d, h + 2 * d); }
        Color face = ArtworkTheme.Mix(Color.FromArgb(255, 232, 112, 0), Color.White, .14f * hv);
        Box(0, NewsOrange); Box(-o, Color.Black); Box(-o - k, down > 0 ? ArtworkTheme.Mix(face, Color.Black, .15f) : face);
        if (heavy) PaintName(g, text, x + w / 2, y + h / 2, px, Color.White, 1, Color.Transparent);
        else DrawNewsLine(g, text, FB(px, true), A(Color.White), x, y, h, w);
        if (live) AddHit("news:open", x, y, w, h);
    }
}
