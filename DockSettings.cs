using System.Text.Json;
using System.Drawing.Drawing2D;

internal sealed partial class DesktopDock
{
    static readonly int[] accents=[0xffc577,0x1466a6,0x75e5c1,0xf4acff];
    static readonly string[] titles=["하늘고래역","아침 유리","차콜","오로라"];
    sealed record Settings(App[] Pins,int Theme=0,int Accent=0xffc577,int Size=100,int Opacity=88);
    static int Contrast(int rgb)=>(((rgb>>16)*299+((rgb>>8)&255)*587+(rgb&255)*114)>145000)?0x131527:0xffffff;
    readonly string prefFile;
    Designer designer;
    Settings prefs;
    Settings DefaultSettings()=>new(Enumerable.Range(0,10).Select(BuiltIn).ToArray());
    Settings ReadSettings(){
        try{
            if(File.Exists(prefFile)&&new FileInfo(prefFile).Length<=1024*1024){
                var set=JsonSerializer.Deserialize<Settings>(File.ReadAllText(prefFile));
                if(set?.Pins!=null&&set.Theme is >=0 and <=3){
                    List<App> pins=new();
                    foreach(var a in set.Pins){
                        if(a==null)continue;
                        if(a.Slot is >=0 and <10)pins.Add(BuiltIn(a.Slot));
                        else if(a.Launchable&&a.Label is {Length:>0 and <260}){
                            string key=IsPackage(a.Package)?"app:"+a.Package.ToUpperInvariant():"exe:"+a.FilePath.ToUpperInvariant();
                            pins.Add(new(key,a.Label,-1,a.FilePath,a.Package));
                        }
                    }
                    return set with{Pins=pins.DistinctBy(a=>a.Key).ToArray(),Size=Math.Clamp(set.Size,75,125),Opacity=Math.Clamp(set.Opacity,45,100),Accent=set.Accent&0xffffff};
                }
            }
        }catch{}
        return DefaultSettings();
    }
    bool Commit(Settings next){
        string temp=prefFile+".tmp";
        try{
            File.WriteAllText(temp,JsonSerializer.Serialize(next));
            File.Move(temp,prefFile,true);
        }catch{
            try{File.Delete(temp);}catch{}
            MessageBox.Show("독 설정을 저장할 수 없어요. 폴더의 쓰기 권한을 확인해 주세요.","Luma");
            return false;
        }
        prefs=next;
        work=Rectangle.Empty;dirty=true;nextScan=0;
        Sync(showing,fps);
        themeChanged?.Invoke(prefs.Theme,prefs.Accent);
        return true;
    }
    void TogglePin(App a){
        if(designer!=null){designer.Activate();return;}
        if(!a.Launchable)return;
        var pins=prefs.Pins.ToList();
        if(pins.RemoveAll(p=>p.Key==a.Key)==0)pins.Add(a);
        Commit(prefs with{Pins=pins.ToArray()});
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
