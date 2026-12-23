// The News page: posts from the OpenSmash team (OpenSmash.Core/Notices.cs, fetched once at start by MainWindow.News.cs), as
// the Windows launcher's LauncherForm.Notices.cs. Their list is on the left as Settings' tabs are, the chosen post on the
// right: its picture, title, subtitle, text and at most one button. A dot marks the ones not read yet, in the list and on
// News in the header; a post is read (config/news_read.txt, shared with the game) once it is shown here.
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

    // the first post not read yet, else the newest
    void NewsEnter()
    {
        int unread = _news.FindIndex(n => !_newsRead.Contains(n.Id));
        SelectNews(Math.Max(0, unread));
    }

    void SelectNews(int i)
    {
        if (_news.Count == 0) return;
        _newsSel = Math.Clamp(i, 0, _news.Count - 1);
        _newsSelAt = Now;
        string id = _news[_newsSel].Id;
        if (Project != null && _newsSeen.Add(id)) Notices.MarkSeen(Project.ConfigFile(Notices.SeenFile), id);
        if (Project != null && _newsRead.Add(id)) Notices.MarkRead(Project.ConfigFile(Notices.ReadFile), id);
        InvalidateVisual();
    }

    // The post's button: the page of this launcher it names when there is one here, else its link.
    bool NewsPageHere(string? page) => page == "ranked" && CompetitiveOn && ArenaSupported;
    bool NewsOpensPage => NewsPageHere(NewsPost?.Page);
    bool NewsHasButton => NewsPost is { Button.Length: > 0 } && (NewsOpensPage || NewsPost.Url.Length > 0);

    bool ActivateNews(string id)
    {
        if (!id.StartsWith("news:")) return false;
        if (id == "news:open")
        {
            if (NewsOpensPage) OpenNewsPage(NewsPost!.Page);
            else if (NewsHasButton) ActionRequested?.Invoke("newslink");
        }
        else if (int.TryParse(id.AsSpan(5), out int i)) SelectNews(i);
        return true;
    }
    /// <summary>a post's page (Notices.Pages), from the News page or the game's news: Ranked's card on the Play page, its button chosen</summary>
    internal void OpenNewsPage(string page)
    {
        if (!NewsPageHere(page) || IsInstaller || HasPrompt) return;
        OpenPlayPage(); _keys = true; _hover = ""; _sel = Math.Max(0, Array.IndexOf(PlayChoices, "play:arena"));
    }
    /// <summary>the shown post's link (https, one of the project's own sites: Notices.SafeLink)</summary>
    public string NewsLink => Notices.SafeLink(NewsPost?.Url ?? "");

    bool HandleNewsKey(Key key)
    {
        if (key is Key.Up or Key.Left) SelectNews(_newsSel - 1);
        else if (key is Key.Down or Key.Right) SelectNews(_newsSel + 1);
        else if (key == Key.Enter) Activate("news:open");
        else return false;
        return true;
    }

    void PaintNews(Graphics g, int W, int H)
    {
        float s = _s, x = Gutter * s, cw = W - 2 * x, top = ContentTop * s, bottom = H - 60 * s;
        PaintSectionHead(g, "News");
        if (NewsPost is not { } post)
        {
            var none = PushReveal(g, 0);
            ArtworkTheme.Label(g, "No news right now", FB(22 * s, true), A(ArtworkTheme.Text), x, top, 30 * s);
            ArtworkTheme.DrawText(g, "Updates from the OpenSmash team show up here.", FB(15 * s), A(ArtworkTheme.Muted), x - 2 * s, top + 36 * s, cw, 24 * s);
            PopFade(g, none);
            return;
        }
        float px = x, pw = cw;
        if (_news.Count > 1)
        {
            float listW = Math.Clamp(cw * 0.27f, 180 * s, 290 * s), itemH = 66 * s, gap = 6 * s;
            var st = PushReveal(g, 0);
            int fit = Math.Max(1, (int)((bottom - top + gap) / (itemH + gap))), first = Math.Clamp(_newsSel - fit / 2, 0, Math.Max(0, _news.Count - fit));
            for (int i = first; i < Math.Min(_news.Count, first + fit); i++) PaintNewsItem(g, i, x, top + (i - first) * (itemH + gap), listW, itemH);
            using (var pen = new Pen(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.22f)), Math.Max(1, s))) g.DrawLine(pen, x + listW + 24 * s, top, x + listW + 24 * s, bottom);
            PopFade(g, st);
            px = x + listW + 48 * s; pw = cw - listW - 48 * s;
        }
        PaintNewsPost(g, post, px, top, pw, bottom);
    }

    void PaintNewsItem(Graphics g, int i, float x, float y, float w, float h)
    {
        float s = _s;
        string id = "news:" + i;
        bool on = i == _newsSel, unread = !_newsRead.Contains(_news[i].Id);
        float hv = ArtworkTheme.Ease(Hov(id, _hover == id));
        using (var p = ArtworkTheme.RoundRect(x, y, w, h, 5 * s))
        using (var b = new SolidBrush(A(on ? ArtworkTheme.Accent : ArtworkTheme.Fade(ArtworkTheme.Text, 0.08f * hv)))) g.FillPath(b, p);
        Color ink = A(on ? OnAccent : ArtworkTheme.Text);
        var lines = Wrap2(g, _news[i].Title, FB(15 * s, true), w - (unread ? 44 : 32) * s);
        float lh = 20 * s, ty = y + (h - lines.Count * lh) / 2;
        foreach (string line in lines) { DrawNewsLine(g, line, FB(15 * s, true), ink, x + 16 * s, ty, lh); ty += lh; }
        if (unread) using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillEllipse(b, x + w - 20 * s, y + h / 2 - 4 * s, 8 * s, 8 * s);
        AddHit(id, x, y, w, h);
    }

    // (a post's own words are drawn as they are, never looked up for a translation)
    void DrawNewsLine(Graphics g, string text, Font f, Color ink, float x, float y, float h)
    {
        var (cap, top) = ArtworkTheme.Caps(f);
        using var b = new SolidBrush(ink);
        g.DrawString(text, f, b, x, y + (h - cap) / 2 - top, ArtworkTheme.Typo);
    }

    void PaintNewsPost(Graphics g, Notice post, float x, float top, float w, float bottom)
    {
        float s = _s, y = top, bh = 44 * s;
        var st = PushFade(g, Math.Min(Up((float)(Now - _viewAt), 0.15f, 0.5f), Up((float)(Now - _newsSelAt), 0, 0.35f)), 0);
        var tf = FB(26 * s, true); var bf = FB(15.5f * s);
        var title = Wrap2(g, post.Title, tf, w);
        float textW = Math.Min(w, 700 * s), textH = post.Text == "" ? 0 : g.MeasureString(post.Text, bf, (int)textW).Height + 4 * s;
        float words = title.Count * 34 * s + (post.Subtitle != "" ? 28 * s : 0) + 10 * s + textH + (NewsHasButton ? 20 * s + bh : 0);
        if (_newsImages.TryGetValue(post.Id, out var img))
        {   // as large as the words leave room for, cut to fill its place
            float ih = Math.Min(bottom - top - words - 22 * s, w * img.Height / img.Width);
            if (ih >= 90 * s)
            {
                float k = Math.Max(w / img.Width, ih / img.Height), iw = img.Width * k, iy = img.Height * k;
                using var clip = ArtworkTheme.RoundRect(x, y, w, ih, ArtworkTheme.PanelRadius * s);
                var cs = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                using (var b = new SolidBrush(A(ArtworkTheme.Bg3))) g.FillPath(b, clip);
                g.DrawImage(img, new RectangleF(x + (w - iw) / 2, y + (ih - iy) / 2, iw, iy), _alpha);
                g.Restore(cs);
                y += ih + 22 * s;
            }
        }
        foreach (string line in title) { DrawNewsLine(g, line, tf, A(ArtworkTheme.Text), x, y, 32 * s); y += 34 * s; }
        if (post.Subtitle != "") { DrawNewsLine(g, Fit(g, post.Subtitle, FB(15.5f * s, true), w), FB(15.5f * s, true), A(ArtworkTheme.Muted), x, y, 22 * s); y += 28 * s; }
        y += 10 * s;
        float room = bottom - y - (NewsHasButton ? 20 * s + bh : 0);
        if (textH > 0 && room > 20 * s)
        {
            using var sf = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit };
            using var b = new SolidBrush(A(ArtworkTheme.Text));
            g.DrawString(post.Text, bf, b, new RectangleF(x - 2 * s, y, textW, Math.Min(room, textH)), sf);
            y += Math.Min(room, textH);
        }
        if (NewsHasButton)
        {
            float bw = Math.Min(w, ArtworkTheme.TextWidth(g, post.Button, FB(15 * s, true), 0, false) + 48 * s), by = Math.Min(y + 20 * s, bottom - bh);
            ArtworkTheme.ButtonAnimated(g, post.Button, x, by, bw, bh, s, true, Hov("news:open", _hover == "news:open"), true, 15 * s, _alpha, press: Press("news:open"));
            AddHit("news:open", x, by, bw, bh);
        }
        PopFade(g, st);
    }
}
