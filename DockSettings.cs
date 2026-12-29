using System.Text.Json;
using System.Drawing.Drawing2D;

internal sealed partial class DesktopDock
{
    static readonly int[] accents=[0xffc577,0x1466a6,0x75e5c1,0xf4acff];
    static readonly string[] titles=["하늘고래역","아침 유리","차콜","오로라"];
    sealed record Settings(App[] Pins,int Theme=0,int Accent=0xffc577,int Size=100,int Opacity=88,
        App[] SidePins=null,bool SideEnabled=true,bool SideAutoHide=true,string[] Order=null,bool AboveApps=false);
    static int Contrast(int rgb)=>(((rgb>>16)*299+((rgb>>8)&255)*587+(rgb&255)*114)>145000)?0x131527:0xffffff;
    readonly string prefFile;
    Designer designer;
    Settings prefs;
    Settings DefaultSettings()=>new(Enumerable.Range(0,10).Select(BuiltIn).ToArray());
    App[] NormalizePins(App[] source,bool vertical){
        if(source==null)return vertical?null:[];
        var result=new List<App>();
        foreach(var a in source){
            if(a==null)continue;
            if(a.Slot is >=0 and <10){
                if(!vertical||a.Slot>=2)result.Add(BuiltIn(a.Slot));
            }else if(a.Launchable&&a.Slot==-1&&a.Label is {Length:>0 and <260}){
                string file=IsLocalExe(a.FilePath)?StableExe(a.FilePath):null;
                bool package=IsPackage(a.Package),shortcut=!package&&IsShell(a.Shell);
                string key=package?"app:"+a.Package.ToUpperInvariant():shortcut?ShellKey(a.Shell):"exe:"+file.ToUpperInvariant();
                result.Add(new(key,a.Label,-1,file,package?a.Package:null,shortcut?a.Shell:null));
            }
        }
        return result.DistinctBy(a=>a.Key).ToArray();
    }
    static string ReadShared(string path){
        for(int i=0;;i++){
            try{return File.ReadAllText(path);}
            catch(IOException) when(i<4&&File.Exists(path)){Thread.Sleep(60);}
        }
    }
    Settings ReadSettings(){
        if(!File.Exists(prefFile))return DefaultSettings();
        try{
            if(new FileInfo(prefFile).Length<=1024*1024){
                var set=JsonSerializer.Deserialize<Settings>(ReadShared(prefFile));
                if(set?.Pins!=null){
                    return set with{Theme=Math.Clamp(set.Theme,0,3),Pins=NormalizePins(set.Pins,false),SidePins=NormalizePins(set.SidePins,true),
                        Order=CleanOrder(set.Order),Size=Math.Clamp(set.Size,75,125),Opacity=Math.Clamp(set.Opacity,45,100),Accent=set.Accent&0xffffff};
                }
            }
        }catch{}
        // The next change overwrites this file, so keep the pins it may still hold.
        try{File.Copy(prefFile,Path.ChangeExtension(prefFile,".bad.json"),true);}catch{}
        return DefaultSettings();
    }
    public Action RefreshDockOptions {get;set;}
    bool Commit(Settings next){
        string temp=prefFile+".tmp";
        try{
            var bytes=JsonSerializer.SerializeToUtf8Bytes(next);
            if(bytes.Length>1024*1024)throw new IOException("Dock settings too large");
            File.WriteAllBytes(temp,bytes);
            File.Move(temp,prefFile,true);
        }catch{
            try{File.Delete(temp);}catch{}
            MessageBox.Show("독 설정을 저장할 수 없어요. 폴더의 쓰기 권한을 확인해 주세요.","Luma");
            return false;
        }
        prefs=next;
        work=Rectangle.Empty;dirty=true;nextScan=0;
        Sync(showing,fps);
        RefreshDockOptions?.Invoke();
        themeChanged?.Invoke(prefs.Theme,prefs.Accent);
        return true;
    }
    void TogglePin(App a){
        if(designer!=null){designer.Activate();return;}
        if(!a.Launchable)return;
        var pins=prefs.Pins.ToList();
        if(pins.RemoveAll(p=>p.Key==a.Key)==0)pins.Add(a);
        Commit(prefs with{Pins=OrderedPins(prefs.Order,pins)});
    }
    public void Customize(){
        if(disposed)return;
        if(designer!=null){designer.Activate();return;}
        Scan();SyncIcons(prefs.Pins.Concat(running));
        designer=new Designer(this);
        designer.FormClosed+=(_,_)=>{designer=null;nextScan=0;};
        designer.Show();designer.Activate();
    }
    sealed class Preview:IDisposable{
        readonly StationArt art=new();
        readonly StationMedia song=new(()=>{},_=>{});
        readonly Bitmap backdrop=new(1640,424);
        public Preview(){
            using var g=Graphics.FromImage(backdrop);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.Clear(C(0x42466e));
            using var coast=Image.FromFile(Path.Combine(AppContext.BaseDirectory,"Web","coast.png"));
            int strip=coast.Width*backdrop.Height/backdrop.Width;
            g.DrawImage(coast,new Rectangle(Point.Empty,backdrop.Size),new Rectangle(0,(int)(coast.Height*.24),coast.Width,strip),GraphicsUnit.Pixel);
            using var tint=new LinearGradientBrush(new Rectangle(Point.Empty,backdrop.Size),C(0x151935,48),C(0x171831,122),90f);
            g.FillRectangle(tint,0,0,backdrop.Width,backdrop.Height);
        }
        public void Render(DesktopDock d,Graphics g,Settings set,int width,int height){
            var state=g.Save();
            g.ScaleTransform(width/820f,height/212f);
            g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.DrawImage(backdrop,0,0,820,212);
            art.Theme=set.Theme;art.Accent=set.Accent;
            using var sign=art.Music(song,2);
            using var sky=art.Weather(2,0,new(0,18,1,true,DateTimeOffset.UnixEpoch),"",false);
            g.DrawImage(sky,35,50,249,59);
            g.DrawImage(sign,483,-19,318,160);
            App[] pins=set.Pins;
            int n=Math.Min(12,pins.Length);
            if(n>0){
                int units=Units(n,-1);
                float z=Math.Min(758f/units,.87f*set.Size/100f);
                g.TranslateTransform(410-units*z/2,166-40*z);g.ScaleTransform(z,z);
                d.PaintBase(g,units,false,-1,set);
                for(int i=0;i<n;i++)d.PaintItem(g,pins[i],48+65*i,0,false,set,i==2?2:i==1?1:0,i==2);
            }
            g.Restore(state);
        }
        public void Dispose(){song.Dispose();art.Dispose();backdrop.Dispose();}
    }
}
