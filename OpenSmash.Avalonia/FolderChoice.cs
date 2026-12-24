using Avalonia.Platform.Storage;
namespace OpenSmash;

// Choosing a folder: in the system's own window, or in the launcher's when a controller asked for it (Visuals/FolderBoard.cs).
public sealed partial class MainWindow
{
    /// <param name="title">of the system's window</param>
    /// <param name="heading">of the launcher's own, shorter</param>
    async Task<string?> PickFolder(string title, string heading, string start = "", string file = "", string found = "", params string[] places)
    {
        if (Surface.FoldersHere) return await Surface.ChooseFolder(heading, start, file, found, places);
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = OpenSmash.Launcher.UiLocale.Text(title), AllowMultiple = false });
        return picked.FirstOrDefault()?.TryGetLocalPath();
    }

    /// <param name="kind">what the files are, for the system's window</param>
    /// <param name="endings">.zip</param>
    async Task<string[]> PickFiles(string title, string heading, string kind, string[] endings, bool many, bool others = false)
    {
        if (Surface.FoldersHere) return await Surface.ChooseFiles(heading, endings, many, DownloadsFolder());
        // (both cases: a file window on Linux tells .NSP from .nsp)
        var type = new FilePickerFileType(kind) { Patterns = [.. endings.SelectMany(e => new[] { "*" + e, "*" + e.ToUpperInvariant() })] };
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = many, FileTypeFilter = others ? [type, FilePickerFileTypes.All] : [type] });
        return [.. files.Select(f => f.TryGetLocalPath()).OfType<string>()];
    }
    /// <summary>where a file that was fetched most likely is; "" without one: the places of this computer</summary>
    internal static string DownloadsFolder()
    {
        string at = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        // (Windows: it can be moved, to another drive or into OneDrive, and only Windows knows where to)
        if (OperatingSystem.IsWindows() && SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out string moved) == 0) at = moved;
        return Directory.Exists(at) ? at : "";
    }
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
    static extern int SHGetKnownFolderPath(in Guid folder, uint flags, IntPtr user, out string path);

    // Where the emulators keep the keys, for those that are there.
    static string[] KeyPlaces()
    {
        string data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return [.. new[] { "eden", "yuzu", "suyu", "sudachi", "citron", "torzu" }.SelectMany(name => new[] { Path.Combine(data, name, "keys"), Path.Combine(local, name, "keys") }).Append(Path.Combine(data, "Ryujinx", "system"))
            .Where(at => File.Exists(Path.Combine(at, "prod.keys"))).Distinct()];
    }
}
