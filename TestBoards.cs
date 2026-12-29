#if TEST
using System.Drawing.Imaging;
internal sealed partial class Studio
{
    // Compose the wallpaper with its panels the way the desktop shows them.
    async Task TestBoards(){
        LoadScene(null,Pier());
        for(int i=0;i<100&&!(current?.key=="pier-v1"&&pending==null);i++)await Task.Delay(100);
        await Ready();
        Log("SCENE "+await JS("[scene.key,config.clock,engine.sample,engine.gl.getError(),$('whaleRow').hidden,$('widgets').disabled,$('kind').hidden]"));
        for(int i=0;i<80&&weatherTask!=null;i++)await Task.Delay(100);
        songs.ResetDemo();
        await JS("full(true)");
        ClientSize=new Size(1600,900);
        await Task.Delay(700);await Shot("boards-editor");
        // The panels of the preview must be where the desktop puts them.
        string page=await JS("(()=>{const a=$('art').getBoundingClientRect();return ['skyWeather','stationPlayer'].flatMap(x=>{const r=$(x).getBoundingClientRect();return [(r.left-a.left)/a.width,(r.top-a.top)/a.height,r.width/a.width]})})()");
        var shown=System.Text.Json.JsonSerializer.Deserialize<double[]>(page);
        var full=new Rectangle(0,0,1920,1080);
        for(int i=0;i<2;i++){
            var spot=StationOverlay.Spot(i==1,full,true,true,out _);
            Need(Math.Abs(shown[i*3]-spot.X/1920d)<.003&&Math.Abs(shown[i*3+1]-spot.Y/1080d)<.004&&Math.Abs(shown[i*3+2]-spot.Width/1920d)<.003,"PREVIEW POSITION "+i+" "+page);
        }
        Log("PREVIEW POSITION True");
        await JS("full(false);config=defaults();config.fps=24;send('apply',{config})");
        for(int i=0;i<100&&(screen==null||!screen.Visible||applying);i++)await Task.Delay(100);
        foreach(var (name,w,h) in new[]{("16x9",1920,1080),("16x10",1680,1050),("21x9",2100,900),("3x2",1500,1000)}){
            screen.Size=new Size(w,h);await Task.Delay(500);
            for(int theme=0;theme<(name=="16x9"?4:1);theme++){
                art.Theme=theme;art.Accent=new[]{0xffc577,0x3f8fd9,0x7ee0c0,0xd9a7ff}[theme];PushTheme();
                await Task.Delay(300);
                string file="boards-"+name+(theme>0?"-theme"+theme:"");
                await Shot(file,display);
                string path=Path.Combine(Root,file+".png");
                using var wall=new Bitmap(new MemoryStream(File.ReadAllBytes(path)));
                using(var g=Graphics.FromImage(wall))
                    for(int i=0;i<2;i++){
                        var spot=StationOverlay.Spot(i==1,new(0,0,w,h),true,true,out float z);
                        using var panel=i==1?art.Music(songs,z,board:true):art.Weather(z,opts.City,reading,weatherStatus,false);
                        g.DrawImage(panel,spot);
                    }
                wall.Save(path,ImageFormat.Png);
            }
        }
        art.Theme=0;art.Accent=0xffc577;PushTheme();
        // Saving, reopening and starting on the desktop must keep this scene.
        string project=Path.Combine(Root,"pier.luma");
        SaveTo(Pier(),System.Text.Json.JsonSerializer.SerializeToElement(new{sky=41,clock=true}),project);
        Need(Analyze(project,(_,_)=>{},default).key=="pier-v1"&&Analyze(Path.Combine(Assets,"pier.png"),(_,_)=>{},default).key=="pier-v1","PROJECT");
        RememberDesktop(true);Need(ResumeScene().key=="pier-v1","RESUME");
        RememberDesktop(false);Need(ResumeScene().key=="coast-v2","RESUME DEFAULT");
        Log("SAVED True");
        for(int i=0;i<20;i++){await Task.Delay(100);}
        await JS("window.framesLuma=0;const renderFrame=engine.draw.bind(engine);engine.draw=(...a)=>{framesLuma++;renderFrame(...a)}",display);
        await Task.Delay(5000);
        Log("FPS "+await JS("framesLuma/5",display));
        RemoveDisplay();
    }
}
#endif
