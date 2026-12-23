using System.Reflection;
using Avalonia.Headless;
using OpenSmash;
using OpenSmash.Core;

// The News page (Visuals/NewsArtwork.cs) with made-up posts: the unread mark, what counts as read, the post's button.
static class NewsChecks
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception("FAIL " + what); Console.WriteLine("PASS " + what); }

    public static void Run(string root, string? screenshotDir)
    {
        var window = new MainWindow([], root, enableBackgroundActions: false);
        window.Show(); window.Width = 1440; window.Height = 810;
        var surface = window.Surface; surface.FrozenTime = 10;
        var hits = (List<(string Id, System.Drawing.RectangleF R)>)typeof(OpenSmash.Visuals.ClassicSurface).GetField("_hits", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(surface)!;
        bool Unseen() => (bool)typeof(OpenSmash.Visuals.ClassicSurface).GetProperty("NewsUnseen", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(surface)!;
        void Frame(string name)
        {
            surface.FrozenTime += 5; surface.InvalidateVisual();
            using var frame = window.CaptureRenderedFrame();
            if (screenshotDir != null) frame!.Save(Path.Combine(screenshotDir, name + ".png"));
        }
        surface.Activate("nav:news"); Frame("news-empty");
        Check(surface.CurrentView == "news" && !hits.Any(h => h.Id.StartsWith("news:")), "News without posts opens and says so");
        surface.Navigate("play");
        surface.SetNews(
        [
            new Notice { Id = "test-one", Title = "Ranked season two starts today", Subtitle = "New season", Text = "Ratings were reset for everyone.\n\nYour old rank stays on your profile.", Button = "Open Play", Page = "ranked", Url = "https://github.com/OpenSmash-Ultimate/OpenSmash-Ultimate" },
            new Notice { Id = "test-two", Title = "Version 0.6.0 is out", Text = "A second made-up post." },
        ]);
        Check(Unseen(), "new posts are marked unread");
        surface.Activate("nav:news"); Frame("news");
        string read = Path.Combine(root, "config", Notices.ReadFile);
        Check(hits.Any(h => h.Id == "news:1") && hits.Any(h => h.Id == "news:open") && Notices.Seen(read).SetEquals(["test-one"]) && Unseen(), "News shows the first unread post and marks only that one read");
        string? asked = null; void Asked(string id) => asked = id;
        surface.ArenaSupported = false; surface.ActionRequested += Asked; surface.Activate("news:open"); surface.ActionRequested -= Asked;
        Check(asked == "newslink" && surface.NewsLink.StartsWith("https://github.com/"), "a post's button opens its link where its page is not available");
        surface.ArenaSupported = true; surface.Activate("news:open");
        Check(surface.CurrentView == "play", "a post about ranked opens the Play page where SSBU Arena is available");
        surface.ArenaSupported = OperatingSystem.IsWindows();
        surface.Activate("nav:news"); Frame("news-second");
        Check(Notices.Seen(read).SetEquals(["test-one", "test-two"]) && !Unseen(), "opening News again goes to the next unread post");
        window.Close();
        File.Delete(read); File.Delete(Path.Combine(root, "config", Notices.SeenFile));
    }
}
