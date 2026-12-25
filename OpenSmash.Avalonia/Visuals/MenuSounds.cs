// The menus' sounds: short ones for moving, choosing, going back, changing page, a refusal and the end of a list, one when the launcher opens and
// one when the game starts. Once the player's own game is installed they are the game's own menu sounds, read from its files on
// this PC (Core/GameSounds.cs); until then, and for any the game's files lack, they are made here from plain tones and noise.
// None of the game's comes with the launcher.
using System.Runtime.InteropServices;
using Avalonia.Input;
namespace OpenSmash.Visuals;

/// <summary>Move: the selection goes on; Choose: a choice is confirmed; Back; Page: along the top bar; Bump: not possible now;
/// Edge: nothing further that way; Land: the launcher opens; Start: the game starts; Done: a piece of work got to its end</summary>
enum MenuSound { Move, Choose, Back, Page, Bump, Edge, Land, Start, Done }

static class MenuSounds
{
    public const int Rate = 44100;
    /// <summary>the track of the game's that is heard for each, by the game's name for it. Chosen by those names: the cursor,
    /// "fixed" (a choice confirmed), a page change, the beep of a refusal, a panel sliding in, Ready to Fight, a save.
    /// Edge has none: it comes often, and has to stay softer than any of the game's.</summary>
    internal static readonly IReadOnlyDictionary<MenuSound, string> GameTracks = new Dictionary<MenuSound, string>
    {
        [MenuSound.Move] = "se_system_cursor", [MenuSound.Choose] = "se_system_fixed", [MenuSound.Back] = "se_system_cancel", [MenuSound.Page] = "se_system_page_change",
        [MenuSound.Bump] = "se_system_beep", [MenuSound.Land] = "se_system_slide_in", [MenuSound.Start] = "se_system_r2f_fixed", [MenuSound.Done] = "se_system_save",
    };
    static volatile IReadOnlyDictionary<string, OpenSmash.Core.GameSound> _game = new Dictionary<string, OpenSmash.Core.GameSound>();
    /// <summary>from now on these tracks of the game's (by name) are heard in place of the sounds made here</summary>
    internal static void UseGame(IReadOnlyDictionary<string, OpenSmash.Core.GameSound> tracks) => _game = tracks;
    internal static OpenSmash.Core.GameSound? FromGame(MenuSound sound) => GameTracks.TryGetValue(sound, out var track) ? _game.GetValueOrDefault(track) : null;
    static readonly Dictionary<MenuSound, short[]> Made = [];
    /// <summary>the samples of the sound made here, one channel</summary>
    public static short[] Samples(MenuSound sound)
    {
        lock (Made) { if (Made.TryGetValue(sound, out var known)) return known; }
        double length = sound switch { MenuSound.Move => .07, MenuSound.Choose => .34, MenuSound.Back => .2, MenuSound.Page => .26, MenuSound.Bump => .1, MenuSound.Edge => .07, MenuSound.Land => 1.3, MenuSound.Done => .9, _ => 1.5 };
        var mix = new double[(int)(length * Rate)];
        // a tone that starts at once and rings out: `ring` is the time in which it falls to a third, `to` where its pitch ends up
        void Tone(double at, double hz, double loud, double ring, double to = 0, double bright = .25)
        {
            double turn = 0;
            for (int i = (int)(at * Rate); i < mix.Length; i++)
            {
                double t = (double)i / Rate - at, f = to > 0 ? to + (hz - to) * Math.Exp(-t / (ring * .6)) : hz;
                turn += 2 * Math.PI * f / Rate;
                double body = Math.Sin(turn) + bright * Math.Sin(2 * turn) * Math.Exp(-t / (ring * .5)) + bright * .5 * Math.Sin(3 * turn) * Math.Exp(-t / (ring * .3));
                mix[i] += loud * Math.Min(1, t / .002) * Math.Exp(-t / ring) * body;
            }
        }
        // air: noise through a narrow band that moves from one pitch to another, loudest at `peak`
        void Air(double at, double lasts, double from, double to, double loud, double peak = .4)
        {
            var noise = new Random(7); double low = 0, band = 0;
            for (int i = 0; i < (int)(lasts * Rate) && (int)(at * Rate) + i < mix.Length; i++)
            {
                double p = i / (lasts * Rate), f = 2 * Math.Sin(Math.PI * (from * Math.Pow(to / from, p)) / Rate), shape = p < peak ? p / peak : (1 - p) / (1 - peak);
                double high = noise.NextDouble() * 2 - 1 - low - .7 * band; band += f * high; low += f * band;
                mix[(int)(at * Rate) + i] += loud * shape * shape * band;
            }
        }
        switch (sound)
        {
            case MenuSound.Move: Tone(0, 1480, .3, .014, 1100); Air(0, .012, 5000, 3000, .25, .1); break;
            case MenuSound.Choose: Tone(0, 880, .3, .05, bright: .4); Tone(.05, 1318.5, .34, .09, bright: .35); Tone(.05, 1760, .14, .08); Air(0, .02, 6000, 3000, .3, .1); break;
            case MenuSound.Back: Tone(0, 880, .28, .04, bright: .3); Tone(.045, 587.3, .3, .06, bright: .3); break;
            case MenuSound.Page: Air(0, .2, 700, 4200, .5, .5); Tone(.1, 1174.7, .2, .05); break;
            case MenuSound.Bump: Tone(0, 230, .42, .025, 130, .1); break;
            case MenuSound.Edge: Tone(0, 340, .1, .016, 240, 0); break;
            case MenuSound.Land:
                Tone(0, 190, .55, .12, 62, .15); Air(0, .05, 2500, 700, .4, .05);
                foreach (var (hz, at) in new[] { (659.3, .16), (987.8, .2), (1318.5, .24), (1975.5, .28) }) Tone(at, hz, .13, .3, bright: .2);
                Air(.45, .3, 600, 3600, .28, .6); break;
            case MenuSound.Done:
                foreach (var (hz, at) in new[] { (784.0, 0.0), (1046.5, .08), (1318.5, .16), (1568, .24) }) Tone(at, hz, .22, at < .2 ? .09 : .24, bright: .3);
                break;
            default:
                Tone(0, 880, .24, .06, bright: .4); Tone(.06, 1318.5, .28, .1, bright: .35); Air(.05, .42, 3200, 260, .55, .5); Tone(.4, 120, .5, .16, 52, .1);
                foreach (var (hz, at) in new[] { (440.0, .44), (659.3, .47), (880, .5), (1318.5, .53) }) Tone(at, hz, .13, .34, bright: .2);
                break;
        }
        int fade = Rate / 100;
        var done = mix.Select((v, i) => (short)(Math.Tanh(v) * 26000 * Math.Min(1, (mix.Length - i) / (double)fade))).ToArray();
        lock (Made) return Made[sound] = done;
    }
    /// <summary>the sound as a wave file at this loudness (0 to 1): the game's where there is one, else the one made here</summary>
    public static byte[] Wave(MenuSound sound, double loud) => Wave(FromGame(sound) ?? new(Samples(sound), Rate, 1), loud);
    static byte[] Wave(OpenSmash.Core.GameSound sound, double loud)
    {
        var (at, rate, channels) = sound; var to = new MemoryStream(); using var w = new BinaryWriter(to);
        w.Write("RIFF"u8); w.Write(36 + at.Length * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate); w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
        w.Write("data"u8); w.Write(at.Length * 2); foreach (short v in at) w.Write((short)(v * loud));
        w.Flush(); return to.ToArray();
    }

    // ---- played ----
    /// <summary>for the tests: called instead of playing</summary>
    public static Action<MenuSound>? Heard;
    static readonly System.Collections.Concurrent.BlockingCollection<(MenuSound Sound, double Loud)> Wanted = [];
    static bool _started, _broken;
    public static void Play(MenuSound sound, double loud)
    {
        if (Heard != null) { Heard(sound); return; }
        if (loud <= 0 || _broken) return;
        if (!_started) { _started = true; new Thread(Run) { IsBackground = true, Name = "menu sounds" }.Start(); }
        Wanted.Add((sound, loud));
    }
    // On a thread of its own: neither making a sound nor a slow sound system holds the window up. Without a way to play one there is silence.
    static void Run()
    {
        try
        {
            foreach (var (sound, loud) in Wanted.GetConsumingEnumerable())
            {
                if (Wanted.Count > 0) continue;   // (more came meanwhile: only the newest)
                if (OperatingSystem.IsWindows()) PlayWindows(sound, loud);
                else PlayFile(sound, loud);
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException) { _broken = true; }
    }
    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", ExactSpelling = true)] static extern bool PlaySound(IntPtr wave, IntPtr module, uint how);
    static readonly Dictionary<(MenuSound, int, OpenSmash.Core.GameSound?), IntPtr> Waves = [];   // (they stay where they are for as long as the launcher runs: Windows reads them while it plays)
    static void PlayWindows(MenuSound sound, double loud)
    {
        var key = (sound, (int)Math.Round(loud * 20), FromGame(sound));   // (the game's may come after the one made here was heard)
        if (!Waves.TryGetValue(key, out var at)) { var wave = Wave(key.Item3 ?? new(Samples(sound), Rate, 1), key.Item2 / 20.0); at = Marshal.AllocHGlobal(wave.Length); Marshal.Copy(wave, 0, at, wave.Length); Waves[key] = at; }
        PlaySound(at, IntPtr.Zero, 0x0001 | 0x0002 | 0x0004);   // (without waiting, nothing if it cannot, from memory)
    }
    static string? _folder, _player;
    // (gone again when the launcher closes: each run that made a sound left one behind)
    static string SoundFolder()
    {
        string folder = Directory.CreateTempSubdirectory("opensmash-sounds").FullName;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(folder, true); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } };
        return folder;
    }
    static void PlayFile(MenuSound sound, double loud)
    {
        _folder ??= SoundFolder();
        _player ??= (OperatingSystem.IsMacOS() ? ["/usr/bin/afplay"] : new[] { "/usr/bin/pw-play", "/usr/bin/paplay", "/usr/bin/aplay" }).FirstOrDefault(File.Exists) ?? "";
        if (_player == "") { _broken = true; return; }
        var game = FromGame(sound); int level = (int)Math.Round(loud * 20); string file = Path.Combine(_folder, $"{sound}-{level}{(game == null ? "" : "-game")}.wav");
        if (!File.Exists(file)) File.WriteAllBytes(file, Wave(game ?? new(Samples(sound), Rate, 1), level / 20.0));
        var how = new System.Diagnostics.ProcessStartInfo(_player) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true }; how.ArgumentList.Add(file);
        using var run = System.Diagnostics.Process.Start(how);
    }
}

public sealed partial class ClassicSurface
{
    bool? _sounds;
    /// <summary>the menus' sounds, on until they are switched off; remembered in build/menu_sounds.txt</summary>
    internal bool SoundsOn
    {
        get
        {
            if (_sounds is { } known) return known;
            if (Project == null) return true;
            try { string file = Project.PathIn("build", "menu_sounds.txt"); _sounds = !File.Exists(file) || File.ReadAllText(file).Trim() != "off"; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _sounds = true; }
            return _sounds.Value;
        }
        set
        {
            _sounds = value; if (Project == null) return;
            try { Directory.CreateDirectory(Project.PathIn("build")); File.WriteAllText(Project.PathIn("build", "menu_sounds.txt"), value ? "on\n" : "off\n"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // (not remembered)
        }
    }
    /// <summary>as loud as the game is set, and quiet beside it</summary>
    internal void Sound(MenuSound sound)
    {
        _sounded = true; if (sound != MenuSound.Edge) _edge = "";
        if (!Awake || !SoundsOn || GameRunning && !StartingGame) return;
        MenuSounds.Play(sound, .5 * (int.TryParse(GetSetting("volume"), out int v) ? Math.Clamp(v, 0, 100) / 100.0 : 1));
    }
    string _edge = "";   // (the end that was heard last: where, and which way)
    /// <summary>nothing further that way: a soft tick, once until something else was done</summary>
    void EdgeSound(Key way)
    {
        string edge = $"{way}|{SoundPage}|{SoundAt}"; if (edge == _edge) return;
        Sound(MenuSound.Edge); _edge = edge;
    }
    bool _sounded;   // (something was heard since the page was last painted)

    // Moving makes its sound on every page alike: when what is selected changed right after a key or a move of the pointer.
    double _inputAt = -9, _backAt = -9, _movedAt = -9, _heardPageAt = -9; string _heardAt = "", _heardPage = "", _backFrom = "";
    string SoundPage => IsInstaller ? SetupPage + ":" + HasPrompt : _view + ":" + _newsOpen + ":" + _playOpen + ":" + _settingsOpen + ":" + (_settingsOpen && !SettingsSide ? _settingsTab : 0) + ":" + HasPrompt;
    /// <summary>what is chosen on a page that keeps it elsewhere than in _sel</summary>
    string _soundAt = "";
    string SoundAt => HasPrompt ? Inert(_hover) ? "" : _hover : IsInstaller ? _setupSel : _view switch
    {
        "play" => _playSel,
        "news" => _soundAt,   // (the help bar's line comes and goes with the wall, which a post slides over)
        // (a value that the arrows change counts as well, and the buttons of the pages without rows)
        "settings" => $"{_settingsTab}|{InColumn}|{_sel}|{_soundAt}|{_help}|{SelectedValue}|{_openDropdownKey}{(_openDropdownKey != null ? _dropdownHoverIndex : 0)}|{ButtonAt("update:", "dlc:", "storage:")}",
        "rooms" => ButtonAt("rooms:"),
        "replay" => _keys ? "" : ButtonAt("replay:"),
        "profile" => $"{_profSel}|{_fighterPickOpen}{(_fighterPickOpen ? _fighterSel : 0)}",
        _ => _sel + "|" + _soundAt + "|" + _help,
    };
    string ButtonAt(params string[] of) => of.Any(_hover.StartsWith) ? _hover : "";
    string SelectedValue => !_settingsLoaded || InColumn || _pressed != "" || GetVisibleSettings() is var rows && (_sel < 0 || _sel >= rows.Length) ? "" : HeldValue(rows[_sel]);
    void SelectionSound()
    {
        string page = SoundPage, now = SoundAt, was = _heardAt; bool same = page == _heardPage;
        if (!same) _heardPageAt = Now;
        bool changed = same && now != "" && now != was && (was != "" || _inputAt > _heardPageAt);   // (a new page chooses its first one by itself)
        if (_backFrom != "" && Now - _backAt < .1 && (page != _backFrom || changed)) { if (!_sounded) Sound(MenuSound.Back); }   // (Escape left a page, a menu, a list or a question)
        else if (changed && !_sounded && Now - _inputAt < .1 && Now - _firedAt > .05 && Now - _movedAt > .04) { _movedAt = Now; Sound(MenuSound.Move); }
        _backFrom = ""; (_heardPage, _heardAt) = (page, now); _sounded = false;
    }
    void BackSound() => (_backFrom, _backAt, _sounded) = (SoundPage, Now, false);   // (what was heard before does not stand for it)

    // A choice is heard once it has been carried out, and only if nothing that came of it had a sound of its own: a refusal is the
    // bump alone, a game that starts its own sound alone, and one choice that makes another is one choice.
    bool _choosing;
    void Choose(string id, Action<string> carryOut)
    {
        if (_choosing) { carryOut(id); return; }
        string place = ChoicePlace; bool starting = StartingGame;
        (_choosing, _sounded) = (true, false);
        try { carryOut(id); } finally { _choosing = false; }
        if (!_sounded && !(StartingGame && !starting && !HasPrompt)) ChoiceSound(id, ChoicePlace != place);
    }
    string ChoicePlace => SoundPage + ":" + (_boardTab == "" ? _profTab : _boardTab) + ":" + InColumn + (IsInstaller ? _setupTab + ":" + _logTab : "");
    static bool Inert(string id) => id.EndsWith(":block") || id is "modscroll" or "setscroll" or "comp:fighter:panel" or "replay:line" || id.StartsWith("comp:bar:");   // (the dark round a question, a bar that was dragged)
    void ChoiceSound(string id, bool elsewhere)
    {
        if (id is "close" or "min" or "max" || Inert(id)) return;
        if (_backFrom != "") { _backFrom = ""; Sound(MenuSound.Back); return; }   // (Escape, on a page where that is one of its buttons)
        if (id.StartsWith("setup:tab:") || id.StartsWith("comp:tab:") || id.StartsWith("nav:") && id != "nav:back" || id == "brand") { if (elsewhere) Sound(MenuSound.Page); return; }   // (the page that is open already: nothing happens)
        Sound(id is "news:before" or "news:after" ? MenuSound.Move : id.EndsWith(":back") || id.EndsWith(":no") || id.EndsWith(":cancel") || id.EndsWith(":later") || id.EndsWith(":close") ? MenuSound.Back : MenuSound.Choose);
    }
}
