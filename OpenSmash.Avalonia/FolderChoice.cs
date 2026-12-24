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

    // Where the emulators keep the keys, for those that are there.
    static string[] KeyPlaces()
    {
        string data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return [.. new[] { "eden", "yuzu", "suyu", "sudachi", "citron", "torzu" }.SelectMany(name => new[] { Path.Combine(data, name, "keys"), Path.Combine(local, name, "keys") }).Append(Path.Combine(data, "Ryujinx", "system"))
            .Where(at => File.Exists(Path.Combine(at, "prod.keys"))).Distinct()];
    }
}
