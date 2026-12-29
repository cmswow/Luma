using Microsoft.Win32.SafeHandles;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

// Custom launch targets come only from explicit user pins.
// Window titles are read on demand for the local switcher, never persisted.
internal sealed partial class DesktopDock : IDisposable
{
    readonly Action edit, toggle, pause;
    readonly Action<string> notice;
    readonly Icon icon;
    readonly string[] names={"시작","작업 전환","파일 탐색기","Microsoft Edge","Outlook","사진","미디어 플레이어","Discord","터미널","Windows 설정","네트워크 설정","소리 설정","Luma 편집기","숨겨진 아이콘 표시","독 편집 및 테마","시계"};
    readonly string[] classes={"","","explorer","msedge","olk","photos","microsoft.media.player","discord","windowsterminal","systemsettings"};
    readonly string[] targets={"","","explorer.exe","MSEdge","Microsoft.OutlookForWindows_8wekyb3d8bbwe!Microsoft.OutlookforWindows","Microsoft.Windows.Photos_8wekyb3d8bbwe!App","Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic","com.squirrel.Discord.Discord","Microsoft.WindowsTerminal_8wekyb3d8bbwe!App","ms-settings:","ms-settings:network-status","ms-settings:sound","","","","ms-clock:"};
    // Shell is a Start menu entry whose shortcut has its own arguments, such as an
    // installed web app. Store only its ID. Windows resolves the arguments.
    sealed record App(string Key,string Label,int Slot=-1,string FilePath=null,string Package=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]string Shell=null){
        [System.Text.Json.Serialization.JsonIgnore]
        public bool Launchable=>Slot>=0||IsLocalExe(FilePath)||IsPackage(Package)||IsShell(Shell);
    }
    sealed record Entry(nint Handle,int Pid,App App);
    readonly List<Entry> windows=new();
    readonly Dictionary<(nint,int),(int Pid,Identity Owner)> frames=new();
    // Only retain processes represented in the latest scan. A signalled process
    // handle invalidates the identity even if Windows recycles both PID and HWND.
    sealed record Identity(SafeProcessHandle Handle,App App,bool FrameHost){
        public bool Alive=>WaitForSingleObject(Handle,0)==0x102; // WAIT_TIMEOUT
    }
    readonly Dictionary<int,Identity> identities=new();
    readonly HashSet<int> activePids=new();
    readonly HashSet<string> seen=new();
    readonly StringBuilder windowClass=new(96);
    nint shell;
    EnumProc inspectWindow;
    readonly Dictionary<string,int> counts=new();
    readonly List<App> running=new();
    string foreground;
    nint lastFront;
    App BuiltIn(int i)=>new("pin:"+i,names[i],i);
    static bool IsLocalExe(string file)=>file is {Length:>4}&&char.IsAsciiLetter(file[0])&&file[1]==':'&&
        file[2]=='\\'&&file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&file.IndexOfAny(['"','\r','\n'])<0;
    static bool IsPackage(string id)=>id is {Length:>4 and <180}&&id.Contains('!')&&id.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '_' or '!' or '-');
    static bool IsShell(string id)=>id is {Length:>0 and <=260}&&!id.Contains("..")&&
        id.IndexOfAny(['"','/',':','*','?','<','>','|'])<0&&!id.Any(char.IsControl);
    static string ShellKey(string id)=>"lnk:"+id.ToUpperInvariant();
    // Some installers keep each version in its own folder next to a stable launcher:
    // Slack\app-4.1\slack.exe and Slack\slack.exe are the same app.
    static string StableExe(string path){
        if(!IsLocalExe(path))return path;
        string folder=Path.GetDirectoryName(path),version=Path.GetFileName(folder);
        if(version is not {Length:>4}||!version.StartsWith("app-",StringComparison.OrdinalIgnoreCase)||!char.IsAsciiDigit(version[4]))return path;
        string launcher=Path.Combine(Path.GetDirectoryName(folder)??"",Path.GetFileName(path));
        return IsLocalExe(launcher)&&File.Exists(launcher)?launcher:path;
    }
    App Identify(string path,string name,string package,int pid,nint h){
        string proc=name.ToLowerInvariant();
        int slot=proc switch{"outlook"=>4,"microsoft.photos"=>5,"wmplayer"=>6,_=>Array.IndexOf(classes,proc)};
        if(slot>=2)return BuiltIn(slot);
        if(proc=="applicationframehost")return FrameApp(h);
        if(proc=="brave")name="Brave";
        if(IsPackage(package))return new("app:"+package.ToUpperInvariant(),name,-1,path,package);
        path=StableExe(path);
        if(IsLocalExe(path))return new("exe:"+path.ToUpperInvariant(),name,-1,path);
        return new("pid:"+pid,name);
    }
    App FrameApp(nint h){
        int n=Title(h) switch{"설정" or "Settings"=>9,"사진" or "Photos"=>5,"Media Player" or "미디어 플레이어"=>6,_=>-1};
        return n>=2?BuiltIn(n):new App("frame:"+h,"Windows 앱");
    }
    ContextMenuStrip popup;
    [DllImport("user32.dll")]static extern nint GetWindow(nint h,int cmd);
    [DllImport("user32.dll")]static extern int GetWindowThreadProcessId(nint h,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern nint FindWindowExW(nint parent,nint after,string kind,string caption);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")]static extern bool IsIconic(nint h);
    [DllImport("user32.dll")]static extern bool ShowWindowAsync(nint h,int mode);
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")]static extern int GetWindowLongW(nint h,int index);
    [DllImport("user32.dll")]static extern int GetWindowTextLengthW(nint h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowTextW(nint h,StringBuilder s,int len);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(nint h,int attr,out int value,int size);

    delegate bool EnumProc(nint h,nint param);
    [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc callback,nint param);
    [DllImport("user32.dll")]static extern nint GetLastActivePopup(nint h);
    [DllImport("user32.dll")]static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]static extern nint GetAncestor(nint h,int mode);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern nint GetPropW(nint h,string key);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassNameW(nint h,StringBuilder s,int len);
    [DllImport("kernel32.dll")]static extern SafeProcessHandle OpenProcess(int access,bool inherit,int pid);
    [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(SafeProcessHandle p,uint timeout);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool QueryFullProcessImageNameW(SafeProcessHandle p,int flags,StringBuilder name,ref int len);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int GetApplicationUserModelId(SafeProcessHandle p,ref int len,StringBuilder id);
    static string Title(nint h){
        var s=new StringBuilder(100);GetWindowTextW(h,s,s.Capacity);
        return s.ToString().ReplaceLineEndings(" ").Replace("\t"," ");
    }
    static bool Valid(Entry e){
        GetWindowThreadProcessId(e.Handle,out int pid);
        return pid==e.Pid&&IsWindowVisible(e.Handle)&&
            (DwmGetWindowAttribute(e.Handle,14,out int cloaked,4)!=0||cloaked==0);
    }
    void ClearIdentities(){
        foreach(var id in identities.Values)id.Handle.Dispose();
        identities.Clear();frames.Clear();activePids.Clear();
    }
    App Resolve(int pid,nint h){
        activePids.Add(pid);
        if(identities.TryGetValue(pid,out var old)){
            if(old.Alive)return old.FrameHost?FrameApp(h):old.App;
            identities.Remove(pid);
            old.Handle.Dispose();
        }
        const int query=0x1000, synchronize=0x100000;
        var p=OpenProcess(query|synchronize,false,pid);
        bool cache=showing&&!p.IsInvalid;
        if(p.IsInvalid){
            p.Dispose();
            p=OpenProcess(query,false,pid);
        }
        try{
            string path=null,package=null,name=null;
            if(!p.IsInvalid){
                int len=1024;var s=new StringBuilder(len);
                if(QueryFullProcessImageNameW(p,0,s,ref len)){path=s.ToString();name=Path.GetFileNameWithoutExtension(path);}
                len=200;s.Clear();
                int result=GetApplicationUserModelId(p,ref len,s);
                if(result==0)package=s.ToString();
                // Retry transient failures next scan. A normal unpackaged executable
                // returns APPMODEL_ERROR_NO_PACKAGE or APPMODEL_ERROR_NO_APPLICATION.
                else if(result is not (15700 or 15703))cache=false;
            }
            if(string.IsNullOrWhiteSpace(name)){
                cache=false;
                try{using var proc=Process.GetProcessById(pid);name=proc.ProcessName;}catch{name="앱 "+pid;}
            }
            var procName=name.ToLowerInvariant();
            var app=procName is "shellexperiencehost" or "textinputhost" or "startmenuexperiencehost" or "searchhost" or "shellhost" or "lockapp"
                ?null:Identify(path,name,package,pid,h);
            if(cache){
                identities[pid]=new(p,app,procName=="applicationframehost");
                p=null;
            }
            return app;
        }finally{p?.Dispose();}
    }
    void Inspect(nint h){
        if(!IsWindowVisible(h)||h==shell)return;
        int ex=GetWindowLongW(h,-20);
        bool forced=(ex&0x40000)!=0;
        if(!forced&&(GetWindow(h,4)!=0||(ex&0x8000080)!=0))return;
        if((ex&0x80020)==0x80020||GetPropW(h,"ITaskList_Deleted")!=0)return;
        GetWindowThreadProcessId(h,out int pid);
        if(pid==0||(!forced&&GetWindowTextLengthW(h)==0))return;
#if TEST
        if(testHandles.Contains(h)){
            windows.Add(new(h,pid,new App("fixture","Dock fixture")));
            return;
        }
#endif
        if(pid==Environment.ProcessId)return;
        if(DwmGetWindowAttribute(h,14,out int cloaked,4)==0&&cloaked!=0)return;
        var cls=windowClass.Clear();
        GetClassNameW(h,cls,cls.Capacity);
        if(cls.ToString() is "WorkerW" or "Progman" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "SmoothShell" or "XamlExplorerHostIslandWindow")return;
        int appPid=pid;
        nint child=FindWindowExW(h,0,"Windows.UI.Core.CoreWindow",null);
        var key=(h,pid);
        if(child!=0){
            if(GetWindowThreadProcessId(child,out appPid)==0)return;
            frames.Remove(key);
        }else if(frames.TryGetValue(key,out var previous)){
            // A minimized UWP frame may temporarily detach its CoreWindow.
            if(IsIconic(h)&&identities.TryGetValue(previous.Pid,out var owner)&&
                ReferenceEquals(owner,previous.Owner)&&owner.Alive)appPid=previous.Pid;
            else frames.Remove(key);
        }
        var app=Resolve(appPid,h);
        if(app==null)return;
        if(child==0&&shellPins.Count>0&&WindowId(h) is string id&&shellPins.TryGetValue(id,out var web))app=web;
        if(child!=0&&identities.TryGetValue(appPid,out var source))frames[key]=(appPid,source);
        windows.Add(new(h,pid,app));
    }
    void Scan(){
        windows.Clear();counts.Clear();foreground=null;
        activePids.Clear();shell=GetShellWindow();
        lastFront=GetForegroundWindow();
#if TEST
        if(catalogOnly){running.Clear();return;}
#endif
        shellPins.Clear();
        foreach(var pin in prefs.Pins.Concat(prefs.SidePins??[]))if(IsShell(pin.Shell))shellPins.TryAdd(pin.Shell,pin);
        var root=GetAncestor(lastFront,3);
        EnumWindows(inspectWindow??=(h,_)=>{try{Inspect(h);}catch(Exception){/* The process exited during enumeration. */}return true;},0);
        foreach(var w in windows){
            counts[w.App.Key]=Count(w.App)+1;
            if(w.Handle==lastFront||w.Handle==root&&foreground==null)foreground=w.App.Key;
        }
        foreach(var pair in identities){
            if(activePids.Contains(pair.Key))continue;
            pair.Value.Handle.Dispose();
            identities.Remove(pair.Key);
        }
        foreach(var key in frames.Keys)
            if(!showing||!HasWindow(key.Item1,key.Item2))frames.Remove(key);
        // Preserve task order when the z-order changes.
        seen.Clear();
        for(int i=running.Count-1;i>=0;i--){
            if(counts.ContainsKey(running[i].Key))seen.Add(running[i].Key);
            else running.RemoveAt(i);
        }
        foreach(var w in windows)if(seen.Add(w.App.Key))running.Add(w.App);
    }
    // Web app windows share the browser's process but carry their own taskbar ID.
    readonly Dictionary<string,App> shellPins=new(StringComparer.OrdinalIgnoreCase);
    [StructLayout(LayoutKind.Sequential)]struct PropertyKey{public Guid Format;public int Id;}
    [StructLayout(LayoutKind.Explicit,Size=24)]struct PropertyValue{[FieldOffset(0)]public ushort Type;[FieldOffset(8)]public nint Text;}
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore{
        void GetCount(out uint count);
        void GetAt(uint index,out PropertyKey key);
        void GetValue(ref PropertyKey key,out PropertyValue value);
    }
    [DllImport("shell32.dll")]static extern int SHGetPropertyStoreForWindow(nint h,ref Guid id,[MarshalAs(UnmanagedType.Interface)]out IPropertyStore store);
    [DllImport("ole32.dll")]static extern int PropVariantClear(ref PropertyValue value);
    static string WindowId(nint h){
        var id=typeof(IPropertyStore).GUID;
        if(SHGetPropertyStoreForWindow(h,ref id,out var store)!=0||store==null)return null;
        try{
            var key=new PropertyKey{Format=new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),Id=5};
            store.GetValue(ref key,out var value);
            try{return value.Type==31?Marshal.PtrToStringUni(value.Text):null;}
            finally{_=PropVariantClear(ref value);}
        }finally{Marshal.ReleaseComObject(store);}
    }
    bool HasWindow(nint h,int pid){
        foreach(var item in windows)if(item.Handle==h&&item.Pid==pid)return true;
        return false;
    }
    int Count(App app)=>counts.GetValueOrDefault(app.Key);
    bool Pinned(App app){
        foreach(var pin in prefs.Pins)if(pin.Key==app.Key)return true;
        return false;
    }
    void FocusWindow(Entry e,bool allowMinimize=false){
        ActivateEntry(e,allowMinimize?GetForegroundWindow():0);
    }
    void ActivateEntry(Entry e,nint foregroundHandle){
        if(!Valid(e)){notice("이미 닫힌 창이에요.");return;}
        nint h=e.Handle;
        if(h==foregroundHandle&&!IsIconic(h)&&(GetWindowLongW(h,-16)&0x20000)!=0)ShowWindowAsync(h,6);
        else{
            if(IsIconic(h))ShowWindowAsync(h,9);
            var child=GetLastActivePopup(h);
            if(child!=0&&IsWindowVisible(child)&&GetAncestor(child,3)==h)h=child;
            SetForegroundWindow(h);
        }
        nextScan=0;
    }
    static string Escape(string text)=>text.Replace("&","&&");
    void ShowSwitcher(Point pt,App single=null,bool more=false){
        if(popup?.Visible==true)return;
        Scan();popup?.Dispose();
        var menu=popup=new ContextMenuStrip{ShowImageMargin=false,ShowCheckMargin=false,AutoSize=true,Padding=new Padding(4),AccessibleName="작업 전환"};
        if(more){
            foreach(var extra in overflow){
                var a=extra;
                menu.Items.Add(Escape(a.Label)+"   ·   "+(Count(a)>0?Count(a)+"개 창":"고정"),null,(_,_)=>Launch(a));
            }
        }else foreach(var entry in windows.Where(w=>single==null||w.App.Key==single.Key)){
            var title=Title(entry.Handle);
            if(string.IsNullOrWhiteSpace(title))title=entry.App.Label;
            menu.Items.Add((IsIconic(entry.Handle)?"◌  ":"")+Escape(title),null,(_,_)=>FocusWindow(entry));
        }
        if(menu.Items.Count>0)menu.Items.Add(new ToolStripSeparator());
        if(single!=null){
            if(Pinned(single))menu.Items.Add("고정 해제",null,(_,_)=>TogglePin(single));
            else if(single.Launchable)menu.Items.Add("독에 고정",null,(_,_)=>TogglePin(single));
            if(single.Launchable&&single.Slot is not (0 or 1))
                menu.Items.Add(Escape(single.Label)+" 열기",null,(_,_)=>Launch(single,true));
        }
        menu.Items.Add("앱 찾기…",null,(_,_)=>OpenLauncher(pt,null));
        menu.Items.Add("숨겨진 아이콘 표시",null,(_,_)=>OpenOverflow(pt));
        menu.Items.Add("독 편집 및 테마…",null,(_,_)=>Customize());
        menu.Items.Add("Luma 편집기 열기",null,(_,_)=>edit());
        menu.Items.Add("배경 재생 / 일시정지",null,(_,_)=>pause());
        menu.Items.Add("앱 독 숨기기",null,(_,_)=>toggle());
        menu.Show(pt,ToolStripDropDownDirection.AboveRight);
    }
    readonly Dictionary<string,long> launched=new();
    void Launch(App app,bool fresh=false){
        int k=app.Slot;
        try{
            if(app.Key=="more"){ShowSwitcher(Cursor.Position,more:true);return;}
            if(k==0){OpenLauncher(Cursor.Position,null);return;}
            if(k==13){OpenOverflow(Cursor.Position);return;}
            if(k==14){Customize();return;}
            if(k==1){ShowSwitcher(Cursor.Position);return;}
            if(k==12){edit();return;}
            if(k<10&&!fresh){
                Scan();
                var open=windows.Where(e=>e.App.Key==app.Key).ToArray();
                if(open.Length>1){ShowSwitcher(Cursor.Position,app);return;}
                if(open.Length==1){FocusWindow(open[0],true);return;}
                if(!Pinned(app))return;
            }
            if(!app.Launchable||Environment.TickCount64-launched.GetValueOrDefault(app.Key,-2000)<750)return;
            if(k==7&&!File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Discord","Update.exe"))){
                notice("이 PC에서 Discord를 찾지 못했어요.");return;
            }
            if(k>=9)Process.Start(new ProcessStartInfo(targets[k]){UseShellExecute=true})?.Dispose();
            else if(k<0&&IsShell(app.Shell))
                Process.Start(new ProcessStartInfo(@"shell:AppsFolder\"+app.Shell){UseShellExecute=true})?.Dispose();
            else if(k<0&&!IsPackage(app.Package)){
                if(!IsLocalExe(app.FilePath)||!File.Exists(app.FilePath)){notice("앱을 찾지 못했어요. 독 편집에서 다시 추가해 주세요.");return;}
                Process.Start(new ProcessStartInfo(app.FilePath){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(app.FilePath)})?.Dispose();
            }else{
                var shell=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                var p=new ProcessStartInfo(shell){UseShellExecute=true};
                if(k!=2)p.Arguments=@"shell:AppsFolder\"+(k<0?app.Package:targets[k]);
                Process.Start(p)?.Dispose();
            }
            launched[app.Key]=Environment.TickCount64;
            nextScan=Environment.TickCount64+400;
        }catch(Exception){notice(app.Label+"을 열 수 없어요. 설치 상태를 확인해 주세요.");}
    }
    bool openingTray;
    async void OpenOverflow(Point anchor){
        if(openingTray||disposed)return;
        openingTray=true;
        var area=Screen.FromPoint(anchor).WorkingArea;
        int gap=(int)Math.Round(6*Math.Clamp(area.Width/1610f,.7f,1.55f));
        var where=new ShellTrayPopup.Anchor(anchor.X,anchor.Y,gap,area);
        try{
            bool opened=await Task.Run(()=>ShellTrayPopup.TryToggle(where));
            if(!opened&&!disposed)notice("Windows에서 숨겨진 아이콘을 열 수 없어요. 작업 표시줄의 ∧를 확인해 주세요.");
        }catch(Exception){if(!disposed)notice("Windows 알림 영역을 열 수 없어요.");}
        finally{openingTray=false;}
    }
    public void FillMenu(ToolStripMenuItem section){
        for(int i=0;i<names.Length;i++){
            var app=BuiltIn(i);
            section.DropDownItems.Add(names[i],null,(_,_)=>Launch(app));
        }
    }
}
