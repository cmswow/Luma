using System.IO.Pipes;
using System.Runtime.InteropServices;

// Opening Luma again brings the running editor forward, with a file if one was given.
internal sealed partial class Studio
{
#if TEST
    const string CallName="LumaWallpaperTest02.open.";
#else
    const string CallName="LumaWallpaperStudio01.open.";
#endif
    static string CallPipe=>CallName+System.Diagnostics.Process.GetCurrentProcess().SessionId;
    readonly CancellationTokenSource calls=new();
    string openNext;
    bool summoned;
    [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(int process);
    static bool CanOpen(string path){
        try{
            return path!=null&&Path.GetExtension(path).ToLowerInvariant() is ".luma" or ".png" or ".jpg" or ".jpeg" or ".bmp"&&File.Exists(path);
        }catch(Exception e) when(e is ArgumentException or IOException){return false;}
    }
    internal static bool CallRunning(string[] args){
        try{
            using var pipe=new NamedPipeClientStream(".",CallPipe,PipeDirection.Out,PipeOptions.CurrentUserOnly);
            pipe.Connect(2500);
            AllowSetForegroundWindow(-1);
            var file=args.FirstOrDefault(CanOpen);
            using var writer=new StreamWriter(pipe);
            writer.Write(file==null?"":Path.GetFullPath(file));
            return true;
        }catch(Exception e) when(e is IOException or TimeoutException or UnauthorizedAccessException){return false;}
    }
    async void ListenForCalls(){
        while(!calls.IsCancellationRequested){
            try{
                using var pipe=new NamedPipeServerStream(CallPipe,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(calls.Token);
                using var limit=CancellationTokenSource.CreateLinkedTokenSource(calls.Token);
                limit.CancelAfter(2000);
                var text=new char[2048];
                using var reader=new StreamReader(pipe);
                int count=await reader.ReadBlockAsync(text,limit.Token);
                if(!exiting)Summon(new string(text,0,count));
            }catch(OperationCanceledException){}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException){
                try{await Task.Delay(1000,calls.Token);}catch(OperationCanceledException){}
            }
        }
    }
    void Summon(string path){
        if(!CanOpen(path))path=null;
        // Finish the first wallpaper before starting a second renderer for the editor.
        if(launchToDesktop){openNext=path??openNext;summoned=true;return;}
        RestoreEditor();
        if(path==null)return;
        if(editor!=null&&pageReady)LoadScene(path);else openNext=path;
    }

    // Drawing to a display that is switched off only uses power.
    static readonly Guid ConsoleDisplay=new("6fe69556-704a-47a0-8f24-c28d936fda47");
    [StructLayout(LayoutKind.Sequential)]struct PowerSetting{public Guid Setting;public int Length,Value;}
    [DllImport("user32.dll")]static extern nint RegisterPowerSettingNotification(nint window,ref Guid setting,int flags);
    [DllImport("user32.dll")]static extern bool UnregisterPowerSettingNotification(nint handle);
    nint powerNotice;
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        var id=ConsoleDisplay;
        powerNotice=RegisterPowerSettingNotification(Handle,ref id,0);
    }
    protected override void OnHandleDestroyed(EventArgs e){
        if(powerNotice!=0)UnregisterPowerSettingNotification(powerNotice);
        powerNotice=0;
        base.OnHandleDestroyed(e);
    }
    protected override void WndProc(ref Message m){
        // WM_POWERBROADCAST with PBT_POWERSETTINGCHANGE
        if(m.Msg==0x218&&m.WParam==0x8013&&m.LParam!=0){
            var power=Marshal.PtrToStructure<PowerSetting>(m.LParam);
            if(power.Setting==ConsoleDisplay&&power.Length==4&&displayOff!=(power.Value==0)){
                displayOff=power.Value==0;
                BeginInvoke((Action)(()=>{if(!exiting){idleTick=0;lastPause??=false;TickHost();if(widgetsReady)AnimateSign();}}));
            }
        }
        base.WndProc(ref m);
    }
}
