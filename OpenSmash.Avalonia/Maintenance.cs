using OpenSmash.Core;
namespace OpenSmash;
public sealed partial class MainWindow
{
    const string BugReportUrl="https://github.com/OpenSmash-Ultimate/OpenSmash-Ultimate/issues/new?template=bug_report.yml";
    internal static string BugReport(string version)=>BugReportUrl+(version.Length>0?"&version="+Uri.EscapeDataString(version):"");
    // Settings > Update > Report a problem: the folder with the game's log (on Windows with play.log selected) and the
    // project's bug form in the browser, the version filled in. As the Windows launcher's.
    void ReportProblem()
    {
        var p=RequireProject();string folder=p.PathIn("build"),log=Path.Combine(folder,"play.log");
        try
        {
            if(p.Platform==DesktopPlatform.Windows&&File.Exists(log))System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe"){Arguments="/select,\""+log+"\""})?.Dispose();
            else if(Directory.Exists(folder))Commands.OpenPath(folder);
        }
        catch(Exception error) when(error is System.ComponentModel.Win32Exception or InvalidOperationException){}   // (the form is the part that counts)
        Commands.OpenPath(BugReport(VersionInfo.Launcher));
    }

    // Settings > Update > BUILD GAME + LAUNCHER (main's update:build). The game is built in place
    // (Windows: tools/rebuild-all.ps1 -GameOnly; elsewhere tools/build_game.py), then the launcher is rebuilt and
    // restarted by the same helper an update uses, when the .NET SDK is installed.
    async Task RebuildAll()
    {
        if(Surface.GameRunning||Surface.RoomGameRunning){Surface.Alert("Close the game","Close the game before building again.");return;}
        if(_updateBusy||Surface.OperationRunning||Surface.IsInstalling)return;
        var p=RequireProject();
        string script=p.PathIn("tools",p.Platform==DesktopPlatform.Windows?"rebuild-all.ps1":"build_game.py");
        if(!File.Exists(script)){Surface.Alert("Something went wrong",OpenSmash.Launcher.UiLocale.Format("This file is missing: {0}",script));return;}
        _updateBusy=true;Surface.SetOperationLabel("Building the game");Surface.OperationRunning=true;Surface.InvalidateVisual();
        string failure="";bool launcher=false;
        try
        {
            await EnsureToolsPython();
            Command command=p.Platform==DesktopPlatform.Windows
                ?new("powershell.exe",["-NoLogo","-NoProfile","-ExecutionPolicy","Bypass","-File",script,"-GameOnly"],p.Root)
                :new(p.Python,["-u",script],p.Root);
            await RunUpdateStep(command,"rebuild_all.log");
            launcher=CanBuildSharedLauncher()&&await DotnetSdkAvailable();
        }
        catch(Exception error){failure=error.Message;}
        finally{_updateBusy=false;Surface.OperationRunning=false;Surface.InvalidateVisual();}
        if(_closed)return;
        if(failure.Length>0){Surface.Alert("Build did not finish",failure+"\n\nThe log is build/logs/rebuild_all.log.");return;}
        if(launcher){try{ScheduleLauncherBuildAndRestart();}catch(Exception error){Surface.Alert("The launcher was not updated",error.Message);}return;}
        Surface.SetProject(p);
        Surface.Alert("Game built","The game was rebuilt. The launcher was not: install the .NET 8 SDK to rebuild it, or use the release launcher.");
    }
}
