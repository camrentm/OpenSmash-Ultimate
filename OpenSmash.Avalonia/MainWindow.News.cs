using OpenSmash.Core;

namespace OpenSmash;

// The News page's posts (OpenSmash.Core/Notices.cs): the repository's notices/launcher.json, read once at start, then each
// post's picture. Painted by Visuals/NewsArtwork.cs. (The Windows launcher also draws the posts as cards for the game's own
// news, NewsExport.cs; this one does not yet, and the game then shows none.)
public sealed partial class MainWindow
{
    bool _newsAsked;

    async Task NewsRefresh()
    {
        if (_newsAsked) return;
        _newsAsked = true;
        string? json = await Notices.Fetch(Http, CancellationToken.None);
        if (json == null || _closed) { _newsAsked = json != null; return; }   // (no answer: asked again with the next project)
        var posts = Notices.Current(Notices.Parse(json), DateTime.UtcNow);
        Surface.SetNews(posts);
        foreach (var post in posts.Where(n => n.Image.Length > 0))
        {
            byte[]? png = await Notices.FetchImage(Http, post.Image, CancellationToken.None);
            if (_closed) return;
            if (png != null) Surface.SetNewsImage(post.Id, png);
        }
    }
}
