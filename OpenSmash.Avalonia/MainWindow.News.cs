using Avalonia.Controls;
using Avalonia.Threading;
using OpenSmash.Core;
using OpenSmash.Visuals;

namespace OpenSmash;

// The News page's posts (OpenSmash.Core/Notices.cs): the repository's notices/launcher.json, read once at start, then each
// post's picture. Painted by Visuals/NewsArtwork.cs, and written for the game's own news (NewsExport.cs), whose button may
// ask for a page of this launcher.
public sealed partial class MainWindow
{
    bool _newsAsked, _newsReady;
    string _newsFolder = "";
    DispatcherTimer? _newsPageTimer;

    async Task NewsRefresh()
    {
        NewsPageWatch();
        if (_newsAsked) { if (_newsReady) await NewsExportWrite(); return; }   // (another project: its game gets them too)
        _newsAsked = true;
        Surface.SetNewsAnswer(ClassicSurface.NewsAnswer.Loading);
        string? json = await Notices.Fetch(Http, CancellationToken.None);
        if (_closed) return;
        if (json == null) { _newsAsked = false; Surface.SetNewsAnswer(ClassicSurface.NewsAnswer.Failed); return; }   // (asked again with the next project, or from the page: "newsagain")
        var posts = Notices.Current(Notices.Parse(json), DateTime.UtcNow);
        Surface.SetNews(posts, pictures: true);
        foreach (var post in posts.Where(n => n.Image.Length > 0))
        {
            byte[]? png = await Notices.FetchImage(Http, post.Image, CancellationToken.None);
            var picture = await Task.Run(() => ClassicSurface.ReadNewsImage(png));
            if (_closed) return;
            Surface.ShowNewsImage(post.Id, picture);
        }
        _newsReady = true;
        await NewsExportWrite();
    }

    // The posts for the game, build/work/news, the first NewsExport.MaxCards each drawn as its card at the largest monitor's
    // size (the game may go full screen on any of them). Only after a fetch that worked: a failed one leaves the last files.
    async Task NewsExportWrite()
    {
        if (_project == null) return;
        string folder = NewsExport.Folder(_project.PathIn("build"));
        if (folder == _newsFolder) return;
        _newsFolder = folder;
        var posts = Surface.NewsForGame();
        var cards = new Dictionary<string, NewsExport.Card>();
        // (macOS: the words only. Its game draws no card yet, runtime/gpu_menu.c news_card, and shows them in its own letters)
        if (!OperatingSystem.IsMacOS())
        {
            var (w, h) = Screens.All.Select(m => NewsExport.CardSize(m.Bounds.Width, m.Bounds.Height)).DefaultIfEmpty((W: 1920, H: 1080)).MaxBy(c => c.H);
            for (int i = 0; i < Math.Min(posts.Count, NewsExport.MaxCards); i++)
            {
                cards[posts[i].Id] = Surface.NewsCard(posts, i, w, h);
                await Task.Delay(30);   // (a frame between two cards: they are drawn on the window's thread)
                if (_closed) return;
            }
        }
        await Task.Run(() => NewsExport.Write(folder, posts, cards));
    }

    // The game's news button for a launcher page (runtime/gpu_news.c news_open_page): a file, looked for twice a second.
    void NewsPageWatch()
    {
        if (_newsPageTimer != null) return;
        _newsPageTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _newsPageTimer.Tick += (_, _) => NewsPageRequest();
        _newsPageTimer.Start();
        Closed += (_, _) => _newsPageTimer.Stop();
    }

    internal void NewsPageRequest()
    {
        if (_project == null || _closed) return;
        if (NewsExport.TakePageRequest(NewsExport.Folder(_project.PathIn("build")), DateTime.UtcNow) is not { } page) return;
        // (hidden while the game runs: back now, over it; the game goes on)
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Topmost = true; Topmost = false;
        Activate();
        Surface.OpenNewsPage(page);
    }
}
