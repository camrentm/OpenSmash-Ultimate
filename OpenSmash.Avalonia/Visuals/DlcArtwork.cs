using System.Drawing;
using OpenSmash.Core;
using OpenSmash.Launcher;

namespace OpenSmash.Visuals;

// Settings > Manage install > DLC: how much DLC the game sees, and adding more (MainWindow.Dlc.cs). Flat on the page,
// as Update and Storage. The Windows launcher's page has a Refresh button too; here the list is read again when its file changes.
public sealed partial class ClassicSurface
{
    List<DlcList.Entry> _dlc = [];
    (string File, DateTime Stamp) _dlcRead;   // (the file _dlc was read from, and when that was written)
    string _dlcAnswer = "";                   // (what the last add did)
    internal bool DlcBusy { get; private set; }
    internal string DlcAnswer => _dlcAnswer;
    internal int DlcCount { get { ReadDlc(); return _dlc.Count; } }

    internal void BeginDlc() { DlcBusy = true; _dlcAnswer = ""; InvalidateVisual(); }
    internal void EndDlc(string answer) { DlcBusy = false; _dlcAnswer = answer; InvalidateVisual(); }

    void ReadDlc()
    {
        string file = Project == null ? "" : DlcList.File(Project.Root);
        DateTime stamp = default;
        try { if (file != "") stamp = File.GetLastWriteTimeUtc(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (_dlcRead == (file, stamp)) return;
        if (_dlcRead.File != file) _dlcAnswer = "";   // (another project)
        _dlcRead = (file, stamp);
        _dlc = file == "" ? [] : DlcList.Read(file);
    }

    void PaintDlcSettings(Graphics g, float x, float cw, float top, float viewH)
    {
        float s = _s;
        ReadDlc();
        var st = PushFade(g, Up((float)(Now - _viewAt), 0.2f), 16 * s);
        top -= 20 * s; viewH += 20 * s;   // (flat on the page, as Update)
        float textW = Math.Min(cw, 720 * s);
        int n = _dlc.Count;
        string title = DlcBusy ? "Reading the DLC…" : n == 0 ? "No DLC on" : n == 1 ? "1 DLC package on" : UiLocale.Format("{0} DLC packages on", n);
        string about = n == 0
            ? "Add the DLC you dumped from your Switch (.nsp, .nsz or .xci files, or an installed-content folder). Nothing is copied; the fighters, stages and music are already in the 13.0.5 update."
            : UiLocale.Format("Turned on: DLC {0}.", DlcList.Ranges(_dlc.Select(e => e.Index))) + " " + UiLocale.Text("To add more, pick your other DLC files. The ones already on stay on.");
        float Measure(string text, Font font)
        {
            using var sf = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit };
            return g.MeasureString(UiLocale.Text(text), font, (int)Math.Max(1, textW), sf).Height + 4 * s;
        }
        Font body = FB(14.5f * s);
        float bh = 44 * s, gap = 12 * s, wFiles = 190 * s, wFolder = 170 * s;
        bool stack = wFiles + gap + wFolder > cw;   // (a narrow window: one button over the other, as Storage's)
        float buttonsH = stack ? bh * 2 + gap : bh;
        float answerH = _dlcAnswer.Length > 0 ? Math.Min(100 * s, Measure(_dlcAnswer, body)) : 0, answerPart = answerH > 0 ? answerH + 8 * s : 0;
        float aboutH = Measure(about, body);
        float ch = Math.Min(viewH, 76 * s + answerPart + aboutH + 22 * s + buttonsH + 28 * s);
        var (titleFont, shown) = FitNav(g, title, 24 * s, cw);
        ArtworkTheme.Label(g, shown, titleFont, A(n > 0 && !DlcBusy ? ArtworkTheme.Text : ArtworkTheme.Muted), x, top + 24 * s, 34 * s);
        float ty = top + 76 * s, by = top + ch - 28 * s - buttonsH;
        if (answerH > 0) ArtworkTheme.DrawWrapped(g, _dlcAnswer, body, A(ArtworkTheme.Text), x - 2 * s, ty, textW, answerH);
        ArtworkTheme.DrawWrapped(g, about, body, A(ArtworkTheme.Mix(ArtworkTheme.Muted, ArtworkTheme.Text, .5f)), x - 2 * s, ty + answerPart, textW, Math.Max(0, by - ty - answerPart - 12 * s));

        void Button(string id, string text, float bx, float y, float w, bool primary)
        {
            SettingsButton(g, text, bx, y, w, bh, primary, Hov(id, !DlcBusy && _hover == id), !DlcBusy, 14 * s, Press(id));
            if (!DlcBusy) AddHit(id, bx, y, w, bh);
        }
        float right = x + cw;
        if (stack) { wFiles = Math.Min(wFiles, cw); wFolder = Math.Min(wFolder, cw); }
        Button("dlc:folder", "Add a folder…", stack ? right - wFolder : right - wFiles - gap - wFolder, by, wFolder, false);
        Button("dlc:files", "Add DLC files…", right - wFiles, by + buttonsH - bh, wFiles, true);
        PopFade(g, st);
    }
}
