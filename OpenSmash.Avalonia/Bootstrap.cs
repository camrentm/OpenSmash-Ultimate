using System.Diagnostics;
using System.Net.Http;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using OpenSmash.Core;

namespace OpenSmash;

public sealed partial class MainWindow
{
    static readonly HttpClient BootstrapHttp = new() { Timeout = TimeSpan.FromMinutes(30) };
    CancellationTokenSource? _bootstrapCancel;
    bool _closeAfterBootstrap;

    static string DefaultBootstrapParent() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Games");

    /// <summary>(Windows) the folder a launcher started from somewhere else opens next time, this one or OpenSmash.exe</summary>
    static void RememberInstall(string folder)
    {
        if (!OperatingSystem.IsWindows()) return;
        try { InstallFolder.Remember(folder); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Trace.WriteLine(error); }
    }

    async Task ChooseBootstrapParent()
    {
        if (_bootstrapCancel != null) return;
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose where to create the OpenSmash folder", AllowMultiple = false });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is string parent) Surface.SetBootstrapParent(parent);
    }

    async Task DownloadProject()
    {
        if (_bootstrapCancel != null) return;
        _bootstrapCancel = new CancellationTokenSource(); Surface.StartBootstrap();
        try
        {
            var (source, release) = await BootstrapSource.ToInstall(_bootstrapCancel.Token);
            var result = await new ProjectBootstrap(BootstrapHttp).Install(Surface.BootstrapParent, source, LauncherDeployment.Current,
                progress => Dispatcher.UIThread.Post(() => Surface.BootstrapProgress(progress)), _bootstrapCancel.Token);
            if (release != null && !result.Existing) Updater.WriteLobby(release, result.ProjectFolder);
            Surface.FinishBootstrap(); SetProject(result.ProjectFolder); RememberInstall(result.ProjectFolder);
            // Continue from the installed copy. Existing projects remain in this window.
            if (result.Launcher is { } executable)
            {
                try
                {
                    var start = new ProcessStartInfo(executable) { WorkingDirectory = result.ProjectFolder, UseShellExecute = false };
                    start.ArgumentList.Add("--project"); start.ArgumentList.Add(result.ProjectFolder);
                    if (OperatingSystem.IsWindows()) start.ArgumentList.Add("--handoff");   // (it waits for this one to close: WindowsStart.cs)
                    using var child = Process.Start(start) ?? throw new IOException("The installed launcher did not start.");
                    _closeAfterBootstrap = true;
                }
                catch (Exception error) { Surface.Alert("OpenSmash is ready", "The project was installed. Setup can continue in this window.\n\n" + error.Message); }
            }
        }
        catch (OperationCanceledException) { Surface.FinishBootstrap("Download cancelled. No existing project files were changed."); }
        catch (Exception error)
        {   // (v0.5.5) the first download stopped: reported on its own, its code shown (MainWindow.SetupReports.cs)
            string line = ReportSetup(new SetupFailure { Kind = "install_error", Where = "first start: download of the project", Error = SetupReport.Describe(error), Detail = error.ToString() },
                                      (before, now) => Surface.ShowReportLine(before, now));
            string shown = error.Message + (line.Length > 0 ? "\n\n" + line : "");
            if(Surface.IsFirstRun)Surface.FinishBootstrap(shown);else Surface.Alert("Setup",shown);
        }
        finally
        {
            _bootstrapCancel.Dispose(); _bootstrapCancel = null;
            if (_closeAfterBootstrap) Close();
        }
    }
}
