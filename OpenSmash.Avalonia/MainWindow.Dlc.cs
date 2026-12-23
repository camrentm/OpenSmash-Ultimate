using Avalonia.Platform.Storage;
using OpenSmash.Core;
using OpenSmash.Launcher;

namespace OpenSmash;

// Settings > DLC's buttons, as the Windows launcher's (OpenSmash.Launcher/LauncherForm.Dlc.cs tells how it works): the files
// or the folder picked are read by tools/nca.py aoc-cfg --merge, which adds the DLC in them to the list the game reads.
// Nothing is copied and nothing is built again. The page itself: Visuals/DlcArtwork.cs.
public sealed partial class MainWindow
{
    async Task DlcAdd(bool folder)
    {
        if (Surface.DlcBusy) return;
        string root = RequireProject().Root;
        if (!Directory.Exists(Path.GetDirectoryName(DlcList.File(root)))) { Surface.Alert("Set up the game first", "DLC is added to a game that is already set up."); return; }
        string[] picked = folder ? await PickDlcFolder("Folder with your DLC files, or an emulator's registered folder") : await PickDlcFiles();
        if (picked.Length == 0) return;
        // (the install's keys folder; else keys beside the DLC; else the ones setup found, an emulator's; else asked for)
        string beside = folder ? picked[0] : Path.GetDirectoryName(picked[0]) ?? "";
        string? keys = DlcList.SavedKeys(root) ?? new[] { beside, Surface.KeysFolder }.FirstOrDefault(DlcList.HasKeys);
        if (keys == null)
        {
            keys = (await PickDlcFolder("Folder with your prod.keys")).FirstOrDefault();
            if (keys == null) return;
            if (!DlcList.HasKeys(keys)) { Surface.Alert("No keys found", UiLocale.Format("There is no prod.keys in {0}.", keys)); return; }
        }
        await DlcRead(root, picked, keys);
    }

    internal async Task DlcRead(string root, string[] picked, string keys)
    {
        if (Surface.DlcBusy) return;
        Surface.BeginDlc();
        string answer = "";
        try
        {
            await EnsureToolsPython();
            string output = await Python("nca.py", ["aoc-cfg", .. picked, "--keys", keys, "--out", DlcList.File(root), "--app", DlcList.App, "--merge"]);
            if (DlcList.Result(output) is not { } r) throw new InvalidOperationException(output);
            if (r.Found == 0) answer = UiLocale.Text("No Super Smash Bros. Ultimate DLC found. Nothing was changed.");
            else
            {
                try { File.Delete(Path.Combine(Path.GetDirectoryName(DlcList.File(root))!, "aoc.none")); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // ("no DLC" from the build's step 7)
                answer = r.New == 0 ? UiLocale.Format("Packages found: {0}. All of them were already on.", r.Found)
                    : UiLocale.Format("Packages found: {0}. Newly turned on: {1}. If the game is open, restart it.", r.Found, r.New);
            }
        }
        catch (Exception error)
        {
            // (a tool's last lines say what went wrong; the rest is its trace)
            var lines = error.Message.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0).ToArray();
            answer = UiLocale.Text("Could not read the DLC.") + "\n" + string.Join("\n", lines.TakeLast(3));
        }
        finally { Surface.EndDlc(answer); }
    }

    async Task<string[]> PickDlcFolder(string title)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = UiLocale.Text(title), AllowMultiple = false });
        return folders.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray();
    }

    async Task<string[]> PickDlcFiles()
    {
        // (both cases: a file dialog on Linux tells .NSP from .nsp)
        var types = new FilePickerFileType("Switch DLC") { Patterns = DlcList.Extensions.SelectMany(e => new[] { "*" + e, "*" + e.ToUpperInvariant() }).ToArray() };
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = UiLocale.Text("Your DLC files"), AllowMultiple = true, FileTypeFilter = [types, FilePickerFileTypes.All] });
        return files.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray();
    }
}
