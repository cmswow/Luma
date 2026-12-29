using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
#if TEST
        const string mutexName=@"Local\LumaWallpaperTest02";
#else
        const string mutexName=@"Local\LumaWallpaperStudio01";
#endif
        using var mutex = new Mutex(true, mutexName, out bool first);
        if (!first) {
            if(!Studio.CallRunning(args))MessageBox.Show("Luma가 이미 실행 중이에요. 작업 표시줄에서 열어 주세요.", "Luma");
            return;
        }
        try { Application.Run(new Studio(args)); }
        catch (Exception e) { MessageBox.Show("Luma를 시작하지 못했어요.\n" + e.Message, "Luma"); }
    }
}

internal sealed partial class Studio : Form
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int cb);
    const string Origin = "https://studio.luma.invalid/";
    static readonly string Root = AppContext.BaseDirectory;
    static readonly string Assets = Path.Combine(Root,"Web");
    static readonly string Models = Path.Combine(Root,"Models");
    readonly string data, temp;
    readonly string[] args;
    WebView2 editor;
    CoreWebView2Environment env;
    readonly System.Windows.Forms.Timer watch = new() { Interval=120 };
    readonly SemaphoreSlim worker = new(1);
    CancellationTokenSource task;
    long revision;
    bool exiting, applying, frozen;
    bool launchToDesktop;
    protected override bool ShowWithoutActivation=>launchToDesktop;
    int idleTick;
    Form screen;
    WebView2 display;
    WallpaperHost host;
    NotifyIcon tray;
    ToolStripMenuItem freeze;
    Point lastMouse = new(int.MinValue, int.MinValue);
    bool? lastPause, lastHidden;
    string note;
    bool pageReady;
    record Scene(string key,string name,string src,string map,bool sample,JsonElement? project,bool manual=false);
    Scene current, pending;
    static Scene Bay(JsonElement? settings=null) => new("bay-v1","하늘고래역 · 이전","bay.png","map.png",true,settings);
    static Scene Coast(JsonElement? settings=null) => new("coast-v2","하늘고래역 · C","coast.png","coast.map.png",true,settings);
    static Scene Pier(JsonElement? settings=null) => new("pier-v1","달빛 바다역","pier.png","pier.map.png",true,settings);
    // Scenes painted with a place for the clock, weather and music sign.
    static bool HasStation(Scene s)=>s?.key is "coast-v2" or "pier-v1";
    // This one has boards in the picture, so the panels sit inside them.
    static bool HasBoards(Scene s)=>s?.key=="pier-v1";
    string StageFile(string key) => Path.Combine(temp,key+".png");
    string EntryFile(Scene s) => s.sample ? Path.Combine(Assets,s.src) : StageFile(s.key);
    static WebView2 CreateView() => new(){Dock=DockStyle.Fill, DefaultBackgroundColor=Color.FromArgb(20,20,27),AllowExternalDrop=false};

    public Studio(string[] a)
    {
        args=a;
        data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumaMotion");
#if TEST
        data=Path.Combine(Root,"TestData");
#endif
        launchToDesktop=args.Contains("--desktop")||(args.Length==0&&File.Exists(ResumeFile));
        if(launchToDesktop)WindowState=FormWindowState.Minimized;
        temp=Path.Combine(data,"Session");
        Directory.CreateDirectory(temp);
        dockEnabled=!File.Exists(Path.Combine(data,"hide-dock"));
        foreach (string f in Directory.EnumerateFiles(temp,"*.png"))
            if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f),@"^[A-F0-9]{64}(\.(?:map|manual))?\.png(\.people\.png)?$")) TryDelete(f);
        Text="Luma   •   움직이는 배경화면";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition=FormStartPosition.CenterScreen;
        BackColor=Color.FromArgb(20,20,27);
        AutoScaleMode=AutoScaleMode.None;
        var a0=Screen.PrimaryScreen.WorkingArea;
        var z=DeviceDpi/96.0;
        MinimumSize=new Size(Math.Min(a0.Width,(int)(940*z)),Math.Min(a0.Height,(int)(635*z)));
        Size=new Size(Math.Min(a0.Width,(int)(1376*z)),Math.Min(a0.Height,(int)(842*z)));
        if(!launchToDesktop)Controls.Add(editor=CreateView());
        watch.Tick+=(_,_)=>TickHost();
        SizeChanged+=(_,_)=>{if(WindowState!=FormWindowState.Minimized&&editor==null&&!exiting)WakeEditor();};
        Microsoft.Win32.SystemEvents.SessionSwitch+=SessionChanged;
        Shown+=async (_,_)=>{
            ListenForCalls();
            int dark=1;
            DwmSetWindowAttribute(Handle,20,ref dark,4);
            int color=0x1D1717;
            DwmSetWindowAttribute(Handle,35,ref color,4);
            try {
                env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(data,"WebView"));
                if (exiting) return;
                if(launchToDesktop){
                    // Load saved settings from the wallpaper WebView. A hidden editor
                    // would otherwise decode both source layers and start a second GPU context.
                    InitWidgets();EnsureDock();
                    current=parked=ResumeScene();
                    resume=JsonSerializer.SerializeToElement(new{playing=true,t=0,large=false});
                    Apply(null);
                }else await Initialize(editor,false);
                watch.Start();
            } catch(Exception err) { MessageBox.Show("WebView2를 시작할 수 없어요. Edge WebView2 런타임을 확인해 주세요.\n"+err.Message,"Luma"); Close(); }
        };
        FormClosing+=(_,_)=>{
            exiting=true;calls.Cancel();
            Microsoft.Win32.SystemEvents.SessionSwitch-=SessionChanged;
            task?.Cancel();
            watch.Stop();
            RemoveDisplay();
            DisposeWidgets();
            editor?.Dispose();
            foreach(string f in Directory.EnumerateFiles(temp,"*.png"))
                if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f),@"^[A-F0-9]{64}(\.(?:map|manual))?\.png(\.people\.png)?$")) TryDelete(f);
        };
    }
    static void TryDelete(string path) { try { File.Delete(path); } catch {} }

    async Task Initialize(WebView2 view,bool wall)
    {
        env??=await CoreWebView2Environment.CreateAsync(null,Path.Combine(data,"WebView"));
        var used=env;
        await view.EnsureCoreWebView2Async(used);
        if (exiting||view.IsDisposed) return;
        var v=view.CoreWebView2;
        if(wall)try{v.MemoryUsageTargetLevel=CoreWebView2MemoryUsageTargetLevel.Low;}
        catch(Exception err) when(err is NotImplementedException or InvalidOperationException or COMException){}
        v.Settings.AreDefaultContextMenusEnabled=false;
        v.Settings.AreDevToolsEnabled=false;
        v.Settings.AreBrowserAcceleratorKeysEnabled=false;
        v.Settings.IsStatusBarEnabled=false;
        v.Settings.IsZoomControlEnabled=false;
        v.Settings.IsPinchZoomEnabled=false;
        v.Settings.AreHostObjectsAllowed=false;
        v.SetVirtualHostNameToFolderMapping("studio.luma.invalid",Assets,CoreWebView2HostResourceAccessKind.DenyCors);
        v.SetVirtualHostNameToFolderMapping("media.luma.invalid",temp,CoreWebView2HostResourceAccessKind.Allow);
        v.NewWindowRequested+=(_,e)=>e.Handled=true;
        v.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
        v.DownloadStarting+=(_,e)=>e.Cancel=true;
        string url=Origin+(wall?"wall.html?v=7&wall":"index.html?v=7");
        v.NavigationStarting+=(_,e)=>e.Cancel=e.Uri!=url;
        v.WebMessageReceived+=(_,e)=>{
            if(exiting || e.Source!=url || (wall?view!=display:view!=editor)) return;
            try { using var doc=JsonDocument.Parse(e.WebMessageAsJson); HandleEvent(doc.RootElement.Clone(),wall); }
            catch(Exception){ if(!wall) Toast("요청을 처리하지 못했어요."); }
        };
        v.ProcessFailed+=(_,e)=>{
            var kind=e.ProcessFailedKind;
            // WebView2 restarts its GPU and utility processes on its own.
            if(exiting||kind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited or
                CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive))return;
            BeginInvoke((Action)(()=>{
                if(exiting)return;
                bool gone=kind==CoreWebView2ProcessFailedKind.BrowserProcessExited;
                if(gone&&env==used)env=null;
                if(wall){if(display==view)LoseDisplay("배경 창이 멈춰 원래 바탕화면으로 돌아왔어요.");}
                else if(view!=editor)return;
                else if(gone)RebuildEditor();
                else if(kind==CoreWebView2ProcessFailedKind.RenderProcessExited){pageReady=false;v.Reload();}
            }));
        };
        v.Navigate(url);
    }
    static void Send(WebView2 v,object msg)
    {
        if(v==null||v.IsDisposed||v.CoreWebView2==null) return;
        try { v.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(msg)); }
        catch (InvalidOperationException) {}
    }
    void Post(object msg)=>Send(editor,msg);
    // A parked or loading editor cannot show a message yet. Keep the last one for it.
    void Toast(string text){
        if(editor==null||!pageReady)note=text;
        else Post(new{type="toast",text});
    }
    void HandleEvent(JsonElement x,bool wall)
    {
        string type=x.GetProperty("type").GetString();
#if TEST
        TraceTest(type,x,wall);
#endif
        if(wall){
            switch(type) {
                case "ready": lastPause=null;lastMouse=new(int.MinValue,int.MinValue);PushTheme();Send(display,new{type="scene",scene=wallScene,id=0,direct=!wallScene.project.HasValue}); break;
                case "drawn":
                    if(launchToDesktop&&applying&&x.TryGetProperty("config",out var loaded)){
                        fps=loaded.GetProperty("fps").GetInt32();
                        wallScene=wallScene with{project=loaded};
                        if(parked!=null){
                            parked=current=wallScene;
                            resume=x.GetProperty("resume");
                        }
                        launchToDesktop=false;
                    }
                    FinishAttach();break;
                case "error": FailDisplay("새 배경을 그리지 못했어요. 그래픽 가속을 확인해 주세요."); break;
            }
            return;
        }
        switch(type) {
            case "ready":
                InitWidgets();EnsureDock();PushTheme();PushWidgets();
                pageReady=true;
                if(note!=null){Toast(note);note=null;}
                Post(new{type="dock",active=dockEnabled});
                KeepScene();
                if(ReopenPreview()){
                    if(openNext!=null)LoadScene(openNext);
                    openNext=null;break;
                }
                LoadScene(openNext??args.FirstOrDefault(CanOpen));
                openNext=null;
                lastHidden=null;
#if TEST
                _=RunTest();
#endif
                break;
            case "dock": ToggleDock();break;
            case "customize": EnsureDock();dock.Customize();break;
            case "widget": WidgetAction(x);break;
            case "park": ParkPreview(x);break;
            case "open":
                using(var dialog=new OpenFileDialog { Title="사진 또는 Luma 프로젝트 열기",Filter="이미지 및 프로젝트|*.jpg;*.jpeg;*.png;*.bmp;*.luma|이미지|*.jpg;*.jpeg;*.png;*.bmp|Luma 프로젝트|*.luma", CheckFileExists=true, RestoreDirectory=true })
                    if(dialog.ShowDialog(this)==DialogResult.OK) LoadScene(dialog.FileName);
                break;
            case "sample": LoadScene(null); break;
            case "legacy": LoadScene(null,Bay()); break;
            case "pier": LoadScene(null,Pier()); break;
            case "cancel": task?.Cancel(); pending=null; Post(new{type="end",id=++revision}); break;
            case "drawn":
                if(x.GetProperty("id").GetInt64()==revision && pending!=null) {
                    current=pending;pending=null;
                    PushWidgets();
                    if(screen!=null) Toast("기존 배경이 유지돼요. 적용을 누르면 바뀌어요.");
                }
                break;
            case "error": pending=null; if(launchToDesktop){launchToDesktop=false;RestoreEditor();}
                Toast("이미지를 표시하지 못했어요. WebGL 2 그래픽 가속을 확인해 주세요."); break;
            case "save": if(current!=null) Save(x.GetProperty("config")); break;
            case "apply": if(current!=null && !applying) Apply(x.GetProperty("config")); break;
            case "stop": RememberDesktop(false);RemoveDisplay(); break;
        }
    }
    static byte[] ReadLimited(Stream s,long count)
    {
        if(count<1 || count>64*1024*1024) throw new InvalidDataException("64MB 이하의 이미지를 선택해 주세요.");
        byte[] b=new byte[(int)count];
        s.ReadExactly(b);
        return b;
    }
    static void Normalize(byte[] b,string path)
    {
        using var ms=new MemoryStream(b,false);
        using var src=Image.FromStream(ms,false,false);
        if(src.RawFormat.Guid!=ImageFormat.Png.Guid && src.RawFormat.Guid!=ImageFormat.Jpeg.Guid && src.RawFormat.Guid!=ImageFormat.Bmp.Guid)
            throw new InvalidDataException("PNG, JPG, BMP 파일을 선택해 주세요.");
        if(src.Width<64||src.Height<64||(long)src.Width*src.Height>48000000||Math.Max(src.Width,src.Height)>16000)
            throw new InvalidDataException("가로·세로 64px 이상, 4,800만 화소 이하 이미지를 선택해 주세요.");
        if(src.PropertyIdList.Contains(274)) {
            RotateFlipType[] r=[0,0,RotateFlipType.RotateNoneFlipX,RotateFlipType.Rotate180FlipNone,RotateFlipType.Rotate180FlipX,RotateFlipType.Rotate90FlipX,RotateFlipType.Rotate90FlipNone,RotateFlipType.Rotate270FlipX,RotateFlipType.Rotate270FlipNone];
            int o=src.GetPropertyItem(274)?.Value?[0]??1;
            if(o>1&&o<9) src.RotateFlip(r[o]);
        }
        double f=Math.Min(1.0,3840.0/Math.Max(src.Width,src.Height));
        using var dst=new Bitmap((int)Math.Round(src.Width*f),(int)Math.Round(src.Height*f),PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(dst)) {
            g.Clear(Color.FromArgb(22,22,30));
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(src,new Rectangle(0,0,dst.Width,dst.Height),0,0,src.Width,src.Height,GraphicsUnit.Pixel);
        }
        dst.Save(path,ImageFormat.Png);
    }
    Scene Analyze(string path,Action<int,string> progress,CancellationToken cancel)
    {
        if(path==null) return Coast();
        using var file=File.OpenRead(path);
        string name=Path.GetFileNameWithoutExtension(path);
        JsonElement? project=null;
        byte[] raw;
        if(Path.GetExtension(path).Equals(".luma",StringComparison.OrdinalIgnoreCase)){
            if(file.Length>68*1024*1024) throw new InvalidDataException("프로젝트가 너무 커요.");
            using var z=new ZipArchive(file,ZipArchiveMode.Read);
            var meta=z.GetEntry("scene.json");
            if(meta==null||meta.Length>2*1024*1024) throw new InvalidDataException("유효한 Luma 프로젝트가 아니에요.");
            using var metaStream=meta.Open();
            using var doc=JsonDocument.Parse(ReadLimited(metaStream,meta.Length));
            var root=doc.RootElement;
            if(root.GetProperty("version").GetInt32()!=1) throw new InvalidDataException("지원하지 않는 프로젝트 버전이에요.");
            project=root.GetProperty("config").Clone();
            if(root.GetProperty("sample").GetBoolean()) {
                var sampleId=root.TryGetProperty("sampleId",out var id)?id.GetString():"bay-v1";
                return sampleId switch {
                    "coast-v2"=>Coast(project), "bay-v1"=>Bay(project), "pier-v1"=>Pier(project),
                    _=>throw new InvalidDataException("이 버전에서 지원하지 않는 예제예요.")
                };
            }
            var img=z.GetEntry("image.png")??throw new InvalidDataException("프로젝트에 이미지가 없어요.");
            using var stream=img.Open();
            raw=ReadLimited(stream,img.Length);
        } else raw=ReadLimited(file,file.Length);
        string key=Convert.ToHexString(SHA256.HashData(raw));
        foreach(var builtin in new[]{Coast(project),Bay(project),Pier(project)}) {
            var candidate=new FileInfo(EntryFile(builtin));
            if(!candidate.Exists||candidate.Length!=raw.Length)continue;
            using var stream=candidate.OpenRead();
            if(key==Convert.ToHexString(SHA256.HashData(stream)))return builtin;
        }
        string staged=StageFile(key),map=Path.Combine(temp,key+".map.png");
        cancel.ThrowIfCancellationRequested();
        if(!File.Exists(staged)) {
            progress(3,"이미지를 준비하고 있어요");
            try { Normalize(raw,staged); } catch { TryDelete(staged); throw; }
        }
        cancel.ThrowIfCancellationRequested();
        bool manual=false;
        if(!File.Exists(map) || !File.Exists(map+".people.png")) {
            try { Analysis.Run(staged,map,Models,progress,cancel); }
            catch(Exception e) when(e is FileNotFoundException or Microsoft.ML.OnnxRuntime.OnnxRuntimeException or TypeInitializationException or DllNotFoundException){
                cancel.ThrowIfCancellationRequested();
                using var image=new Bitmap(staged);
                double f=Math.Min(1,768d/Math.Max(image.Width,image.Height));
                using var blank=new Bitmap(Math.Max(1,(int)(image.Width*f)),Math.Max(1,(int)(image.Height*f)));
                using(var g=Graphics.FromImage(blank))g.Clear(Color.FromArgb(100,0,0,0));
                map=Path.Combine(temp,key+".manual.png");
                blank.Save(map,ImageFormat.Png);
                blank.Save(map+".people.png",ImageFormat.Png);
                manual=true;
            }
        }
        const string uri="https://media.luma.invalid/";
        return new(key,name,uri+key+".png",uri+Path.GetFileName(map),false,project,manual);
    }
    async void LoadScene(string path,Scene example=null)
    {
        task?.Cancel();
        var cts=task=new();
        long id=++revision;
        pending=null;
        Post(new{type="start",id});
        var progress=new Progress<(int p,string text)>(r=>{
            if(!exiting && id==revision && !cts.IsCancellationRequested) Post(new{type="progress",id,r.p,r.text});
        });
        try {
            await worker.WaitAsync(cts.Token);
            Scene result;
            try { result=await Task.Run(()=>example??Analyze(path,(i,s)=>((IProgress<(int,string)>)progress).Report((i,s)),cts.Token),cts.Token); }
            finally { worker.Release(); }
            if(exiting || id!=revision||cts.IsCancellationRequested) return;
            pending=result;
            Post(new{type="scene",id,scene=result});
        } catch(OperationCanceledException) {}
        catch(Exception e){
            if(!exiting && id==revision){
                Post(new{type="end",id});
                Toast(e is InvalidDataException && e.Message.Any(c=>c>0xAC00) ? e.Message : "파일을 열 수 없어요. 이미지와 Models 폴더를 확인해 주세요.");
#if TEST
                Log(e.ToString());
#endif
            }
        }
        finally { if(task==cts) task=null;cts.Dispose(); }
    }
    void Save(JsonElement config)
    {
        using var dlg=new SaveFileDialog{Title="Luma 프로젝트 저장",Filter="Luma 프로젝트|*.luma",FileName=current.name+".luma",DefaultExt="luma",AddExtension=true,RestoreDirectory=true};
        if(dlg.ShowDialog(this)!=DialogResult.OK) return;
        string path=dlg.FileName;
        if(!path.EndsWith(".luma",StringComparison.OrdinalIgnoreCase)) { Toast("프로젝트 확장자는 .luma여야 해요.");return; }
        try { SaveTo(current,config,path); Toast("프로젝트를 저장했어요."); }
        catch { Toast("저장하지 못했어요. 폴더 권한과 디스크 공간을 확인해 주세요."); }
    }
    void SaveTo(Scene scene,JsonElement config,string dest)
    {
        string stage=dest+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var z=ZipFile.Open(stage,ZipArchiveMode.Create)){
                var meta=z.CreateEntry("scene.json");
                using(var s=meta.Open()) JsonSerializer.Serialize(s,new{version=1,scene.sample,sampleId=scene.sample?scene.key:null,config});
                if(!scene.sample) z.CreateEntryFromFile(EntryFile(scene),"image.png",CompressionLevel.NoCompression);
            }
            File.Move(stage,dest,true);
        } finally { TryDelete(stage); }
    }
}
