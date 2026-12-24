using System.Net.Http;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using OpenSmash.Core;
using OpenSmash.Visuals;

namespace OpenSmash;

public sealed partial class MainWindow : Window
{
    public ClassicSurface Surface { get; } = new();
    Project? _project;
    CancellationTokenSource? _installerCancel;
    StreamWriter? _installerInput;
    TaskCompletionSource<string>? _shaderPriority;
    bool _closeAfterInstall;
    readonly bool _backgroundActions;
    readonly SemaphoreSlim _modStatusGate=new(1,1);
    static readonly HttpClient Http=new() {Timeout=TimeSpan.FromSeconds(20)};

    public MainWindow(string[] args,string? launcherDirectory=null,bool enableBackgroundActions=true)
    {
        _backgroundActions=enableBackgroundActions;StartTimes.Mark("surface");
        Title="OpenSmash";WindowDecorations=Avalonia.Controls.WindowDecorations.None;CanResize=true;MinWidth=640;MinHeight=360;
        Background=Avalonia.Media.Brush.Parse("#050505");Width=1440;Height=810;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;Content=Surface;
        InitializeWindowsChrome();
        Surface.ShadersPending=()=>_project?.IsBuilt==true&&!ShadersDone();
        using(var stream=typeof(MainWindow).Assembly.GetManifestResourceStream("opensmash.ico")) if(stream!=null)Icon=new WindowIcon(stream);
        if(enableBackgroundActions)Surface.ActionRequested+=async id=>await Action(id);
        Surface.DragRequested+=e=>
        {
            // Windows runs the move loop inside BeginMoveDrag: fit once on release, not while crossing monitors.
            _moving=OperatingSystem.IsWindows();try{BeginMoveDrag(e);}finally{if(_moving){_moving=false;FitToScreen();}}
        };
        Surface.ResizeRequested+=(edge,e)=>BeginResizeDrag(edge,e);
        ScalingChanged+=(_,_)=>{if(!_moving)Dispatcher.UIThread.Post(FitToScreen);};
        if(OperatingSystem.IsWindows())Win32Properties.AddWndProcHookCallback(this,KeepAspectWhileSizing);
        else Resized+=(_,e)=>{if(e.Reason==WindowResizeReason.User)Dispatcher.UIThread.Post(KeepAspect);};
        if(enableBackgroundActions)Surface.RegionChangedRequested+=()=>_=RegionChanged();   // (MainWindow.Discord.cs)
        if(enableBackgroundActions)Surface.MarketplaceMessage+=async message=>await MarketplaceMessage(message);
        Surface.InputRequested+=answer=> {if(_shaderPriority!=null){_shaderPriority.TrySetResult(answer);return;}try{_installerInput?.WriteLine(answer);}catch(IOException error){Surface.Alert("Input failed",error.Message);} };
        Closing+=(_,e)=>
        {
            if(Surface.GameRunning&&!Surface.StartingGame){e.Cancel=true;Surface.Alert("Close the game","Close the game before exiting the launcher.");}
            else if(_bootstrapCancel!=null){e.Cancel=true;Surface.Confirm("Cancel the download?","The project will be left untouched. You can download again later.",()=>{_closeAfterBootstrap=true;CancelDownload();},"Stop","Keep going");}
            else if(Surface.IsInstalling){e.Cancel=true;Surface.Confirm("Stop the build?","Nothing that finished is lost. The next start goes on from where it stopped.",()=>{_closeAfterInstall=true;StopInstall();},"Stop","Keep going");}
            else if(_hdrCancel!=null){e.Cancel=true;Surface.Confirm("Stop and close?","HDR isn't ready yet. What it already downloaded is kept for next time.",()=>{if(_hdrCancel==null){Close();return;}_closeAfterHdr=true;HdrStop();},"Stop","Keep going");}
            else if(Surface.OperationRunning){e.Cancel=true;Surface.Alert("Working","Wait for the current mod operation to finish before closing.");}
        };
        Opened+=(_,_)=>
        {
            StartTimes.Mark("opened");
            Surface.StartEntrance();
            _opened=true;
            if(enableBackgroundActions){_=CheckExternalChanges(atBoot:true);_=GameSoundsStart();Surface.OnceOpen(()=>{if(_closed)return;CommunityStart();if(_project!=null)ArenaInit(_project.Root);});}
            Surface.Focus();
            if(Screens.Primary is { } screen)
            {
                int h=Math.Min((int)(screen.WorkingArea.Height*.88),(int)(810*screen.Scaling));int w=(int)(h*16d/9);
                if(w>screen.WorkingArea.Width*.94){w=(int)(screen.WorkingArea.Width*.94);h=(int)(w*9d/16);}
                Width=w/screen.Scaling;Height=h/screen.Scaling;
                Position=new PixelPoint(screen.WorkingArea.X+(screen.WorkingArea.Width-w)/2,screen.WorkingArea.Y+(screen.WorkingArea.Height-h)/2);
            }
        };
        Closed+=(_,_)=>{_closed=true;_=_fileCheckCancel?.CancelAsync();ArenaClosed();CommunityStop();Surface.CancelChangePrompt();_shaderCancel?.Cancel();};
        if(enableBackgroundActions)Activated+=(_,_)=>{if(_opened)_=CheckExternalChanges();};
        if(enableBackgroundActions)Activated+=(_,_)=>_=ArenaLook();   // (installed, updated or started by SSBU Arena itself meanwhile)
        Activated+=(_,_)=>Surface.InvalidateVisual();   // (Pace.cs)
        Activated+=(_,_)=>Surface.NewsReadReload();   // (the game's own news may have marked some read)
        Activated+=(_,_)=>Surface.ReloadSettingsIfChanged();   // (the game's Esc menu or an editor changed the settings files: SettingsDefinitions.cs)
        string? root=null;int at=Array.IndexOf(args,"--project");if(at>=0&&at+1<args.Length)root=args[at+1];
        try
        {
            if(args.Contains("--first-run"))root=null;
            else root??=Project.AtLauncherLocation(launcherDirectory??AppContext.BaseDirectory);
            if(root!=null)SetProject(root,args.Contains("--installer"));
        }
        catch(Exception error){Surface.Alert("Could not open project",error.Message);}
        if(_project==null)Surface.ShowFirstRun(DefaultBootstrapParent());
        StartTimes.Mark("window");
        if(args.Contains("--play")&&_project?.IsBuilt==true)Opened+=async(_,_)=>await Play();
    }

    bool _moving;
    // A monitor with other scaling keeps the size in DIPs, so the window can grow past that screen.
    void FitToScreen()
    {
        if(_closed||WindowState!=WindowState.Normal||Screens.ScreenFromWindow(this) is not { } screen)return;
        double scale=RenderScaling;var now=new PixelRect(Position,PixelSize.FromSize(ClientSize,scale));
        var fit=FitToArea(now,screen.WorkingArea);if(fit==now)return;
        Width=fit.Width/scale;Height=fit.Height/scale;Position=fit.Position;
    }
    internal static PixelRect FitToArea(PixelRect window,PixelRect area)
    {
        if(window.Width<=area.Width&&window.Height<=area.Height)return window;
        int h=(int)(area.Height*.88),w=(int)(h*16d/9);
        if(w>area.Width*.94){w=(int)(area.Width*.94);h=(int)(w*9d/16);}
        int x=Math.Clamp(window.X+(window.Width-w)/2,area.X,area.Right-w),y=Math.Clamp(window.Y+(window.Height-h)/2,area.Y,area.Bottom-h);
        return new PixelRect(x,y,w,h);
    }
    void KeepAspect()
    {
        if(_closed||WindowState!=WindowState.Normal)return;
        double h=Math.Round(ClientSize.Width*9/16);if(Math.Abs(h-ClientSize.Height)>1)Height=h;
    }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct Win32Rect{public int Left,Top,Right,Bottom;}
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out Win32Rect rect);
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool GetClientRect(IntPtr hwnd,out Win32Rect rect);
    IntPtr KeepAspectWhileSizing(IntPtr hwnd,uint message,IntPtr edge,IntPtr rectPointer,ref bool handled)
    {
        const uint WM_SIZING=0x0214;if(message!=WM_SIZING||!GetWindowRect(hwnd,out var outer)||!GetClientRect(hwnd,out var inner))return IntPtr.Zero;
        var rect=System.Runtime.InteropServices.Marshal.PtrToStructure<Win32Rect>(rectPointer);
        int frameW=outer.Right-outer.Left-inner.Right,frameH=outer.Bottom-outer.Top-inner.Bottom;
        rect=SizeWithAspect(rect,(int)edge,frameW,frameH);
        System.Runtime.InteropServices.Marshal.StructureToPtr(rect,rectPointer,false);handled=true;return new IntPtr(1);
    }
    // WMSZ_ edges: 1 left, 2 right, 3 top, 4 top-left, 5 top-right, 6 bottom, 7 bottom-left, 8 bottom-right.
    static Win32Rect SizeWithAspect(Win32Rect r,int edge,int frameW,int frameH)
    {
        int w=r.Right-r.Left-frameW,h=r.Bottom-r.Top-frameH;
        if(edge is 3 or 6)w=(int)Math.Round(h*16d/9);else h=(int)Math.Round(w*9d/16);
        if(edge is 1 or 4 or 7)r.Left=r.Right-w-frameW;else r.Right=r.Left+w+frameW;
        if(edge is 3 or 4 or 5)r.Top=r.Bottom-h-frameH;else r.Bottom=r.Top+h+frameH;
        return r;
    }

    void SetProject(string root,bool forceInstaller=false)
    {
        _project=new Project(root,Project.CurrentPlatform);ProjectLayout.Normalize(_project.Root);
        LauncherCrash.Root=_project.Root;   // (v0.5.5: where launcher_crash.log goes)
        // (an online_server.txt without a line: the official lobby, the default - OpenSmash.Core.OnlineSettings)
        if(_backgroundActions)OpenSmash.Core.OnlineSettings.EnsureLine(_project.ConfigFile("online_server.txt"));
        Surface.SetProject(_project,forceInstaller);
        if(_opened&&_backgroundActions){_=CheckExternalChanges(atBoot:true);CommunityStart();ArenaInit(_project.Root);}   // (CommunityStart: MainWindow.Discord.cs)
    }
    Project RequireProject()=>_project??throw new InvalidOperationException("Choose an OpenSmash project folder first.");
    async Task ChooseProject()
    {
        if(await PickFolder("Choose OpenSmash project","Use existing copy",file:Path.Combine("config","version.ini"),found:"OpenSmash found") is { } folder)SetProject(folder);
    }
    async Task Action(string id)
    {
        try
        {
            if(_checkingChanges&&id=="play"){_playQueued=true;return;}
            if((_checkingChanges||_playPreflight)&&id is not ("close" or "min" or "max" or "arena:cancel" or "hdr:cancel"))return;
            switch(id)
            {
                case "close":Close();break;
                case var community when community.StartsWith("community:"):await CommunityAction(community);break;   // (MainWindow.Discord.cs)
                case var arena when arena.StartsWith("arena:"):await ArenaAction(arena);break;   // (MainWindow.Arena.cs)
                case "min":MinimizeWindow();break;
                case "max":WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;break;
                case "newsagain":if(!_newsAsked)_=NewsRefresh();break;   // (the News page after a failed fetch)
                case "newslink":if(Surface.NewsLink.Length>0)Commands.OpenPath(Surface.NewsLink);break;   // (the News page's button)
                case "project:ready":await CheckExternalChanges(atBoot:true);break;
                case "project:choose":await ChooseProject();break;
                case "bootstrap:browse":await ChooseBootstrapParent();break;
                case "bootstrap:download":await DownloadProject();break;
                case "bootstrap:cancel":CancelDownload();break;
                case "play":await Play();break;
                case "room:host":case "room:join":await StartRoom(host:id=="room:host");break;   // (the private room's menu: MainWindow.HostJoin.cs)
                case var hdr when hdr.StartsWith("hdr:"):await HdrAction(hdr);break;   // (the Play page's HDR card: MainWindow.Hdr.cs)
                case "settings:shaders":await CompileShaders("medium");break;
                case "settings:game":Surface.Navigate("setup");break;   // the build re-reads the game folder's DLC; finished steps are skipped
                case "shaders:cancel":_shaderCancel?.Cancel();break;
                case "pick:game":case "pick:keys":case "pick:firmware":
                    bool keys=id=="pick:keys";
                    if(await PickFolder("Choose "+id[5..]+" folder",keys?"Keys":id=="pick:game"?"Game files":"Firmware",Surface.FolderOf(id[5..]),keys?"prod.keys":"",keys?"prod.keys found":"",keys?KeyPlaces():[]) is { } folder)Surface.SetFolder(id[5..],folder);break;
                case "clear:firmware":Surface.SetFolder("firmware","");break;
                case "act:check" when Surface.IsInstaller:await CheckFiles();break;
                case "act:install":case "act:resume":await Install();break;
                case "act:stop":Surface.Confirm("Stop the build?","Nothing that finished is lost. You can resume from this screen.",StopInstall,"Stop","Keep going");break;
                case "act:logs":
                    string log=RequireProject().PathIn("build","logs");Directory.CreateDirectory(log);Commands.OpenPath(log);break;
                case "mods:refresh":case "act:refresh":await CheckExternalChanges(force:true);break;
                case "act:open":Commands.OpenPath(RequireProject().PathIn("mods"));break;
                case "act:setup":Surface.Navigate("setup_modding");await RefreshMods();break;
                case "act:browse":Surface.Navigate("mods_browser");Surface.EnsureMarketplace();break;
                case "act:check":await CheckMods();break;
                case "act:share":Surface.ShowSharePrompt();break;
                case "mods:set":await ModCommand(Surface.ModWanted.On?"enable":"disable",Surface.ModWanted.Names);break;   // (a mod's switch: ModsArtwork.cs)
                case "mods:copycode":await CopyModCode();break;
                case "mods:pastecode":await PasteModCode();break;
                case "mods:export":await ShareModList(true);break;
                case "mods:import":await ShareModList(false);break;
                case "mods:update":await UpdateMods();break;   // (ModLists.cs)
                case "act:add":await AddLocalMod();break;
                case "setup_start":case "setup_again":
                    Surface.PluginActivity(true);
                    try{await ModCommand("fetch",id=="setup_again"?["--again"]:[]);Surface.PluginActivity(false);}
                    catch(Exception error)
                    {   // (the page says it in words; elsewhere a box does)
                        string cause=FetchError(error.Message),why=PlainCause(cause);
                        if(why!=cause)Surface.PluginActivity(true,cause);   // (for the log)
                        Surface.PluginActivity(false,why,true);
                        if(Surface.CurrentView!="setup_modding")Surface.Alert("Download stopped",why);
                    }break;
                case "setup_add":await AddPluginFiles();break;
                case "act:remove":
                    string[] names=Surface.SelectedModNames;if(names.Length>0)Surface.Confirm("Remove mods?",OpenSmash.Launcher.UiLocale.Format("Remove {0} from this project?",string.Join(", ",names)),async()=>{try{await ModCommand("remove",names);}catch(Exception error){Surface.Alert("Could not remove",error.Message);}},"Remove");break;
                case "act:build":await ModCommand("build");break;
                case "act:rebuild":
                    string rebuild=await Surface.ShowRebuildPrompt();
                    if(rebuild is "build" or "refresh")await ModCommand(rebuild);break;
                case "settings:remap":Surface.Navigate("remap");break;   // the controller page (Visuals/ControllerArtwork.cs)
                case "settings:pads":
                    string pads=RequireProject().ConfigFile("controllers.ini");if(!File.Exists(pads))File.WriteAllText(pads,"[general]\nkeyboard_player = 1\nbackground = 1\n");Commands.OpenPath(pads);break;
                case "update:check":await CheckUpdates();break;
                case "update:apply":await ApplyUpdate();break;
                case "update:build":await RebuildAll();break;   // Maintenance.cs
                case "storage:refresh":Surface.SetStorageResult(await Python("data_location.py"));break;
                case "storage:move":
                    if(await PickFolder("Choose a destination for dump and build","Move game files") is { } target)Surface.Confirm("Move game files?","Move dump and build into "+target+"? Close the game first. This can take a while; links are left in their place.",async()=>{try{Surface.SetStorageResult(await Python("data_location.py","--move",target));}catch(Exception error){Surface.Alert("Move stopped",error.Message);}},"Move");break;
                default:
                    if(id.StartsWith("modtoggle:")&&int.TryParse(id[10..],out int row))await ModCommand(Surface.ModEnabled(row)?"disable":"enable",Surface.ModNames(row));
                    else if(id.StartsWith("modvariant:"))await ModCommand("enable",[id[11..]]);
                    else if(id.StartsWith("modrow:"))Surface.SelectMod(id);
                    break;
            }
        }
        catch(Exception error){Surface.Alert("OPENSMASH",error.Message.Length<300?PlainCause(error.Message):error.Message);}
    }

    bool _blockAsked;
    // Closing every program of a build, or clearing away an unpacked download, takes a moment: not on the window's thread.
    void StopInstall() { if(_installerCancel is not { } cancel)return;Surface.StoppingInstall();_=cancel.CancelAsync(); }
    void CancelDownload() { if(_bootstrapCancel is not { } cancel)return;Surface.CancellingBootstrap();_=cancel.CancelAsync(); }
    async Task Install()
    {
        if(Surface.IsInstalling)return;
        var p=RequireProject();
        if(!Surface.CheckFolders()){Surface.Alert("Fix these folders","Choose your game files and keys. The line under each folder says what is missing.");return;}
        if(Surface.Username==""){Surface.Alert("Type a username","Type a username before the build can start.");return;}
        if(p.Platform==DesktopPlatform.Windows&&!Surface.AcceptLicense){Surface.Alert("License terms","Accept Microsoft's license terms in Options before installing the compiler, or install the build tools yourself first.");return;}
        if(Surface.AskForSpace())return;
        if(!_blockAsked&&p.Platform==DesktopPlatform.Windows&&SmartAppControl.On(SmartAppControl.State()))
        {   // (it stops the compiler hours into the build)
            Surface.Confirm("Smart App Control is on","It blocks programs it does not know, and with them the build and the game. Turn it off in Windows Security, under App & browser control. Windows may not let you turn it on again without a reset.",()=>{_blockAsked=true;_=Action("act:install");},"Build anyway","Go back");return;
        }
        var options=new Commands.InstallOptions(Surface.GameFolder,Surface.KeysFolder,Surface.FirmwareFolder,Surface.Username,Surface.Jobs,
            Surface.Shortcuts,Surface.Firewall,Surface.Shaders,Surface.Updates,Surface.AcceptLicense);
        Directory.CreateDirectory(p.PathIn("build","logs"));
        await EndFileCheck();if(Surface.IsInstalling)return;
        Surface.BeginInstall();_installerCancel=new CancellationTokenSource();int exit=1;var awake=new KeepAwake();
        try
        {
            exit=await ProcessRunner.Run(Commands.Install(p,options),line=>Dispatcher.UIThread.Post(()=>Surface.ReceiveInstallLine(line)),_installerCancel.Token,
                logPath:p.PathIn("build","logs","installer_window.log"),inputReady:writer=>_installerInput=writer,
                environment:Commands.GuiEnvironment(p,options.Shortcuts,options.Firewall));
            // (macOS: Metal makes its own shaders as it plays, ShadersDone; tools/shader_aot.py has nothing to do there.)
            if(exit==0&&p.IsBuilt&&options.Shaders&&p.Platform!=DesktopPlatform.Windows&&p.Platform!=DesktopPlatform.MacOS)
            {
                _installerInput=null;_shaderPriority=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                Surface.ReceiveInstallLine("SHADER_PRIORITY?");string priority=await _shaderPriority.Task.WaitAsync(_installerCancel.Token);_shaderPriority=null;
                Surface.BeginShaderStep();
                exit=await ProcessRunner.Run(new Command(p.Python,[p.PathIn("tools","shader_aot.py"),"--priority",priority],p.Root),
                    line=>Dispatcher.UIThread.Post(()=>Surface.ReceiveInstallLine(line)),_installerCancel.Token,logPath:p.PathIn("build","logs","shader_window.log"));
            }
        }
        catch(OperationCanceledException){exit=130;Surface.ReceiveInstallLine("Build stopped. Completed work is kept; press Resume to continue.");}
        catch(Exception error){Surface.ReceiveInstallLine("ERROR: "+error.Message);}
        finally{awake.Dispose();_shaderPriority=null;_installerInput=null;_installerCancel.Dispose();_installerCancel=null;Surface.EndInstall(exit);if(!_closeAfterInstall)AskForAttention();if(exit!=0&&exit!=130&&!_closeAfterInstall)ReportInstallStop(p,exit);Surface.SetProject(p);_=GameSoundsStart();if(_closeAfterInstall)Close();}
    }
    async Task Play()
    {
        if(Surface.RoomGameRunning){Surface.Navigate("rooms");return;}   // rooms: the room session owns the game
        var p=RequireProject();if(!p.IsBuilt||Surface.GameRunning||Surface.IsInstalling||Surface.ModsRunning||Surface.OperationRunning)return;
        if(_playPreflight||_checkingChanges||Surface.HasPrompt||ArenaInTheWay())return;
        if(Surface.RoomMode&&!Surface.HdrLaunch){Surface.PlayRoom();return;}   // (Online mode's Yuzu room: the room page connects and starts the game, RoomsArtwork.cs)
        _playPreflight=true;Surface.FinishOpening();   // (the account, whose ticket the game takes along)
        try
        {
            if(!await PrepareExternalChanges(forPlay:true))return;
            if(!Surface.ValidateSettingsForPlay())return;
        }
        finally{_playPreflight=false;}
        if(_closed)return;
        if(await CheckStaleGame(p))return;   // (v0.5.5: a game not rebuilt after an update said first; Play again starts it as it is)
        Surface.GameRunning=true;Surface.StartingGame=true;Surface.InvalidateVisual();
        try
        {
            await Task.Delay(150); // Give the starting state its first frame before preparing mods.
            if(!Surface.HdrLaunch&&Directory.Exists(p.PathIn("mods"))&&File.Exists(p.PathIn("mods","mods.json")))await ModCommand(Surface.LaunchMode=="vanilla"?"vanilla":"apply",refresh:false);
            Directory.CreateDirectory(p.PathIn("build"));
            await EnsureOnlineFiles();   // #394: OnlineFiles.cs
            string log=p.PathIn("build","opensmash-play.log");
            // (v0.5.0: the account's lobby ticket for the official lobbies, renewed while the game runs; MainWindow.Account.cs)
            var ticket=await AccountPassForGame(p.Root);
            PresenceStop();   // (the game's own Rich Presence takes over; MainWindow.Discord.cs)
            int exit;
            DateTime started=DateTime.UtcNow;
            try
            {
                exit=await GameLaunch.Monitor(Commands.Play(p,true) with {Environment=WithHdr(WithPrivatePlay(ticket))},log,()=>{Surface.StartingGame=false;AccountGameStarted();Hide();},
                    nativeLog:p.Platform==DesktopPlatform.MacOS?p.PathIn("build","play.log"):null);
            }
            finally{AccountGameEnded(p.Root);}
            // (v0.5.5: the report the game wrote, or one made from its exit code when it crashed without one; MainWindow.Account.cs)
            _=AccountCrashReport(p.Root,started,exit,p.Platform==DesktopPlatform.MacOS?p.PathIn("build","play.log"):log);
            RestoreAfterGame(exit,log,p.PathIn("build"));
        }
        catch(Exception error)
        {
            Surface.ShowGameFailure("The game could not start or could not be monitored. "+error.Message,()=>Commands.OpenPath(p.PathIn("build")));
            Show();WindowState=WindowState.Normal;Activate();
        }
        finally{Surface.GameRunning=false;Surface.StartingGame=false;Surface.InvalidateVisual();PresenceStart();}
    }
    void RestoreAfterGame(int exit,string log,string logsDirectory)
    {
        Surface.GameRunning=false;Surface.StartingGame=false;
        if(exit!=0)
        {   // (v0.5.5) a game that could not use its game library, or wrote nothing: reported, its code in the message
            string line=ReportGameStart(_project?.Root,exit,log);
            Surface.ShowGameFailure(GameExitReport.Describe(exit,log)+(line.Length>0?"\n\n"+line:""),()=>Commands.OpenPath(logsDirectory));
        }
        Show();WindowState=WindowState.Normal;Activate();
    }
    Task<string> Python(string script,params string[] args)=>Python(script,args,null);
    async Task<string> Python(string script,string[] args,Action<string>? observe,CancellationToken cancellation=default)
    {
        var p=RequireProject();var output=new StringBuilder();
        int exit=await ProcessRunner.Run(new Command(p.Python,new[]{p.PathIn("tools",script)}.Concat(args).ToArray(),p.Root),line=>{output.AppendLine(line);observe?.Invoke(line);},cancellation);
        if(exit!=0)throw new InvalidOperationException(output.Length>0?FetchError(output.ToString()):$"{script} failed (exit {exit}).");
        return output.ToString().Trim();
    }
    /// <summary>how long the state of the mods is waited for: it takes a second or two, and nothing in the launcher can be chosen meanwhile</summary>
    internal static TimeSpan ModStatusPatience=TimeSpan.FromSeconds(90);
    async Task RefreshMods()
    {
        if(_project==null)return;
        var project=_project;
        await _modStatusGate.WaitAsync();
        try
        {
            if(project!=_project||_closed)return;
            using var patience=new CancellationTokenSource(ModStatusPatience);string output;
            try{output=await Python("os_mods.py",["status"],null,patience.Token);}
            catch(OperationCanceledException){throw new InvalidOperationException("The mods tool did not answer. Restart your computer if this happens again.");}
            string json=output.Split('\n').Last(l=>l.TrimStart().StartsWith('{'));
            using var document=JsonDocument.Parse(json);
            if(document.RootElement.TryGetProperty("error",out var error))throw new InvalidOperationException(error.GetString());
            if(project==_project&&!_closed){Surface.SetMods(json);await TellMarketplace(project);}
            try{string saved=Surface.SavedModsFile(project);Directory.CreateDirectory(Path.GetDirectoryName(saved)!);File.WriteAllText(saved,json);}
            catch(Exception saveError) when(saveError is IOException or UnauthorizedAccessException){}   // only a faster first paint is lost
        }
        finally{_modStatusGate.Release();}
    }
    /// <summary>why a tool stopped, without what else it wrote</summary>
    static string FetchError(string output)
    {
        string why=output.Trim();
        string? line=output.Split('\n').LastOrDefault(l=>l.StartsWith("RESULT "));
        if(line!=null)try{using var result=JsonDocument.Parse(line[7..]);if(result.RootElement.TryGetProperty("error",out var error))why=error.GetString()??why;}catch(JsonException){}
        return why;
    }
    // (mods.py names the file first: "Red Suit.zip: The file is damaged ...", a line for each)
    static string PlainCause(string why)=>string.Join("\n",why.Split('\n').Select(PlainLine).Distinct());
    static string PlainLine(string why)=>why.LastIndexOf(": ",StringComparison.Ordinal) is var at and >0&&OpenSmash.Launcher.UiLocale.Text(why[(at+2)..]) is var said&&said!=why[(at+2)..]?why[..(at+2)]+said:new[]{"urlopen","timed out","getaddrinfo","Connection","SSL"}.Any(sign=>why.Contains(sign,StringComparison.OrdinalIgnoreCase))?"Check your internet connection, then try again.":why;
    async Task ModCommand(string command,string[]? names=null,bool refresh=true)
    {
        if(Surface.ModsRunning)throw new InvalidOperationException("Close the mod manager before changing mods here.");
        if(Surface.OperationRunning)throw new InvalidOperationException("Wait for the current mod operation to finish.");
        Surface.SetOperationLabel(command switch {"fetch"=>"Downloading plugins","install"=>"Installing mods","add"=>"Adding mod","update"=>"Updating mods","remove"=>"Removing mods","build"=>"Updating plugins","refresh"=>"Refreshing plugins","apply"=>"Preparing mods","vanilla"=>"Preparing vanilla","switch"=>"Switching mods",_=>"Updating mods"});
        _modMutationVersion++;
        Surface.OperationRunning=true;Surface.InvalidateVisual();
        bool pluginJob=command is "enable" or "disable" or "refresh" or "build";
        if(pluginJob)Surface.PluginBuildActivity(true);
        try
        {
        string result=await Python("os_mods.py",new[]{command}.Concat(names??[]).ToArray(),line=>{if(line.StartsWith("LOG "))Dispatcher.UIThread.Post(()=>{if(command=="fetch")Surface.PluginActivity(true,line[4..]);if(pluginJob&&Surface.OperationRunning)Surface.PluginBuildActivity(true,line[4..]);});});
        string? line=result.Split('\n').LastOrDefault(l=>l.StartsWith("RESULT "));
        if(line==null)throw new InvalidOperationException(result);
        using var document=JsonDocument.Parse(line[7..]);if(!document.RootElement.GetProperty("ok").GetBoolean())throw new InvalidOperationException(result);
        if(command=="enable"&&names!=null)new ModChanges(RequireProject()).Remember(names);
        if(command is "install" or "add" or "update"&&document.RootElement.TryGetProperty("names",out var added))
            new ModChanges(RequireProject()).Remember(added.EnumerateArray().Select(n=>n.GetString()!).Where(n=>n!=null));
        if(refresh)await RefreshMods();
        if(command is "enable" or "install" or "add" or "update")_dismissedPluginState=PluginPromptState();
        }
        catch when(command is "add" or "install" or "update" or "remove" or "enable" or "disable")
        {   // (part of it may be done: the list shows what is there now)
            try{await RefreshMods();}catch(Exception e) when(e is IOException or InvalidOperationException or JsonException){}
            throw;
        }
        finally{if(pluginJob)Surface.PluginBuildActivity(false);Surface.OperationRunning=false;Surface.InvalidateVisual();}
    }
}
