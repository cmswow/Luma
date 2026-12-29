using System.Runtime.InteropServices;

internal sealed partial class DesktopDock
{
    sealed class IconJob {
        public Bitmap Image;
        public Entry Source;
        public int Plate;
    }
    readonly Dictionary<string,IconJob> pictures=new();
    readonly Dictionary<string,App> wantedIcons=new();
    readonly Dictionary<string,Entry> iconSources=new();
    static readonly SemaphoreSlim iconWorkers=new(3);
    [DllImport("user32.dll")]static extern nint SendMessageTimeoutW(nint h,int msg,nint w,nint l,int flags,int ms,out nint result);
    [DllImport("user32.dll")]static extern nint GetClassLongPtrW(nint h,int index);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint PrivateExtractIconsW(string file,int index,int width,int height,out nint icon,out uint id,uint n,uint flags);
    [DllImport("user32.dll")]static extern bool DestroyIcon(nint icon);
    static Bitmap Large(string file){
        if(!IsLocalExe(file))return null;
        nint icon=0;
        try{
            if(PrivateExtractIconsW(file,0,64,64,out icon,out _,1,0)!=1||icon==0)return null;
            using var wrapped=Icon.FromHandle(icon);
            return wrapped.ToBitmap();
        }catch{return null;}
        finally{if(icon!=0)DestroyIcon(icon);}
    }
    [ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellImage{[PreserveSig]int GetImage(Size size,int flags,out nint bitmap);}
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string name,nint context,ref Guid id,[MarshalAs(UnmanagedType.Interface)]out IShellImage item);
    [StructLayout(LayoutKind.Sequential)]
    struct DibSection{
        public int Type,Width,Height,Stride;public ushort Planes,Depth;public nint Bits;
        public int Size,HeaderWidth,HeaderHeight;public ushort HeaderPlanes,HeaderDepth;
        public int Compression,ImageSize,X,Y,Used,Important,Red,Green,Blue;public nint Section;public int Offset;
    }
    [DllImport("gdi32.dll",EntryPoint="GetObjectW")]static extern int GetDib(nint h,int size,out DibSection dib);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(nint h);
    // The Start menu picture. A web app's program file only has the browser's icon.
    static Bitmap StartIcon(string id){
        if(!IsShell(id))return null;
        var type=typeof(IShellImage).GUID;
        IShellImage item=null;nint handle=0;
        try{
            if(SHCreateItemFromParsingName(@"shell:AppsFolder\"+id,0,ref type,out item)!=0||item==null)return null;
            if(item.GetImage(new(64,64),4,out handle)!=0||GetDib(handle,Marshal.SizeOf<DibSection>(),out var dib)==0||
                dib.Bits==0||dib.Depth!=32||dib.Width is <=0 or >256||dib.Height is <=0 or >256)return null;
            using var view=new Bitmap(dib.Width,dib.Height,dib.Stride,System.Drawing.Imaging.PixelFormat.Format32bppPArgb,dib.Bits);
            var copy=new Bitmap(view);
            if(dib.HeaderHeight>0)copy.RotateFlip(RotateFlipType.RotateNoneFlipY);
            return copy;
        }catch{return null;}
        finally{if(handle!=0)DeleteObject(handle);if(item!=null)Marshal.ReleaseComObject(item);}
    }
    static int Plate(Bitmap b){
        if(b==null)return 0;
        long luma=0,pixels=0;
        for(int y=0;y<b.Height;y+=2)for(int x=0;x<b.Width;x+=2){
            var c=b.GetPixel(x,y);
            if(c.A<110)continue;
            luma+=(c.R*3+c.G*6+c.B)/10;pixels++;
        }
        return pixels==0?0:luma/pixels<62?1:luma/pixels>212?-1:0;
    }
    static Bitmap Extract(App app,Entry source){
        if(source!=null&&Valid(source)){
            foreach(int type in new[]{1,2,0,-14,-34}){
                nint icon=0;
                if(type<0)icon=GetClassLongPtrW(source.Handle,type);
                else if(SendMessageTimeoutW(source.Handle,0x7f,type,144,3,30,out icon)==0)continue;
                if(icon!=0)try{
                    using var borrowed=Icon.FromHandle(icon);
                    return (borrowed.Width<32?Large(app.FilePath):null)??borrowed.ToBitmap();
                }catch{}
            }
        }
        var start=StartIcon(app.Shell??app.Package);
        if(start!=null)return start;
        if(IsLocalExe(app.FilePath)){
            var high=Large(app.FilePath);
            if(high!=null)return high;
            try{using var icon=Icon.ExtractAssociatedIcon(app.FilePath);return icon?.ToBitmap();}catch{}
        }
        return null;
    }
    async void FetchIcon(App a,IconJob job){
        Bitmap image=null;
        try{
            await iconWorkers.WaitAsync();
            try{if(!disposed)image=await Task.Run(()=>Extract(a,job.Source));}
            finally{iconWorkers.Release();}
        }catch{}
        if(disposed||!pictures.TryGetValue(a.Key,out var live)||live!=job){image?.Dispose();return;}
        job.Image?.Dispose();job.Image=image;job.Plate=Plate(image);
        dirty=true;
        designer?.Invalidate(true);
        launcher?.RefreshIcons();
    }
    void SyncIcons(IEnumerable<App> items){
        wantedIcons.Clear();iconSources.Clear();
        foreach(var a in items.Concat(SideIcons).Concat(launcher?.VisibleIcons??Array.Empty<App>()))if(a.Slot<0&&a.Key!="more")wantedIcons.TryAdd(a.Key,a);
        foreach(var pair in pictures){
            if(wantedIcons.ContainsKey(pair.Key))continue;
            pair.Value.Image?.Dispose();pictures.Remove(pair.Key);
        }
        // Keep the original source while it exists, regardless of z-order.
        foreach(var w in windows){
            string key=w.App.Key;
            if(!wantedIcons.ContainsKey(key))continue;
            if(pictures.TryGetValue(key,out var current)&&current.Source==w)iconSources[key]=w;
            else iconSources.TryAdd(key,w);
        }
        foreach(var a in wantedIcons.Values){
            var source=iconSources.GetValueOrDefault(a.Key);
            if(pictures.TryGetValue(a.Key,out var old)){
                if(old.Source==source)continue;
                old.Image?.Dispose();
            }
            var job=pictures[a.Key]=new IconJob{Source=source};
            FetchIcon(a,job);
        }
    }
    void DrawProgram(Graphics g,App app,bool light){
        if(pictures.TryGetValue(app.Key,out var job)&&job.Image!=null){
            if(!light&&job.Plate==1)Box(g,-3,-3,38,38,10,0xf9faff,0xd9dcef);
            if(light&&job.Plate==-1)Box(g,-3,-3,38,38,10,0x344561,0x202238);
            g.DrawImage(job.Image,new RectangleF(-1,-1,34,34));return;
        }
        Box(g,0,0,32,32,8,0x796fd9,0x355190);
        DrawLabel(g,app.Label[..1].ToUpperInvariant(),16,16,17,0xffffff);
    }
    static void DrawLabel(Graphics g,string label,float x,float y,float size,int rgb){
        using var font=new Font("Segoe UI",size,FontStyle.Bold,GraphicsUnit.Pixel);
        using var ink=new SolidBrush(C(rgb));
        using var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
        g.DrawString(label,font,ink,x,y,format);
    }
}
