using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Per-pixel desktop windows. The empty area between the two support rods is
// transparent to both the compositor and mouse input.
internal sealed class StationOverlay:Form
{
    readonly bool music;
    readonly Func<float,int,int,Bitmap> draw;
    readonly Action<int,Point> click;
    readonly Func<int,string> hint;
    readonly ToolTip tip=new(){InitialDelay=450,ReshowDelay=100,ShowAlways=true};
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<Graphics,Bitmap,float> DrawWave {get;init;}
    Bitmap panel,frame;
    Graphics canvas;
    nint dc,buffer,previous;
    float scale=1;
    int hot=-1,press=-1;
    public StationOverlay(bool music,Func<float,int,int,Bitmap> draw,Action<int,Point> click,Func<int,string> hint){
        this.music=music;this.draw=draw;this.click=click;this.hint=hint;
        Text=music?"Luma • 음악 표지판":"Luma • 날씨";
        AccessibleName=Text;
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=false;TabStop=false;
    }
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams{
        get{var p=base.CreateParams;p.ExStyle=(p.ExStyle|0x08080080)&~0x40000;return p;}
    }
    // Positions inside the painted boards, in 1280 x 720 picture units.
    // Web/style.css places the editor preview and the clock with the same numbers.
    static readonly Point MusicBoard=new(876,266),WeatherBoard=new(146,274),WeatherAlone=new(146,200);
    internal static Rectangle Spot(bool music,Rectangle r,bool clock,bool board,out float z){
        float fit=Math.Max(r.Width/1280f,r.Height/720f);
        z=music?Math.Min(fit,r.Width/1024f):Math.Min(r.Width/1280f,r.Height/485f);
        int width=(int)Math.Round((music?StationArt.SignW:StationArt.WeatherW)*z);
        int height=(int)Math.Round((music?StationArt.SignH:StationArt.WeatherH)*z);
        int x=music?(int)Math.Round(r.Width/2f+423*fit-width/2f):(int)(r.Width*.048);
        int y=music?(int)Math.Round(r.Height/2f+45*fit-99*z):(int)(r.Height*.074+(clock?r.Width*.118:0));
        if(board){
            z=fit;
            width=(int)Math.Round((music?StationArt.SignW:StationArt.WeatherW)*z);
            height=(int)Math.Round((music?StationArt.SignH:StationArt.WeatherH)*z);
            var spot=music?MusicBoard:clock?WeatherBoard:WeatherAlone;
            x=(int)Math.Round(r.Width/2f+(spot.X-640)*fit);
            y=(int)Math.Round(r.Height/2f+(spot.Y-360)*fit);
        }
        return new Rectangle(r.Left+Math.Clamp(x,0,Math.Max(0,r.Width-width-5)),r.Top+Math.Clamp(y,0,Math.Max(0,r.Height-height-4)),width,height);
    }
    public void Place(bool visible,Rectangle r,bool clock,bool board=false){
        if(!visible){if(Visible)Hide();return;}
        var box=Spot(music,r,clock,board,out float z);
        if(Visible&&box==Bounds&&WindowState==FormWindowState.Normal&&z==scale)return;
        scale=z;hot=press=-1;
        if(WindowState!=FormWindowState.Normal)WindowState=FormWindowState.Normal;
        Bounds=box;
        if(!Visible)Show();
        SetWindowPos(Handle,1,0,0,0,0,0x13);
        RefreshArt();
    }
    // A top-down DIB lets GDI+ draw premultiplied pixels directly into the
    // bitmap selected into the layered window's source DC.
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapHeader {
        public uint size;
        public int width,height;
        public ushort planes,depth;
        public uint compression,bytes;
        public int xResolution,yResolution;
        public uint used,important;
    }
    bool EnsureFrame(Size size){
        if(frame?.Size==size)return true;
        ReleaseFrame();
        var info=new BitmapHeader{size=(uint)Marshal.SizeOf<BitmapHeader>(),width=size.Width,height=-size.Height,planes=1,depth=32};
        try{
            dc=CreateCompatibleDC(0);
            if(dc==0)return false;
            buffer=CreateDIBSection(dc,ref info,0,out var bits,0,0);
            if(buffer==0||bits==0)return false;
            previous=SelectObject(dc,buffer);
            if(previous==0||previous==-1)return false;
            frame=new Bitmap(size.Width,size.Height,size.Width*4,PixelFormat.Format32bppPArgb,bits);
            canvas=Graphics.FromImage(frame);
            return true;
        }finally{if(canvas==null)ReleaseFrame();}
    }
    void ReleaseFrame(){
        canvas?.Dispose();canvas=null;
        frame?.Dispose();frame=null;
        if(previous!=0&&previous!=-1)SelectObject(dc,previous);
        if(buffer!=0)DeleteObject(buffer);
        if(dc!=0)DeleteDC(dc);
        dc=buffer=previous=0;
    }
    protected override void OnVisibleChanged(EventArgs e){
        if(!Visible){panel?.Dispose();panel=null;ReleaseFrame();}
        base.OnVisibleChanged(e);
    }
    public void RefreshArt(){
        if(IsDisposed||!Visible)return;
        var next=draw(scale,hot,press);
        panel?.Dispose();panel=next;
        if(!EnsureFrame(panel.Size)){Hide();return;}
        canvas.CompositingMode=CompositingMode.SourceCopy;
        canvas.DrawImageUnscaled(panel,0,0);
        canvas.CompositingMode=CompositingMode.SourceOver;
        if(hot>=0)tip.SetToolTip(this,hint(hot));
        RefreshWave();
    }
    public void RefreshWave(){
        if(IsDisposed||!Visible||canvas==null)return;
        DrawWave?.Invoke(canvas,panel,scale);
        canvas.Flush(FlushIntention.Sync);
        Present();
    }
    public void Present(){
        if(IsDisposed||!Visible||frame==null)return;
        Point pt=Location,from=Point.Empty;Size sz=frame.Size;
        int blend=0x01ff0000;
        if(!UpdateLayeredWindow(Handle,0,ref pt,ref sz,dc,ref from,0,ref blend,2))Hide();
    }
    int Hit(Point p){
        float x=p.X/scale,y=p.Y/scale;
        if(!music)return y>=34&&x>=138?5:4;
        if(y<49||y>150||x<8||x>310)return -1;
        if(x<94)return 3;
        if(y>104&&x>=116&&x<272)return (int)((x-116)/52);
        return 4;
    }
    void Hover(int id){
        if(hot==id)return;
        hot=id;
        Cursor=id<0?Cursors.Default:Cursors.Hand;
        if(id<0)tip.SetToolTip(this,null);
        RefreshArt();
    }
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);Hover(Hit(e.Location));}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Hover(-1);}
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnPaint(PaintEventArgs e){
        if(!Visible||IsDisposed||scale<=0)return;
        if(frame!=null)e.Graphics.DrawImageUnscaled(frame,0,0);
    }
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);press=Hit(e.Location);RefreshArt();}
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);
        int k=Hit(e.Location),before=press;press=-1;RefreshArt();
        if(e.Button==MouseButtons.Right)click(4,PointToScreen(e.Location));
        else if(e.Button==MouseButtons.Left&&before==k&&k>=0)click(k,PointToScreen(e.Location));
    }
    protected override void WndProc(ref Message msg){
        if(msg.Msg==0x21){msg.Result=3;return;}
        if((msg.Msg==0x317||msg.Msg==0x318)&&msg.WParam!=0&&Visible&&!IsDisposed&&frame!=null){
            using(var dest=Graphics.FromHdc(msg.WParam))dest.DrawImageUnscaled(frame,0,0);
            msg.Result=0;
            BeginInvoke((Action)Present);
            return;
        }
        base.WndProc(ref msg);
        if((msg.Msg==0x7e||msg.Msg==0x31e)&&Visible&&!IsDisposed)BeginInvoke((Action)RefreshArt);
    }
    protected override void Dispose(bool disposing){
        if(disposing){tip.Dispose();panel?.Dispose();panel=null;ReleaseFrame();}
        base.Dispose(disposing);
    }
    [DllImport("user32.dll")]static extern bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,int flags);
    [DllImport("user32.dll",SetLastError=true)]static extern bool UpdateLayeredWindow(nint h,nint dst,ref Point xy,ref Size sz,nint src,ref Point from,uint color,ref int blend,int flags);
    [DllImport("gdi32.dll")]static extern nint CreateCompatibleDC(nint handle);
    [DllImport("gdi32.dll")]static extern nint CreateDIBSection(nint dc,ref BitmapHeader info,uint usage,out nint bits,nint section,uint offset);
    [DllImport("gdi32.dll")]static extern nint SelectObject(nint dc,nint obj);
    [DllImport("gdi32.dll")]static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(nint h);
}

// Some capture tools discard the per-pixel hit region of an idle layered window.
// Repair only the affected window, without changing desktop or app z-order.
internal static class WidgetHitRegion
{
    [DllImport("user32.dll")]static extern nint WindowFromPoint(Point pt);
    [DllImport("user32.dll")]static extern nint GetAncestor(nint hwnd,uint relation);
    [DllImport("user32.dll")]static extern nint GetShellWindow();
    public static bool Missing(Form f){
        if(f==null||f.IsDisposed||!f.Visible||f.WindowState!=FormWindowState.Normal)return false;
        nint hit=WindowFromPoint(new Point(f.Left+f.Width/2,f.Top+f.Height/2));
        return hit!=0&&hit!=f.Handle&&GetAncestor(hit,2)==GetShellWindow();
    }
}
