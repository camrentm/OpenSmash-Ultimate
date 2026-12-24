using System.Drawing;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    NativeWebView? _marketplace;
    bool _marketplaceReady;
    public bool MarketplaceIsReady => _marketplaceReady;
    public void MarketplaceLoaded(){_marketplaceReady=true;_marketplaceInstalled=false;_ = MarketplaceScript(ColorScript());}
    string _marketplaceError = "", _marketplaceHelp = "";
    /// <summary>the page's own line for the help bar: what is picked in it</summary>
    public void MarketplaceHelp(string text) { _marketplaceHelp = text; InvalidateVisual(); }
    // A mod's page is open there and the mod is installed: a controller's upper button removes it, after the page's own question.
    bool _marketplaceInstalled;
    public void MarketplaceInstalled(bool installed) { if (_marketplaceInstalled == installed) return; _marketplaceInstalled = installed; InvalidateVisual(); }
    bool MarketplaceRemovable => _view == "mods_browser" && _marketplaceInstalled && _marketplaceReady && _marketplaceError.Length == 0 && !HasPrompt;
    void MarketplaceRemove() => _ = MarketplaceScript("window.__osm&&window.__osm.remove()");
    // The page says what was done on it, and the sounds are the ones of every other page.
    public void MarketplaceSound(string name)
    {
        if (_view != "mods_browser") return;
        Fired("web");   // (so that its new help line does not count as another move: MenuSounds.cs)
        Sound(name switch { "choose" => MenuSound.Choose, "back" => MenuSound.Back, "bump" => MenuSound.Bump, "edge" => MenuSound.Edge, _ => MenuSound.Move });
    }
    /// <summary>the page's search was confirmed from outside it: a pad gets the keyboard on the screen, the keys go into the page's own box</summary>
    public void MarketplaceType(string text)
    {
        if (_view != "mods_browser" || HasPrompt) return;
        if (_used != UsedLast.Pad) { _marketplace?.Focus(); _ = MarketplaceScript("window.__osm&&window.__osm.type()"); return; }
        OpenBoard("Search", text, 60, false, typed => _ = MarketplaceScript($"window.__osm&&window.__osm.type({JsonSerializer.Serialize(typed.Trim())})"), fresh: true);
    }
    public void MarketplaceLeave() { BackSound(); Navigate("mods"); }
    // The keys while the web view has not got the focus, and a controller's: the page moves its own pick.
    bool MarketplaceKey(Key key)
    {
        string name = key switch { Key.Up => "ArrowUp", Key.Down => "ArrowDown", Key.Left => "ArrowLeft", Key.Right => "ArrowRight", Key.Enter => "Enter", Key.Escape => "Escape", _ => "" };
        if (name == "" || !_marketplaceReady || _marketplaceError.Length > 0) return false;
        _ = MarketplaceScript($"window.__osm&&window.__osm.key('{name}',{(_padKey ? "true" : "false")})");
        return true;
    }
    public event Action<string>? MarketplaceMessage;
    public string[] InstalledModIds => _mods.Where(m => !string.IsNullOrEmpty(m.GamebananaId)).Select(m => m.GamebananaId).Distinct().ToArray();
    public string[] InstalledModFolders => _mods.Select(m => m.Name).ToArray();

    // The shipped HTML/CSS is the original page. Only its transport changes on WebKit.
    public static string MarketplaceHtml()
    {
        using var stream = typeof(ClassicSurface).Assembly.GetManifestResourceStream("MarketplaceHtml.html")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("const wv = window.chrome && window.chrome.webview;",
            "const wv = { postMessage: value => invokeCSharpAction(JSON.stringify(value)) };")
            .Replace("/*@osm-fonts*/", MarketplaceFonts.Value)
            .Replace("<head>", "<head><script>" + Launcher.UiLocale.WebScript + LocaleScript.Value + "</script>");
    }
    static readonly Lazy<string> LocaleScript = new(() =>
    {
        using var stream = typeof(ClassicSurface).Assembly.GetManifestResourceStream("UiLocale.Web.js")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    // The page is loaded from a string, so it cannot reach avares:// assets: the launcher's own fonts go in as data URIs.
    // Cascadia Mono stays out to keep the page under WebView2's 2 MB NavigateToString limit; the CSS falls back to Consolas.
    static readonly Lazy<string> MarketplaceFonts = new(() =>
    {
        var css = new System.Text.StringBuilder();
        foreach (var (family, file, weight) in new[] { ("Anton", "Anton-Regular.ttf", 400), ("M PLUS 1p", "MPLUS1p-Medium.ttf", 400), ("M PLUS 1p", "MPLUS1p-ExtraBold.ttf", 700), ("M PLUS 1p", "MPLUS1p-Black.ttf", 900) })
        {
            try
            {
                using var source = Avalonia.Platform.AssetLoader.Open(new Uri("avares://OpenSmash.Avalonia/Assets/" + file));
                using var bytes = new MemoryStream();
                source.CopyTo(bytes);
                css.Append("@font-face{font-family:\"").Append(family).Append("\";font-weight:").Append(weight)
                   .Append(";src:url(data:font/ttf;base64,").Append(Convert.ToBase64String(bytes.ToArray())).Append(") format(\"truetype\");}");
            }
            catch (Exception error) { System.Diagnostics.Trace.WriteLine(error); }   // the CSS's system fallbacks take over
        }
        return css.ToString();
    });

    internal static bool WebViewUsed { get; private set; }   // (Program.cs)
    public void EnsureMarketplace()
    {
        if (_marketplace != null || _marketplaceError.Length > 0) return;
        try
        {
            Avalonia.Platform.WebViewAdapterType[] candidates = OperatingSystem.IsWindows()
                ? [Avalonia.Platform.WebViewAdapterType.WebView2]
                : OperatingSystem.IsMacOS() ? [Avalonia.Platform.WebViewAdapterType.WkWebView]
                : [Avalonia.Platform.WebViewAdapterType.WpeWebKit, Avalonia.Platform.WebViewAdapterType.WebKitGtk];
            var available = candidates.Select(Avalonia.Platform.WebViewAdapterInfo.GetAdapterInfo).ToArray();
            if (!available.Any(info => info.IsInstalled))
                throw new InvalidOperationException(string.Join(" ", available.Select(info => info.UnavailableReason)));
            var view = new NativeWebView
            {
                Background = Avalonia.Media.Brushes.Transparent,
                AdapterPreference = available.Where(info => info.IsInstalled).Select(info => info.Type).ToArray()
            };
            view.NavigationStarted += (_, e) =>
            {
                if (e.Request is not { } uri || uri.Scheme is "about" or "data") return;
                e.Cancel = true;
                MarketplaceMessage?.Invoke(System.Text.Json.JsonSerializer.Serialize(new { type = "open_external", url = uri.AbsoluteUri }));
            };
            view.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                MarketplaceMessage?.Invoke(System.Text.Json.JsonSerializer.Serialize(new { type = "open_external", url = e.Request?.AbsoluteUri }));
            };
            view.WebMessageReceived += (_, e) => { if(e.Body is {} body) MarketplaceMessage?.Invoke(body); };
            view.NavigationCompleted += (_, e) =>
            {
                if (!e.IsSuccess && _marketplace == view) MarketplaceFailed("The system web view could not load the mod browser.");
            };
            view.NavigateToString(MarketplaceHtml().Replace("</head>", "<script>document.addEventListener('DOMContentLoaded',()=>{" + ColorScript() + "});</script></head>"));
            _marketplace = view; WebViewUsed = true;
            LogicalChildren.Add(view);
            VisualChildren.Add(view);
            InvalidateMeasure();
            _ = CheckMarketplaceStartup(view);
        }
        catch (Exception error) { MarketplaceFailed(error.Message); }
    }

    async Task CheckMarketplaceStartup(NativeWebView view)
    {
        await Task.Delay(TimeSpan.FromSeconds(15));
        if(!_marketplaceReady&&_marketplace==view) MarketplaceFailed("The system web view did not start.");
    }

    void MarketplaceFailed(string message)
    {
        _marketplaceError = message + "\n" +
            (OperatingSystem.IsLinux() ? "Install GTK 3, WebKitGTK 4.1 and libsoup 3, then restart OpenSmash." :
             OperatingSystem.IsWindows() ? "Install the Microsoft Edge WebView2 Runtime, then restart OpenSmash." : "Restart OpenSmash and check your system WebKit installation.");
        UpdateMarketplace();
        InvalidateVisual();
    }

    public async Task MarketplaceScript(string script)
    {
        if (!Dispatcher.UIThread.CheckAccess()) { await Dispatcher.UIThread.InvokeAsync(() => MarketplaceScript(script)); return; }
        if (_marketplace != null) try { await _marketplace.InvokeScript(script); } catch (Exception error) { System.Diagnostics.Trace.WriteLine(error); }
    }

    void UpdateMarketplace()
    {
        if (_marketplace != null) _marketplace.IsVisible = !IsInstaller && _view == "mods_browser" && !HasPrompt && _marketplaceError.Length == 0;
    }

    void ArrangeMarketplace(Avalonia.Size size)
    {
        double s = size.Height / 720;
        // Original PaintModsBrowser rounds in physical pixels before assigning bounds.
        double scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        double y = Math.Round(176 * s * scale) / scale;
        _marketplace?.Arrange(new Rect(0, y, Math.Max(1, size.Width), Math.Max(1, size.Height - y - Math.Round(StatusH * s * scale) / scale - 1 / scale)));
    }

    void PaintMarketplace(Graphics g, int W, int H)
    {
        float s = _s, x = Gutter * s;
        PaintSectionHead(g, "Browse mods", sub: true);
        _help = UiLocaleText(_marketplaceError.Length > 0 || _marketplaceHelp == "" ? "Powered by GameBanana" : _marketplaceHelp);
        if (_marketplaceError.Length > 0)
        {   // (the slab that the page itself shows when GameBanana does not answer)
            float y = 206 * s, w = W - 2 * x, h = 112 * s;
            var st = PushModsIn(g, 1);
            RowPlate(g, "mods", x, y, w, h, false);
            Poly(g, PillYellow, (x, y), (x + 18 * s, y), (x + 8 * s, y + h), (x, y + h));
            RowText(g, "Could not open Browse mods", 22 * s, PillInk, x + 36 * s, y + 18 * s, w - 56 * s, 28 * s);
            ArtworkTheme.DrawWrapped(g, OpenSmash.Launcher.UiLocale.Message(_marketplaceError), FB(15 * s), A(PillInk), x + 34 * s, y + 52 * s, w - 60 * s, h - 58 * s);
            PopFade(g, st);
            return;
        }
        // The places of what the page brings, until the web view is there (and while a question hides it): where its own search,
        // kinds and cards will be, with the light that runs over them while they load.
        float u = (H - (176 + StatusH + 1) * s) / 503, top = 176 * s, gap = 18 * u;
        float pad = Math.Clamp(96 - (1000 - W / u) * .18f, 28, 96) * u, wide = W - 2 * pad, run = (float)(Now * 1.1 % 1.6) - .3f;
        void Place(float px, float py, float pw, float ph, Color c) { using var b = new SolidBrush(A(c)); g.FillRectangle(b, px, py, pw, ph); }
        Color edge = Color.FromArgb(255, 160, 210, 228), fill = Color.FromArgb(255, 240, 249, 253), dark = ModOff;
        float sort = 190 * u;
        Place(pad, top + 8 * u, wide - sort - 56 * u, 40 * u, edge); Place(pad + 2 * u, top + 10 * u, wide - sort - 60 * u, 36 * u, fill);
        Place(W - pad - sort, top + 8 * u, sort, 40 * u, edge); Place(W - pad - sort + 2 * u, top + 10 * u, sort - 4 * u, 36 * u, fill);
        Place(pad, top + 58 * u, wide, 38 * u, dark);
        int across = Math.Max(1, (int)((wide + gap) / (230 * u + gap)));
        float cw = (wide - gap * (across - 1)) / across, thumb = cw * 9 / 16, ch = thumb + 84 * u, from = top + 109 * u, end = H - (StatusH + 1) * s - 56 * u;
        var clip = g.Save(); g.SetClip(new RectangleF(0, top + 100 * u, W, end - top - 100 * u), CombineMode.Intersect);
        for (float cy = from; cy < end; cy += ch + gap)
            for (int i = 0; i < across; i++)
            {
                float cx = pad + i * (cw + gap);
                Place(cx - 1.5f * u, cy - 1.5f * u, cw + 3 * u, ch + 3 * u, edge); Place(cx, cy, cw, ch, fill); Place(cx, cy, cw, thumb, dark);
                Place(cx + 16 * u, cy + thumb + 14 * u, cw - 32 * u, 13 * u, edge); Place(cx + 16 * u, cy + thumb + 36 * u, (cw - 32 * u) * .45f, 10 * u, edge);
            }
        float at = pad + wide * run, lean = 60 * u;
        g.SetClip(new RectangleF(pad, from, wide, Math.Max(1, end - from)), CombineMode.Intersect);
        Poly(g, ArtworkTheme.Fade(Color.White, .35f), (at + lean, from), (at + lean + 130 * u, from), (at - lean + 130 * u, end), (at - lean, end));
        g.Restore(clip);
    }
}
