#if TEST
using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
internal sealed partial class Studio
{
    // Attach to the real desktop, then break one thing at a time.
    async Task TestRecover(){
        async Task<bool> Until(Func<bool> ready,int tenths=150){
            for(int i=0;i<tenths;i++){if(ready())return true;await Task.Delay(100);}
            return ready();
        }
        async Task<bool> Shows(WebView2 v,string name){
            for(int i=0;i<120;i++){
                try{if(v!=null&&!v.IsDisposed&&await JS("!!scene&&!busy&&scene.name==="+System.Text.Json.JsonSerializer.Serialize(name),v)=="true")return true;}
                catch(Exception e) when(e is InvalidOperationException or System.Runtime.InteropServices.COMException){}
                await Task.Delay(100);
            }
            return false;
        }
        bool Attached()=>host?.Alive==true&&!applying&&lost==null;
        void Crash(WebView2 v)=>_=v.CoreWebView2.CallDevToolsProtocolMethodAsync("Page.crash","{}");
        testingSurface=false;
        string sample=Coast().name;
        await JS("config=defaults();update();render();send('apply',{config})");
        Log("ATTACH "+await Until(Attached));
        Log("PARK "+await Until(()=>editor==null&&parked!=null));
        ToggleFrozen();await Task.Delay(500);
        Log("PAUSED CLOCK "+(await JS("hidden&&clockLive",display)==(covered?"false":"true"))+" covered="+covered);

        // Another window may cover the desktop here, so also check the visible case directly.
        Send(display,new{type="idle",paused=true,clock=true});await Task.Delay(200);
        Log("CLOCK RUNS "+await JS("$('hours').textContent='';refreshClock();hidden&&$('hours').textContent.length===5",display));
        Send(display,new{type="idle",paused=true,clock=false});await Task.Delay(200);
        Log("CLOCK STOPS "+await JS("$('hours').textContent='';refreshClock();hidden&&$('hours').textContent===''",display));
        lastPause=null;

        var before=screen;
        host.Dispose();
        Log("LOST SHELL "+(await Until(()=>Attached()&&screen!=before)&&await Shows(display,sample))+
            " quiet="+(editor==null&&WindowState==FormWindowState.Minimized)+" paused="+frozen);
        ToggleFrozen();

        // The display switches off and on again.
        async Task Power(int value){
            var note=new PowerSetting{Setting=ConsoleDisplay,Length=4,Value=value};
            var memory=System.Runtime.InteropServices.Marshal.AllocHGlobal(20);
            try{
                System.Runtime.InteropServices.Marshal.StructureToPtr(note,memory,false);
                var message=Message.Create(Handle,0x218,0x8013,memory);WndProc(ref message);
            }finally{System.Runtime.InteropServices.Marshal.FreeHGlobal(memory);}
            await Task.Delay(900);
        }
        await Power(0);string off=await JS("hidden",display);
        await Power(1);
        Log("DISPLAY OFF "+(powerNotice!=0&&off=="true"&&await JS("hidden",display)==(covered?"true":"false")));

        // Luma was opened again, first alone and then with a picture.
        async Task Reopen(params string[] list){
            using var second=Process.Start(new ProcessStartInfo(Application.ExecutablePath,list){UseShellExecute=false});
            await second.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));
        }
        await Reopen();
        Log("REOPEN "+(await Until(()=>editor!=null&&pageReady)&&await Shows(editor,sample)&&WindowState!=FormWindowState.Minimized));
        await Reopen(Path.Combine(Root,"recover.png"));
        Log("REOPEN WITH PHOTO "+(await Shows(editor,"recover")&&Attached()));
        LoadScene(null);await Shows(editor,sample);
        WindowState=FormWindowState.Minimized;
        Log("PARK AGAIN "+await Until(()=>editor==null&&parked!=null));

        before=screen;Crash(display);
        Log("WALL RENDERER "+(await Until(()=>Attached()&&screen!=before)&&await Shows(display,sample))+" quiet="+(editor==null));

        before=screen;
        foreach(var info in env.GetProcessInfos())if(info.Kind==CoreWebView2ProcessKind.Gpu)using(var p=Process.GetProcessById(info.ProcessId))p.Kill();
        await Task.Delay(4000);
        Log("GPU PROCESS "+(Attached()&&screen==before&&await Shows(display,sample)&&await JS("engine.gl.isContextLost()",display)=="false"));

        RestoreEditor();
        Log("EDITOR "+(await Until(()=>editor!=null&&pageReady)&&await Shows(editor,sample)));
        // Real key events: Tab to a button and press Space, then press it with a mouse-style focus.
        async Task Key(string key,int code,int modifiers=0){
            foreach(var type in new[]{"rawKeyDown","char","keyUp"}){
                if(type=="char"&&key!=" ")continue;
                await editor.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent",System.Text.Json.JsonSerializer.Serialize(
                    new{type,key,code=key==" "?"Space":key,windowsVirtualKeyCode=code,modifiers,text=type=="char"?key:""}));
            }
            await Task.Delay(120);
        }
        await editor.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled","{\"enabled\":true}");
        await JS("window.was=playing;$('edit').focus()");
        await Key("Tab",9);await Key("Tab",9,8);
        string focused=await JS("document.activeElement.id+' '+document.activeElement.matches(':focus-visible')");
        await Key(" ",32);
        Log("SPACE ON BUTTON "+await JS("editing&&playing===was")+" "+focused);
        await JS("mode(false);document.activeElement.blur()");
        await Key(" ",32);
        Log("SPACE PLAYBACK "+await JS("!editing&&playing!==was"));
        await JS("if(playing!==was)$('play').click()");
        LoadScene(Path.Combine(Root,"recover.png"));
        Log("PHOTO "+await Shows(editor,"recover"));
        await JS("config.sky=33;cache()");
        before=screen;Crash(editor);
        await Until(()=>!pageReady,30);
        Log("EDITOR RENDERER "+(await Shows(editor,"recover")&&await JS("config.sky")=="33")+" wall="+(screen==before&&Attached()));

        await JS("(()=>{const x=engine.gl.getExtension('WEBGL_lose_context');x.loseContext();setTimeout(()=>x.restoreContext(),400)})()");
        await Task.Delay(1500);
        Log("EDITOR CONTEXT "+await Shows(editor,"recover")+" stop="+await JS("!$('stop').hidden"));
        await JS("(()=>{const x=engine.gl.getExtension('WEBGL_lose_context');x.loseContext();setTimeout(()=>x.restoreContext(),400)})()",display);
        await Task.Delay(1500);
        Log("WALL CONTEXT "+(await Shows(display,sample)&&screen==before&&Attached()));

        await Task.Delay(1200);var old=editor;
        using(var p=Process.GetProcessById((int)editor.CoreWebView2.BrowserProcessId))p.Kill();
        bool back=await Until(()=>editor!=null&&editor!=old&&pageReady)&&await Shows(editor,"recover");
        Log("BROWSER editor="+back+" wall="+(await Until(()=>Attached()&&screen!=before)&&await Shows(display,sample)));

        WindowState=FormWindowState.Minimized;
        await Until(()=>editor==null);
        RemoveDisplay();Toast("알림 전달 확인");
        await Until(()=>editor!=null&&pageReady);await Task.Delay(300);
        Log("QUEUED NOTICE "+await JS("document.body.innerText.includes('알림 전달 확인')"));
        Log("REMOVED "+(screen==null&&host==null&&tray==null&&lost==null));
    }
}
#endif
