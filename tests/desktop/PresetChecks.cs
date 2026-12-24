using System.Reflection;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using OpenSmash;
using OpenSmash.Core;

// Mods > Presets (Visuals/PresetsArtwork.cs) and Play Modded with a preset (MainWindow.Presets.cs), with made-up mods and an
// os_mods.py that only switches a list of them.
static class PresetChecks
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Check(bool ok, string what) { if (!ok) throw new Exception("FAIL " + what); Console.WriteLine("PASS " + what); }

    const string FakeTool = """
import json,sys,pathlib
root=pathlib.Path(__file__).resolve().parent.parent
index=root/'mods'/'mods.json'
state=json.loads(index.read_text())
cmd=sys.argv[1]
if cmd=='status':
 mods=[{'name':n,'title':m.get('title',n),'enabled':m['enabled'],'plugins':m.get('plugins',[]),'thumb':str(root/'mods'/n/'thumb.png')} for n,m in state['mods'].items()]
 mods.append({'name':':code_patches','title':'ARCropolis code patches','enabled':True})
 print(json.dumps({'mods':mods}))
else:
 with (root/'calls.txt').open('a') as f:f.write(' '.join(sys.argv[1:])+'\n')
 if cmd=='switch' and (root/'fail').exists() and sys.argv[-1]=='on':
  print('RESULT '+json.dumps({'ok':False,'error':'synthetic failure'}));sys.exit()
 if cmd=='switch':
  for n in sys.argv[2:-1]:
   if n==':code_patches':state['code_patches']=sys.argv[-1]=='on'
   else:state['mods'][n]['enabled']=sys.argv[-1]=='on'
  index.write_text(json.dumps(state))
 if cmd in ('enable','disable'):
  for n in sys.argv[2:]:state['mods'][n]['enabled']=cmd=='enable'
  index.write_text(json.dumps(state))
 print('RESULT '+json.dumps({'ok':True}))
""";

    static void Finish(Task task, Func<bool>? orUntil = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!task.IsCompleted && orUntil?.Invoke() != true) { Dispatcher.UIThread.RunJobs(); if (DateTime.UtcNow > deadline) throw new TimeoutException("Preset check timed out"); Thread.Sleep(5); }
        if (task.IsCompleted) task.GetAwaiter().GetResult();
    }

    public static void Run(string root, string? screenshotDir)
    {
        string home = Path.Combine(root, "presets");
        foreach (string folder in new[] { "runtime", "tools", "mods", "config" }) Directory.CreateDirectory(Path.Combine(home, folder));
        File.WriteAllText(Path.Combine(home, "tools", "os_mods.py"), FakeTool);
        var project = new Project(home, Project.CurrentPlatform);
        Directory.CreateDirectory(Path.GetDirectoryName(project.GameExecutable)!); File.WriteAllText(project.GameExecutable, "synthetic fixture");
        (string Name, bool On, bool Plugin)[] all = [("Green Mario", true, false), ("Night Stage", false, false), ("Pink Mario", false, false), ("Smash Remix Music", true, false), ("Victory Fix", true, true),
            ("Arena Lights", false, false), ("Classic Menu", true, false), ("Retro Announcer", false, false), ("Stage Pack Dawn", false, false), ("Stage Pack Dusk", false, false), ("Winter Outfits", false, false), ("Zero Suit Recolor", false, false)];
        string index = Path.Combine(home, "mods", "mods.json");
        File.WriteAllText(index, JsonSerializer.Serialize(new { mods = all.ToDictionary(m => m.Name, m => new { enabled = m.On, plugins = m.Plugin ? new[] { "x.nro" } : [] }) }));
        foreach (var m in all) Directory.CreateDirectory(Path.Combine(home, "mods", m.Name));
        // (made-up pictures for some of them)
        for (int i = 0; i < all.Length; i++)
        {
            if (i % 4 == 3) continue;
            using var pic = new SkiaSharp.SKBitmap(320, 180); using var to = new SkiaSharp.SKCanvas(pic); using var paint = new SkiaSharp.SKPaint { IsAntialias = true };
            to.Clear(SkiaSharp.SKColor.FromHsv(i * 47 % 360, 70, 80));
            for (int k = 0; k < 7; k++) { paint.Color = SkiaSharp.SKColor.FromHsv((i * 47 + k * 25) % 360, 60, 95 - k * 8); to.DrawCircle(30 + k * 45, 40 + k * i * 37 % 130, 20 + k * 7, paint); }
            using var data = pic.Encode(SkiaSharp.SKEncodedImageFormat.Png, 90); File.WriteAllBytes(Path.Combine(home, "mods", all[i].Name, "thumb.png"), data.ToArray());
        }
        string[] On() { using var doc = JsonDocument.Parse(File.ReadAllText(index)); return doc.RootElement.GetProperty("mods").EnumerateObject().Where(m => m.Value.GetProperty("enabled").GetBoolean()).Select(m => m.Name).Order().ToArray(); }
        string[] own = On();

        var window = new MainWindow([], home, enableBackgroundActions: false);
        window.Show(); window.Width = 1440; window.Height = 810;
        var surface = window.Surface; surface.FrozenTime = 10;
        T Get<T>(string field) => (T)typeof(OpenSmash.Visuals.ClassicSurface).GetField(field, Any)!.GetValue(surface)!;
        var hits = Get<List<(string Id, System.Drawing.RectangleF R)>>("_hits");
        void Frame(string? name = null)
        {
            Dispatcher.UIThread.RunJobs();
            surface.FrozenTime += 5; surface.InvalidateVisual(); window.CaptureRenderedFrame()?.Dispose();
            surface.FrozenTime += 5; surface.InvalidateVisual();   // (a second time: the flash of what was just selected is over)
            using var frame = window.CaptureRenderedFrame();
            if (screenshotDir != null && name != null) frame!.Save(Path.Combine(screenshotDir, name + ".png"));
        }
        void Key(PhysicalKey key) { window.KeyPressQwerty(key, RawInputModifiers.None); window.KeyReleaseQwerty(key, RawInputModifiers.None); }   // (to the control that has the focus)
        void Mods() => Finish((Task)typeof(MainWindow).GetMethod("RefreshMods", Any)!.Invoke(window, null)!);
        LaunchPresets Saved() => LaunchPresets.Load(home);
        string Line() => (string)typeof(OpenSmash.Visuals.ClassicSurface).GetMethod("ModdedLine", Any)!.Invoke(surface, null)!;
        string Note() => (string)typeof(OpenSmash.Visuals.ClassicSurface).GetMethod("PresetNote", Any)!.Invoke(surface, null)!;
        void Toggle(string mod)
        {
            Frame();
            var rows = ((System.Collections.IList)typeof(OpenSmash.Visuals.ClassicSurface).GetMethod("PresetMods", Any)!.Invoke(surface, [Get<LaunchPresets>("_presets").Find(Get<string>("_presetEdit"))])!).Cast<(string Name, string, bool, bool)>().ToList();
            surface.Activate("ps:mod:" + rows.FindIndex(r => r.Name == mod));
        }

        Mods();
        Check(Line().Contains("4 mods"), "presets: without one, Modded says how many mods are on (the code patches' switch is not a mod)");
        surface.Navigate("play"); surface.OpenPlayMenu("mods"); Frame("modded-1440x810");
        foreach (string id in new[] { "room", "presets", "list", "get" }) { typeof(OpenSmash.Visuals.ClassicSurface).GetField("_hover", Any)!.SetValue(surface, "play:mods:" + id); Frame("modded-" + id); }
        typeof(OpenSmash.Visuals.ClassicSurface).GetField("_hover", Any)!.SetValue(surface, "");
        surface.Navigate("mods"); Frame("mods-presets-button");
        Check(hits.Any(h => h.Id == "act:presets"), "presets: the Mods page has a Presets button");
        surface.Activate("act:presets"); Frame("presets-empty");
        Check(surface.CurrentView == "presets" && hits.Any(h => h.Id == "ps:new") && hits.Any(h => h.Id == "nav:back"), "presets: the page opens empty, with New preset and Back");

        surface.Activate("ps:new"); Frame("presets-new");
        var box = Get<TextBox>("_presetName");
        Check(surface.HasPrompt && box.IsVisible && box.Text == "My preset", "presets: New preset asks for a name");
        surface.Activate("nav:play"); Check(surface.CurrentView == "presets", "presets: the page behind the box is blocked");
        box.Text = "  "; surface.Activate("ps:ask:current"); Check(surface.HasPrompt && Saved().Presets.Count == 0, "presets: an empty name is not taken");
        box.Text = "Everyday"; surface.Activate("ps:ask:current");
        Check(!surface.HasPrompt && Saved().Presets.Single() is { Name: "Everyday" } day && day.Mods.Order().SequenceEqual(own), "presets: made from the mods on now, saved at once");
        surface.Activate("ps:new"); Frame(); box.Text = "Tournament"; surface.Activate("ps:ask:empty");
        Check(Saved().Presets[1] is { Name: "Tournament", Mods.Count: 0 }, "presets: made empty");
        Toggle("Victory Fix"); Toggle("Night Stage"); Toggle("Night Stage"); Toggle("Pink Mario");
        surface.Activate("ps:code:off"); surface.Activate("ps:default");
        var tournament = Saved().Presets[1];
        Check(tournament.Mods.SequenceEqual(["Victory Fix", "Pink Mario"]) && tournament.CodePatches == false && Saved().Default == tournament.Id, "presets: mods, code patches and the default are saved");
        surface.Activate("ps:rename"); Frame("presets-rename"); box.Text = "Tournament night"; Key(PhysicalKey.Enter);
        Check(Saved().Presets[1].Name == "Tournament night" && On().SequenceEqual(own), "presets: renamed with Enter; editing switches no mod");
        surface.Navigate("play"); Frame("play-preset");
        surface.OpenPlayMenu("mods"); Frame("modded-preset");
        window.Width = 800; window.Height = 1000; Frame("modded-800x1000"); window.Width = 1440; window.Height = 810; Frame();
        Check(Line().Contains("Tournament night"), "presets: the Modded card names the default preset");

        // Play Modded: SwitchPreset is the step before the plugin check
        Task<bool> Switch() => (Task<bool>)typeof(MainWindow).GetMethod("SwitchPreset", Any)!.Invoke(window, null)!;
        bool Play() { var task = Switch(); Finish(task); Check(!surface.OperationRunning, "presets: nothing is left running"); return task.Result; }
        string calls = Path.Combine(home, "calls.txt");
        File.WriteAllText(Path.Combine(home, "fail"), "");
        Check(!Play() && surface.HasPrompt && Saved().Base!.Mods.Order().SequenceEqual(own), "presets: a switch that fails starts nothing and keeps the player's own set");
        surface.Activate("modal:yes"); File.Delete(Path.Combine(home, "fail"));
        Check(Play() && On().SequenceEqual(["Pink Mario", "Victory Fix"]), "presets: Play turns the preset's mods on and the others off");
        Check(LaunchPresets.CodePatchesSetting(home) == false && Saved().Applied == tournament.Id && Saved().Base!.Mods.Order().SequenceEqual(own), "presets: its code patches too, and the player's own set is kept");
        File.Delete(calls);
        Check(Play() && !File.Exists(calls), "presets: played again, nothing is switched");
        surface.Navigate("play"); surface.OpenPlayMenu("mods"); Frame(); surface.Activate("play:mods:presets"); Frame("presets-from-play");
        Check(surface.CurrentView == "presets", "presets: Modded's menu opens the page");
        Key(PhysicalKey.Escape); Frame();
        Check(surface.CurrentView == "play" && Get<string>("_playOpen") == "mods" && hits.Any(h => h.Id == "play:mods:get"), "presets: Esc then goes back to Modded's menu");
        surface.Navigate("mods"); Frame("mods-preset-on");
        Check(Note().Contains("Tournament night"), "presets: the Mods page says that a preset is on");
        surface.Navigate("presets"); surface.Activate("ps:sel:" + tournament.Id); surface.Activate("ps:default");
        Check(Saved().Default == null && Line().Contains("4 mods"), "presets: without a default, Modded counts the player's own mods again");
        Check(Play() && On().SequenceEqual(own) && LaunchPresets.CodePatchesSetting(home) == null && Saved().Base == null && Note() == "", "presets: Play then puts the player's own mods and code patches back");

        // PrepareExternalChanges: Vanilla leaves the presets alone, Modded switches
        Task<bool> Prepare() => (Task<bool>)typeof(MainWindow).GetMethod("PrepareExternalChanges", Any)!.Invoke(window, [true, false])!;
        surface.Activate("ps:default");
        surface.SetLaunchMode("vanilla"); var vanilla = Prepare(); Finish(vanilla);
        Check(vanilla.Result && On().SequenceEqual(own), "presets: Play vanilla switches nothing");
        surface.SetLaunchMode("mods"); var modded = Prepare(); Finish(modded);
        Check(modded.Result && On().SequenceEqual(["Pink Mario", "Victory Fix"]), "presets: Play modded switches to the default preset");

        // a mod of the preset that is gone
        var edited = Saved(); edited.Find(tournament.Id).Mods.Add("Removed Pack"); edited.Save(home);
        Check(!Play() && surface.HasPrompt, "presets: a mod no longer installed is said and nothing starts"); Frame("presets-missing");
        surface.Activate("modal:yes"); Frame();
        Check(surface.CurrentView == "presets" && Get<string>("_presetEdit") == tournament.Id, "presets: that message opens the preset");
        Toggle("Removed Pack"); Check(!Saved().Find(tournament.Id).Mods.Contains("Removed Pack"), "presets: the missing mod is taken out");

        // the page as it is used: several presets, narrow windows, keys
        edited = Saved(); edited.Find(tournament.Id).Mods.Add("Removed Pack");
        edited.Add("A long name for a preset, 40 characters!", all.Select(m => m.Name), null); edited.Add("Solo", ["Green Mario"], true); edited.Save(home);
        surface.Navigate("mods"); surface.Navigate("presets");
        foreach (string id in new[] { tournament.Id, edited.Presets[2].Id })
            foreach (var (w, h) in new[] { (1440, 810), (1280, 720), (960, 540), (960, 1040), (800, 1000) })
            {
                window.Width = w; window.Height = h; surface.Activate("ps:sel:" + id);
                Frame($"presets-{(id == tournament.Id ? "default" : "long")}-{w}x{h}");
                MoveChecks.Walk(window, () => typeof(OpenSmash.Visuals.ClassicSurface).GetField("_presetFocus", Any)!.GetValue(surface) as string is { Length: > 0 } on ? on : (string)typeof(OpenSmash.Visuals.ClassicSurface).GetField("_presetFramed", Any)!.GetValue(surface)!, $"presets at {w}x{h}");
                surface.Activate("ps:sel:" + id);
                var own2 = hits.Where(x => x.Id.StartsWith("ps:")).ToList();
                Check(own2.Count > 10 && own2.All(a => a.R.Left >= 0 && a.R.Right <= w && a.R.Bottom <= h && own2.All(b => a.Id == b.Id || !System.Drawing.RectangleF.Inflate(a.R, -1, -1).IntersectsWith(b.R))), $"presets: everything clickable is in the window and clear of the rest at {w}x{h}");
            }
        foreach (string code in new[] { "fr", "de", "ja" })
        {
            OpenSmash.Launcher.UiLocale.Select(code); Frame("presets-800x1000-" + code);
            var clear = hits.Where(x => x.Id.StartsWith("ps:")).ToList();
            Check(clear.All(a => a.R.Right <= 800 && clear.All(b => a.Id == b.Id || !System.Drawing.RectangleF.Inflate(a.R, -1, -1).IntersectsWith(b.R))), "presets: the narrow page has room for " + code);
        }
        OpenSmash.Launcher.UiLocale.Select("en");
        window.Width = 1440; window.Height = 810; surface.Activate("ps:sel:" + tournament.Id); Frame();
        var reached = new HashSet<string>(); var todo = new Queue<string>(["ps:sel:" + tournament.Id]);
        var step = typeof(OpenSmash.Visuals.ClassicSurface).GetMethod("FocusStep", BindingFlags.Static | BindingFlags.NonPublic)!;
        var focus = Get<List<(string Id, System.Drawing.RectangleF R)>>("_presetFocusables").ToList();
        while (todo.TryDequeue(out string? at)) if (reached.Add(at)) foreach (var k in new[] { Avalonia.Input.Key.Left, Avalonia.Input.Key.Right, Avalonia.Input.Key.Up, Avalonia.Input.Key.Down }) todo.Enqueue((string)step.Invoke(null, [focus, at, k])!);
        Check(reached.Count == focus.Count, "presets: the arrows reach all of the page's " + focus.Count + " controls");
        Key(PhysicalKey.ArrowDown); Key(PhysicalKey.Enter);
        Check(Get<string>("_presetEdit") == edited.Presets[2].Id, "presets: Down and Enter pick the next preset");
        surface.Activate("ps:mod:0"); typeof(OpenSmash.Visuals.ClassicSurface).GetField("_presetFocus", Any)!.SetValue(surface, "ps:mod:0");
        for (int i = 0; i < 30; i++) { Key(PhysicalKey.ArrowDown); Frame(); }
        Check(hits.Any(h => h.Id == Get<string>("_presetFocus")) && Get<string>("_presetFocus") == "ps:mod:" + (all.Length - 1), "presets: the mods' list scrolls under the keys to its last row"); Frame("presets-keys");
        surface.Activate("ps:delete"); Frame("presets-delete"); surface.Activate("modal:yes");
        Check(Saved().Presets.Count == 3 && surface.CurrentView == "presets", "presets: one deleted after asking");
        Key(PhysicalKey.Escape); Check(surface.CurrentView == "mods", "presets: Esc goes back to Mods");

        // the switches on the Mods page: they go over at once, and are worked through one after the other
        Mods(); Frame(); File.Delete(calls); string[] before = On();
        string[] rows = Get<System.Collections.IList>("_modLines").Cast<object>().Take(2).Select(m => ((string[])m.GetType().GetField("Names", Any | BindingFlags.Public)!.GetValue(m)!)[0]).ToArray();
        surface.ActionRequested += async id => { if (id == "mods:set") await (Task)typeof(MainWindow).GetMethod("Action", Any)!.Invoke(window, [id])!; };   // (this window does nothing by itself)
        surface.Activate("modtoggle:0"); surface.Activate("modtoggle:1"); surface.Activate("modtoggle:2"); surface.Activate("modtoggle:2");
        Finish(new TaskCompletionSource().Task, () => !Get<bool>("_modsWorking"));
        Check(File.ReadAllLines(calls).SequenceEqual(rows.Select(n => $"{(before.Contains(n) ? "disable" : "enable")} {n}")) && !surface.HasPrompt, "mods: two switches in a row both count, one switched there and back does nothing");

        string file = LaunchPresets.PathIn(home); File.WriteAllText(file, "{\"schema\": 2}");
        surface.Navigate("presets"); surface.Activate("ps:new");
        Check(surface.HasPrompt && Get<string>("_presetAsk") == "" && File.ReadAllText(file) == "{\"schema\": 2}", "presets: a file of another version is left alone");
        surface.Activate("modal:yes"); window.Close();
    }
}
