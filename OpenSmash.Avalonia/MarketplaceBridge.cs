using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Threading;
using OpenSmash.Core;

namespace OpenSmash;

public sealed partial class MainWindow
{
    // The controller's upper button installs a mod right from the list: asked first. The page keeps what a yes goes on with.
    void AskMarketplaceInstall(string id, string name, string size)
    {
        if (!Regex.IsMatch(id, @"^(?:(?:Sound|Tool|Wip)/)?\d{1,12}$") || !Surface.MarketplaceOpen || Surface.GameRunning) return;
        Surface.Confirm("Install this mod?", size.Length is 0 or > 12 ? name : name + " (" + size + ")",
            () => _ = Surface.MarketplaceScript($"window.__osm&&window.__osm.sure({JsonSerializer.Serialize(id)})"), "Install", main: true);
    }

    async Task MarketplaceMessage(string message, bool sure = false)
    {
        try
        {
            using var doc = JsonDocument.Parse(message);
            var root = doc.RootElement;
            string Get(string key) => root.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
            string type = Get("type"), id = Get("modId"), name = Get("name");
            switch (type)
            {
                case "ready": Surface.MarketplaceLoaded(); await PushMarketplaceState(); return;
                case "escape": Surface.MarketplaceLeave(); return;
                case "sound": Surface.MarketplaceSound(Get("name")); return;
                case "detail": return;
                case "type": Surface.MarketplaceType(Get("text")); return;
                case "pad": Surface.MarketplacePad(Get("act"), Get("back")); return;
                case "ask_install": AskMarketplaceInstall(id, name, Get("size")); return;
                case "help": Surface.MarketplaceHelp(Get("text")); return;
                case "open_external": OpenExternal(Get("url")); return;
            }
            if (type is not ("install" or "update" or "remove" or "install_component" or "install_plugin")) return;
            string[] arguments;
            string script = "os_mods.py";
            if (type is "install" or "update" or "remove")
            {
                if (!Regex.IsMatch(id, @"^(?:(?:Sound|Tool|Wip)/)?\d{1,12}$")) return;
                string file = Get("fileId");
                if (file.Length > 0 && !Regex.IsMatch(file, @"^\d{1,12}$")) return;
                string[] old = type == "update" ? Surface.ModFoldersOf(id, Get("oldFile")) : [];
                if (type == "update" && (file.Length == 0 || old.Length == 0)) return;
                arguments = type == "update" ? ["update", file, .. old] : type == "remove" ? ["remove-id", id] : file.Length > 0 ? ["install", id, file] : ["install", id];
            }
            else
            {
                string component = Get("component");
                id = type == "install_component" ? "component:" + component : "plugin:" + name;
                string plugin = component == "arcropolis" ? "libarcropolis.nro" : "";
                if (component == "skyline")
                {
                    // The native runtime already supplies Skyline's loader APIs.
                    await MarketplaceStatus(id, "done", "OpenSmash has its own Skyline. There is nothing to install.", 100);
                    await PushMarketplaceState(); return;
                }
                if (type == "install_plugin")
                {
                    if (!Uri.TryCreate(Get("url"), UriKind.Absolute, out var uri) || uri.Scheme != "https" || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)) return;
                    string repo = string.Join('/', uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Take(2)).ToLowerInvariant();
                    plugin = repo switch { "hdr-development/smashline" => "libsmashline_plugin.nro", "ultimate-research/nro-hook-plugin" => "libnro_hook.nro", "raytwo/arcropolis" => "libarcropolis.nro", "csharpm7/lib_paramconfig" => "native", _ => "" };
                    if (plugin == "native") { await MarketplaceStatus(id, "done", "OpenSmash has its own ParamConfig. There is nothing to install.", 100); return; }
                }
                if (plugin.Length == 0) { await MarketplaceStatus(id, "error", "OpenSmash does not have this plugin yet.", 0); return; }
                script = "std_plugins.py";
                arguments = ["fetch", "--tree", RequireProject().Root, plugin];
            }
            if (_checkingChanges || _playPreflight || Surface.HasPrompt || Surface.GameRunning || Surface.IsInstalling || Surface.ModsRunning || Surface.OperationRunning)
            { await MarketplaceStatus(id, "error", "Close the game and wait for the current operation to finish.", 0); return; }
            if (type == "remove" && !sure)
            {   // (asked as on the Mods page)
                Surface.Confirm("Remove mod?", OpenSmash.Launcher.UiLocale.Format("Remove {0} from your mods?", name), () => _ = MarketplaceMessage(message, true), "Remove");
                return;
            }
            Surface.SetOperationLabel(type=="remove"?"Removing mod":OpenSmash.Launcher.UiLocale.Format("Installing {0}",name));
            Surface.OperationRunning = true;
            try
            {
                await MarketplaceStatus(id, "downloading", OpenSmash.Launcher.UiLocale.Format(type == "remove" ? "Removing {0}" : "Installing {0}", name), 0);
                var stop = script == "os_mods.py" && type != "remove" ? ModStoppable() : default;
                string result = await Python(script, arguments, line =>
                {
                    if (script == "os_mods.py" && type != "remove") ModProgress(line, name);
                    if (!line.StartsWith("LOG ")) return;
                    string text = line[4..].Trim();
                    var percent = Regex.Match(text, @"^percent (\d+)$");
                    int progress = percent.Success ? Math.Clamp(int.Parse(percent.Groups[1].Value), 0, 100) : 92;
                    Dispatcher.UIThread.Post(async () => await MarketplaceStatus(id, progress < 85 ? "downloading" : "installing", percent.Success ? OpenSmash.Launcher.UiLocale.Format("Installing {0}", name) : text, progress));
                }, stop);
                if (script == "os_mods.py")
                {
                    var response = ModResult(result);   // (ModLists.cs)
                    if(type!="remove"&&response.TryGetProperty("names",out var added))
                        new ModChanges(RequireProject()).Remember(added.EnumerateArray().Select(n=>n.GetString()!));
                }
                await PushMarketplaceState();
                await MarketplaceStatus(id, "done", OpenSmash.Launcher.UiLocale.Format(type == "remove" ? "{0} removed." : "{0} installed.", name), 100);
            }
            catch (Exception error)
            {
                string why = PlainCause(FetchError(error.Message));
                if (type != "remove" && why.StartsWith("HTTP Error")) why = "GameBanana has a problem. Try again in a few minutes.";
                await MarketplaceStatus(id, "error", why, 0, name);
            }
            finally { ModStoppableDone(); if (!_closingAnyway) Surface.OperationRunning = false; Surface.InvalidateVisual(); }
        }
        catch (JsonException) { /* Malformed web messages must not close the launcher. */ }
        catch (Exception error) { Surface.Alert("Mod browser", error.Message); }
    }

    static void OpenExternal(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https") Commands.OpenPath(uri.AbsoluteUri);
    }

    Task PushMarketplaceState() => RefreshMods();

    /// <summary>what is installed, for the page's badges and buttons: after every change, also one made on the Mods page</summary>
    async Task TellMarketplace(Project p)
    {
        if (!Surface.MarketplaceIsReady) return;
        string folder = p.PathIn("skyline", "plugins");
        var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.nro").Select(Path.GetFileNameWithoutExtension) : [];
        var plugins = files.Append("libparam_config").Distinct().ToArray();
        var inventory = new { moddingReady = plugins.Contains("libarcropolis"), plugins, mods = Surface.InstalledModFolders, loaders = new { skyline = p.IsBuilt, arcropolis = plugins.Contains("libarcropolis") } };
        await Surface.MarketplaceScript($"window.__osm && (window.__osm.setInstalled({JsonSerializer.Serialize(Surface.InstalledModIds)}, {JsonSerializer.Serialize(Surface.InstalledModFiles)}), window.__osm.setInventory({JsonSerializer.Serialize(inventory)}));");
    }

    Task MarketplaceStatus(string modId, string state, string message, double percent, string detail = "") =>
        Surface.MarketplaceScript($"window.__osm && window.__osm.status({JsonSerializer.Serialize(new { modId, state, message, percent, detail })});");
}
