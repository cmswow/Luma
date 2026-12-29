#if TEST
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal sealed partial class Studio
{
    bool testingSurface=true;
    string LogFile=>Path.Combine(Root,"test.log");
    void Log(string s)=>File.AppendAllText(LogFile, DateTime.Now.ToString("HH:mm:ss.fff")+" "+s+"\n");
    void TraceTest(string type,JsonElement x,bool wall) {
        if(type=="error") { Log(x.ToString());if(!wall && current==null)BeginInvoke((Action)Close); }
        else Log((wall?"wall ":"editor ")+type);
    }
    async Task<string> JS(string s,WebView2 v=null)=>await (v??editor).CoreWebView2.ExecuteScriptAsync(s);
    async Task Shot(string f,WebView2 v=null){
        using var fs=File.Create(Path.Combine(Root,f+".png"));
        await (v??editor).CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,fs).WaitAsync(TimeSpan.FromSeconds(6));
    }
    void ShowTestScreen(){
        screen.Bounds=new Rectangle(15,25,1920,1080);
        screen.Show();Post(new{type="applied",active=true});
        WindowState=FormWindowState.Minimized;
    }
    [DllImport("user32.dll")]static extern nint FindWindowExW(nint h,nint after,string className,string title);
    [DllImport("user32.dll")]static extern bool PostMessageW(nint h,int m,nint w,nint l);
    async Task TestBrush(){
        string loc=await JS("(()=>{const r=$('view').getBoundingClientRect();return [Math.round(r.left+r.width*.4),Math.round(r.top+r.height*.8),devicePixelRatio]})()");
        var data=JsonSerializer.Deserialize<double[]>(loc);
        int a=(int)(data[0]*data[2]),b=(int)(data[1]*data[2]);
        var h=FindWindowExW(editor.Handle,0,null,null);
        while(h!=0){var child=FindWindowExW(h,0,null,null);if(child==0)break;h=child;}
        Log("BRUSH "+h+" xy "+a+" "+b);
        PostMessageW(h,0x200,0,a+(b<<16));
        PostMessageW(h,0x201,1,a+(b<<16));
        for(int i=0;i<9;i++) {PostMessageW(h,0x200,1,a+i*6+(b<<16));await Task.Delay(20);}
        PostMessageW(h,0x202,0,a+48+(b<<16));
        await Task.Delay(200);
        Log("BRUSH INPUT "+await JS("config.strokes.length"));
    }
    async Task Ready(){
        for(int i=0;i<160;i++){
            await Task.Delay(100);
            if(await JS("!!scene&&!busy")== "true")return;
        }
        throw new Exception("scene timed out");
    }
    async Task RunTest(){
      try {
        await Ready();await Task.Delay(600);
        const string info="[scene.name,busy,engine.width,engine.height,engine.gl.getError(),config.strokes.length,playing,t,config.sky,engine.canvas.width,engine.canvas.height]";
        Log("INIT "+await JS(info));
        if(args.Contains("launcher")){
            await dock.CheckLaunchers(Log);Log("DONE");return;
        }
        if(args.Contains("bake")){await BakeStation();Log("DONE");return;}
        if(args.Contains("quality")){await TestQuality();Log("DONE");return;}
        if(args.Contains("tasks")){
            await dock.CheckTasks(Log);
            Log("THEME "+await JS("[$('clock').dataset.theme,$('stationPlayer').hidden,document.body.scrollWidth,innerWidth]"));
            Size=MinimumSize;await Task.Delay(350);
            Log("NARROW "+await JS("[document.querySelector('header').scrollWidth,innerWidth,$('apply').getBoundingClientRect().right]"));
            await Shot("narrow");Log("DONE");return;
        }
        if(args.Contains("recover")){await TestRecover();Log("DONE");return;}
        if(args.Contains("boards")){await TestBoards();Log("DONE");return;}
        if(args.Contains("session")){await TestSession();Log("DONE");return;}
        if(args.Contains("widgets")){
            await TestWidgets();return;
        }
        if(args.Contains("dock")){
            await JS("config=defaults();update();render();send('apply',{config})");
            for(int i=0;i<90&&(screen==null||!screen.Visible);i++)await Task.Delay(100);
            for(int i=0;i<60&&editor!=null;i++)await Task.Delay(100);
            Log("LOW "+await JS(info,display));
            Log("PARKED "+(editor==null&&parked!=null));
            await Shot("wall15",display);
            using(var d=new DesktopDock(Icon,()=>Log("RESTORE"),()=>Log("TOGGLE"),()=>Log("PAUSE"),s=>Log(s))){
                d.Sync(true,15);
                await Task.Delay(350);
                d.Sync(false,15);
            }
            RemoveDisplay();
            WindowState=FormWindowState.Normal;Show();WakeEditor();
            await Task.Delay(1400);
            Log("WARM "+await JS("[hidden,engine.cold,config.fps,engine.gl.getError(),engine.canvas.width]"));
            await Shot("restored");
            Log("DONE");
            return;
        }
        if(args.Contains("manual")){
          LoadScene(args.Last());await Ready();await Task.Delay(370);
          Log("FALLBACK "+await JS("[scene.manual,editing,scene.name,engine.gl.getError()]"));
          Log("DONE");return;
        }
        if(args.Contains("perf")){
            await JS("config=defaults();config.fps=24;send('apply',{config})");
            for(int i=0;i<70&&(screen==null||!screen.Visible);i++)await Task.Delay(100);
            await Task.Delay(1300);
            if(display==null)throw new Exception("no display");
            Log("SURFACE "+await JS(info,display));
            await Shot("wall",display);
            foreach(var p in env.GetProcessInfos())Log("PID "+p.ProcessId+" "+p.Kind);
            Log("PID "+Environment.ProcessId+" Luma");
            await JS("window.framesLuma=0;const renderFrame=engine.draw.bind(engine);engine.draw=(...args)=>{framesLuma++;renderFrame(...args)}",display);
            foreach(int fps in new[]{24,15,0}){
              if(fps==0)Send(display,new{type="idle",paused=true});else await JS("config.fps="+fps+";render();loop()",display);
              await Task.Delay(1000);
              await JS("framesLuma=0",display);Log("MODE "+fps+" "+await JS(info,display));
              await Task.Delay(10700);
              Log("END "+await JS(info,display)+" frames "+await JS("framesLuma",display));
            }
            RemoveDisplay();RestoreEditor();await Task.Delay(1850);
            Log("RESTORED "+await JS("[hidden,scene.name,t,engine.gl.getError()]"));
            Log("DONE");
            return;
        }
        await JS("localStorage.clear();config=defaults();engine.rebuild([]);update();render()");
        await Task.Delay(550);
        await Shot("editor");
        if(args.Contains("quick"))return;
        if(args.Contains("poses")){
          await JS("playing=false;config.fps=30;config.whale=100;full(true);loop()");
          ClientSize=new Size(2240,1260);
          await Task.Delay(420);
          foreach(int sec in new[]{0,5,12,18,21}){
            await JS($"t={sec};render()");
            await Task.Delay(160);
            await Shot("pose"+sec);
          }
          Log("POSES "+await JS(info));return;
        }
        if(args.Contains("migrate")){
          using var json=JsonDocument.Parse(await JS("config.sky=67; config"));
          var saved=Path.Combine(Root,"coast.luma");
          SaveTo(current,json.RootElement,saved);
          var old=Path.Combine(Root,"old-"+Guid.NewGuid().ToString("N")+".luma");
          using(var archive=System.IO.Compression.ZipFile.Open(old,System.IO.Compression.ZipArchiveMode.Create)){
            using var ms=archive.CreateEntry("scene.json").Open();
            JsonSerializer.Serialize(ms,new{version=1,sample=true,config=new{sky=73}});
          }
          LoadScene(old);await Ready();Log("LEGACY "+await JS(info));
          LoadScene(saved);await Ready();Log("NEW "+await JS(info));
          await JS("config.sky=61;cache();send('legacy')");
          await Ready(); Log("RELOAD LEGACY "+await JS(info));
          await JS("send('sample')");await Ready(); Log("RELOAD C "+await JS(info));
          LoadScene(Path.Combine(Assets,"coast.png"));await Ready(); Log("RAW C "+await JS(info));
          LoadScene(Path.Combine(Assets,"bay.png"));await Ready(); Log("RAW LEGACY "+await JS(info));
          await JS("send('legacy');send('sample')");await Ready();await Task.Delay(400);
          Log("LAST "+await JS(info));await JS("localStorage.clear()");return;
        }
        await JS("$('play').click();$('sky').value=87;$('sky').dispatchEvent(new Event('input'));");
        string pause=await JS("t");
        await Task.Delay(360);
        Log("PAUSE "+(pause==await JS("t"))+" "+await JS(info));
        await JS("$('edit').click();$('layers').children[1].click()");
        await Task.Delay(330);
        await Shot("mask");
        await TestBrush();
        await JS("if(!config.strokes.length){let box=$('view').getBoundingClientRect();stroke={channel:1,erase:false,r:.025,points:[]};shiftPoint({clientX:box.left+box.width*.4,clientY:box.top+box.height*.8});finishStroke();}");
        Log("EDIT "+await JS("engine.maps[0].some((n,i)=>n!==engine.base[0][i])"));
        await JS("$('undo').click()");
        Log("UNDO "+await JS("!engine.maps[0].some((n,i)=>n!==engine.base[0][i])"));
        await JS("$('done').click();$('play').click();$('expand').click()");
        await Task.Delay(660);await Shot("large");
        await JS("$('collapse').click();localStorage.clear()");
        var alt=args.Last();
        LoadScene(alt);await Ready();
        await Task.Delay(470);
        Log("IMPORT "+await JS(info));await Shot("other");
        await JS("$('sky').value=73;$('sky').dispatchEvent(new Event('input'));$('edit').click()");
        await Task.Delay(380);await TestBrush();
        await JS("$('done').click()");
        var dest=Path.Combine(Root,"roundtrip.luma");
        using var settings=JsonDocument.Parse(await JS("config"));
        SaveTo(current,settings.RootElement,dest);
        LoadScene(null);await Ready();LoadScene(dest);await Ready();
        Log("ROUNDTRIP "+await JS(info));
        File.WriteAllText(Path.Combine(Root,"bad.png"),"bad");
        LoadScene(Path.Combine(Root,"bad.png"));await Ready();
        Log("ERROR RECOVERY "+await JS(info));
        LoadScene(alt.Replace("03-After-Rain","02-Blossom-Shrine"));
        await Task.Delay(200);LoadScene(null);await Ready();await Task.Delay(900);
        Log("CANCEL "+await JS(info));
        Size=MinimumSize;
        await Task.Delay(560);
        Log("MIN "+await JS("[innerWidth,innerHeight,document.querySelector('.scroll').clientHeight,document.querySelector('.scroll').scrollHeight]"));
        await Shot("minimum");
        await JS("localStorage.clear()");
        Log("DONE");
      }catch(Exception e){Log("EXCEPTION "+e.ToString());}
      finally{Close();}
    }
}
#endif
