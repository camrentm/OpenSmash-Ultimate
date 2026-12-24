using OpenSmash.Core;
using OpenSmash.Visuals;

// The menus' sounds from the player's own game (Core/GameSounds.cs, tools/menu_sounds.py): kept files, damaged ones, and which
// sound is heard before and after. Every sound here is made up.
static class GameSoundChecks
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception("FAIL " + what); Console.WriteLine("PASS " + what); }

    public static async Task Run(string temporary)
    {
        string root = Path.Combine(temporary, "game-sounds"), settings = Path.Combine(root, "own"), folder = Path.Combine(settings, "menu-sounds");
        string? was = Environment.GetEnvironmentVariable("OPENSMASH_SETTINGS_DIR"), off = Environment.GetEnvironmentVariable(GameSounds.Variable);
        try
        {
            Environment.SetEnvironmentVariable("OPENSMASH_SETTINGS_DIR", settings); Environment.SetEnvironmentVariable(GameSounds.Variable, null);
            var tracks = MenuSounds.GameTracks;
            Check(Enum.GetValues<MenuSound>().All(s => tracks.ContainsKey(s) == (s != MenuSound.Edge)), "every menu sound has a track of the game's, but the end of a list");
            static double Loud(MenuSound s) => Math.Sqrt(MenuSounds.Samples(s).Sum(v => (double)v * v));
            Check(MenuSounds.FromGame(MenuSound.Edge) == null && Loud(MenuSound.Edge) > 0 && Loud(MenuSound.Edge) < Loud(MenuSound.Bump) / 3, "which has a much softer one than a refusal");
            Check(GameSounds.Kept(tracks.Values).Count == 0, "without the game's files there are none of its sounds");
            byte[] made = MenuSounds.Wave(MenuSound.Move, 1);
            Check(GameSounds.Read(made) is { Rate: MenuSounds.Rate, Channels: 1 } own && own.Samples.SequenceEqual(MenuSounds.Samples(MenuSound.Move)), "and the launcher's own is heard");

            var sound = new GameSound([100, -200, 3000, -32768], 48000, 2); string move = tracks[MenuSound.Move], back = tracks[MenuSound.Back];
            MenuSounds.UseGame(new Dictionary<string, GameSound> { [move] = sound });
            byte[] file = MenuSounds.Wave(MenuSound.Move, 1), half = MenuSounds.Wave(MenuSound.Move, .5);
            Check(GameSounds.Read(file) is { Rate: 48000, Channels: 2 } same && same.Samples.SequenceEqual(sound.Samples), "the game's sound is heard at its own rate, with both channels");
            Check(GameSounds.Read(half)!.Samples.SequenceEqual(new short[] { 50, -100, 1500, -16384 }), "the volume applies to it");
            Check(MenuSounds.FromGame(MenuSound.Back) == null && GameSounds.Read(MenuSounds.Wave(MenuSound.Back, 1))!.Rate == MenuSounds.Rate, "one the game's files lack stays the launcher's own");

            Directory.CreateDirectory(folder); File.WriteAllBytes(Path.Combine(folder, move + ".wav"), file); File.WriteAllBytes(Path.Combine(folder, back + ".wav"), file[..^3]);
            var kept = GameSounds.Kept(tracks.Values);
            Check(kept.Count == 1 && kept[move].Samples.SequenceEqual(sound.Samples) && !File.Exists(Path.Combine(folder, back + ".wav")), "kept sounds are read again, a damaged one is thrown away");
            Check(GameSounds.Read([]) == null && GameSounds.Read(new byte[100]) == null, "what is no wave file is no sound");
            Environment.SetEnvironmentVariable(GameSounds.Variable, "0");
            Check(GameSounds.Kept(tracks.Values).Count == 0, "OPENSMASH_GAME_SOUNDS=0 turns them off"); Environment.SetEnvironmentVariable(GameSounds.Variable, null);

            // a stand-in for the tool, which says what it was asked for
            foreach (string d in new[] { "tools", "runtime", "build", "dump/modules" }) Directory.CreateDirectory(Path.Combine(root, d));
            File.WriteAllText(Path.Combine(root, "tools", "os_mods.py"), "");
            var project = new Project(root, Project.CurrentPlatform);
            Check(!await GameSounds.Extract(project, [back], default), "without an installed game nothing is asked of it");
            string python = OperatingSystem.IsWindows() ? "" : new[] { "/usr/bin/python3", "/usr/local/bin/python3" }.FirstOrDefault(File.Exists) ?? "";
            if (python != "")
            {
                File.WriteAllText(Path.Combine(root, "build", "python_path.txt"), python); File.WriteAllText(Path.Combine(root, "dump", "modules", "romfs.cfg"), "");
                File.WriteAllText(Path.Combine(root, "tools", "menu_sounds.py"), "import shutil, sys\nout, names = sys.argv[2], sys.argv[3:]\nfor n in names: shutil.copy(out + '/" + move + ".wav', out + '/' + n + '.wav')\n");
                Check(await GameSounds.Extract(project, [back], default) && GameSounds.Kept([back]).Count == 1, "a missing sound is taken out of the installed game and kept");
                File.WriteAllText(Path.Combine(root, "tools", "menu_sounds.py"), "raise SystemExit(2)\n");
                Check(!await GameSounds.Extract(project, [back], default), "a game that cannot be read changes nothing");
            }
        }
        finally
        {
            MenuSounds.UseGame(new Dictionary<string, GameSound>());
            Environment.SetEnvironmentVariable("OPENSMASH_SETTINGS_DIR", was); Environment.SetEnvironmentVariable(GameSounds.Variable, off);
        }
    }
}
