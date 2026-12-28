#if TEST
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
internal sealed partial class Studio
{
    async Task TestQuality(){
        await JS("config=defaults();config.fps=15;update();send('apply',{config});");
        for(int i=0;i<140&&(screen==null||!screen.Visible);i++)await Task.Delay(100);
        await Task.Delay(1850);
        if(display==null||!screen.Visible)throw new Exception("wall missing");
        Log("QUALITY "+await JS("[config.fps,engine.canvas.width,engine.canvas.height,engine.mesh(true).length,engine.mesh(true).tail,engine.gl.getError()]",display));
        await JS("playing=false;loop()",display);
        for(int i=0;i<6;i++){
            string result=await JS("""
             (()=>{
               const time=TIME;
               engine.draw(config,time,Math.sin(time),Math.cos(time),-2);
               const gl=engine.gl,w=gl.drawingBufferWidth,h=gl.drawingBufferHeight;
               const rgba=new Uint8Array(w*h*4);
               gl.readPixels(0,0,w,h,gl.RGBA,gl.UNSIGNED_BYTE,rgba);
               let a=0,b=0,n=0;
               for(const byte of rgba){a=(Math.imul(a,16777619)^byte)>>>0; b=(Math.imul(b,65599)+byte)>>>0;n+=byte;}
               return [time,a,b,n,gl.getError()];
             })()
            """.Replace("TIME",(i*4).ToString()),display);
            Log("FRAME "+result);
        }
        await JS("window.times=[];const original=engine.draw.bind(engine);engine.draw=(...p)=>{times.push(performance.now());original(...p)};playing=true;loop();",display);
        await Task.Delay(8400);
        Log("FPS "+await JS("[(times.length-1)*1000/(times.at(-1)-times[0]),times.length,engine.gl.getError()]",display));
        Send(display,new{type="idle",paused=true});
        await Task.Delay(200);
        string before=await JS("times.length",display);
        await Task.Delay(1250);
        Log("STOP "+(before==await JS("times.length",display)));
        Send(display,new{type="idle",paused=false});
        await Task.Delay(500);
        Log("RESUME "+(before!=await JS("times.length",display)));
        Log("PARK "+(editor==null&&parked!=null));
    }
}
#endif
