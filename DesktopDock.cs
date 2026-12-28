using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Net.NetworkInformation;

internal sealed partial class DesktopDock
{
    readonly Bar center,status;
    Rectangle work;
    long nextScan,nextStatus;
    bool connected;
    int fps,bat=-1;
    [DllImport("user32.dll")]static extern nint GetShellWindow();
    readonly Action<int,int> themeChanged;
    App[] visible=[],overflow=[];
    bool disposed,dirty=true,showing;
    readonly List<App> dockItems=new();
    int[] visibleCounts=[];
    string lastForeground;
    int split=-1;
    static int Units(int count,int split)=>31+65*count+(split>0?13:0);
    static (int count,float scale,int mid,bool side) Fit(int width,int n,int cut,int percent){
        float normal=Math.Clamp(width/1610f,.70f,1.55f);
        bool show=width>=1100*normal;
        int reserve=show?(int)Math.Ceiling(210*normal):8;
        int maxWidth=width-reserve-8;
        float ideal=normal*percent/100f;
        float min=Math.Min(ideal,Math.Max(.68f,normal*.72f));
        int cap=Math.Max(1,(int)((maxWidth/min-44)/65));
        int count=Math.Min(n,cap);
        int units=Units(count,cut);
        float scale=Math.Min(ideal,(float)maxWidth/units);
        int mid=Math.Min(width/2,width-reserve-(int)Math.Ceiling(units*scale/2));
        return (count,scale,mid,show);
    }
    public DesktopDock(Icon logo,Action edit,Action toggle,Action pause,Action<string> notice,string data=null,Action<int,int> themeChanged=null){
        this.edit=edit;this.toggle=toggle;this.pause=pause;this.notice=notice;this.icon=logo;
        this.themeChanged=themeChanged;
        prefFile=Path.Combine(data??AppContext.BaseDirectory,"dock-v5.json");
        prefs=ReadSettings();
        center=new Bar(this,false);
        status=new Bar(this,true);
        themeChanged?.Invoke(prefs.Theme,prefs.Accent);
    }
    public void Sync(bool show,int cap){
        if(disposed)return;
        if(showing&&!show)ClearIdentities();
        showing=show;
        if(!show){
            if(center.Visible)center.HideBar();
            if(status.Visible)status.HideBar();
            return;
        }
        var area=Screen.PrimaryScreen.WorkingArea;
        float scale=Math.Clamp(area.Width/1610f,.70f,1.55f);
        bool layout=work!=area||center.IsMinimized||!center.Visible;
        bool invalidate=cap!=fps;
        fps=cap;
        long now=Environment.TickCount64;
        if(layout||now>=nextScan||lastFront!=GetForegroundWindow()){
            nextScan=now+850;
            Scan();
            dockItems.Clear();
            dockItems.AddRange(prefs.Pins);
            foreach(var app in running)if(!Pinned(app))dockItems.Add(app);
            bool extra=dockItems.Count>prefs.Pins.Length;
            if(dockItems.Count==0)dockItems.Add(BuiltIn(1));
            int divider=extra?prefs.Pins.Length:
                (dockItems.Count>2&&dockItems[0].Slot==0&&dockItems[1].Slot==1?2:-1);
            if(divider<=0)divider=-1;
            var all=CollectionsMarshal.AsSpan(dockItems);
            var fit=Fit(area.Width,all.Length,divider,prefs.Size);
            int limit=fit.count<all.Length?fit.count-1:all.Length;
            if(divider>=fit.count)divider=-1;
            // Changes confined to the overflow menu must not reset hover or a pressed button.
            var tail=all[limit..];
            layout|=divider!=split||visible.Length!=fit.count||overflow.Length!=tail.Length||
                !all[..limit].SequenceEqual(visible.AsSpan(0,limit));
            if(!tail.SequenceEqual(overflow))overflow=tail.ToArray();
            if(layout){
                visible=new App[fit.count];
                all[..limit].CopyTo(visible);
                if(tail.Length>0)visible[limit]=new("more","나머지 앱 "+tail.Length+"개");
                split=divider;
                visibleCounts=new int[fit.count];
            }
            SyncIcons(designer==null?dockItems:dockItems.Concat(designer.DraftIcons));
            dirty|=lastForeground!=foreground;
            lastForeground=foreground;
            for(int i=0;i<visible.Length;i++){
                int count=Count(visible[i]);
                dirty|=visibleCounts[i]!=count;
                visibleCounts[i]=count;
            }
            if(layout){
                work=area;
                int baseline=area.Bottom-(int)Math.Round(11*scale);
                center.Place(fit.scale,area.Left+fit.mid,baseline,visible,split);
                if(fit.side)status.Place(scale,area.Right-(int)(105*scale),baseline,[BuiltIn(10),BuiltIn(11),BuiltIn(12)],-1);
                else status.HideBar();
            }
        }
        if(layout||now>=nextStatus){
            nextStatus=now+15000;
            bool net=NetworkInterface.GetIsNetworkAvailable();
            int charge=SystemInformation.PowerStatus.BatteryChargeStatus.HasFlag(BatteryChargeStatus.NoSystemBattery)?-1:
                (int)Math.Round(SystemInformation.PowerStatus.BatteryLifePercent*100);
            if(charge>100)charge=-1;
            invalidate|=net!=connected||bat!=charge;
            connected=net;bat=charge;
        }
        if(layout||dirty||WidgetHitRegion.Missing(center)){dirty=false;center.PaintBar();}
        if(layout||invalidate||WidgetHitRegion.Missing(status))status.PaintBar();
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;ClearIdentities();designer?.Dispose();
        popup?.Dispose();center.Dispose();status.Dispose();
        foreach(var job in pictures.Values)job.Image?.Dispose();
        pictures.Clear();
    }
    sealed class Bar:Form
    {
        readonly DesktopDock owner;
        readonly bool side;
        readonly ToolTip tip=new(){InitialDelay=370,ReshowDelay=90,ShowAlways=true};
        readonly System.Windows.Forms.Timer pulse=new(){Interval=16};
        float[] hover=[];
        App[] items=[];
        int divider;
        string pressedKey;
        int hot=-1,pressed=-1;
        float scale;
        int units=>side?193:Units(items.Length,divider);
        public bool IsMinimized=>IsHandleCreated&&IsIconic(Handle);
        protected override bool ShowWithoutActivation=>true;
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle=(p.ExStyle|0x08080080)&~0x40000;return p;}
        }
        public Bar(DesktopDock o,bool side){
            owner=o;this.side=side;
            Text=side?"Luma • 상태":"Luma • 앱 독";AccessibleName=Text;
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=false;TabStop=false;
            pulse.Tick+=(_,_)=>Animate();
        }
        public void HideBar(){
            Hide();
            pulse.Stop();
        }
        public void Place(float z,int mid,int bottom,App[] items,int cut){
            pulse.Stop();hot=pressed=-1;pressedKey=null;tip.SetToolTip(this,null);
            this.items=items;divider=cut;hover=new float[items.Length];
            scale=z;
            int width=(int)Math.Round(units*z),height=(int)Math.Round(82*z);
            Bounds=new Rectangle(mid-width/2,bottom-height,width,height);
            if(IsMinimized)WindowState=FormWindowState.Normal;
            if(!Visible)Show();
            // Stay behind ordinary applications. Never take focus or become topmost.
            SetWindowPos(Handle,1,0,0,0,0,0x13);
        }
        float Center(int i)=>side?i switch{0=>33,1=>78,_=>139}:48+65*i+(divider>0&&i>=divider?13:0);
        int Hit(Point pt){
            float x=pt.X/scale,y=pt.Y/scale;
            if(y<7||y>71)return -1;
            for(int k=0;k<items.Length;k++)
                if(Math.Abs(x-Center(k))<(side?k==2?40:21:30))return k;
            return -1;
        }
        void Highlight(int id){
            if(hot==id)return;
            hot=id;
            Cursor=id==-1?Cursors.Default:Cursors.Hand;
            var a=id<0?null:items[id];
            int count=a==null?0:owner.Count(a);
            tip.SetToolTip(this,a==null?null:a.Label+(count>1?"  ·  창 "+count+"개":"")+
                (a!=null&&owner.Pinned(a)&&a.Slot is not (0 or 1)?"  ·  Shift+클릭으로 실행":""));
            if(SystemInformation.UIEffectsEnabled)pulse.Start();
            else{Array.Clear(hover);if(id>=0)hover[id]=1;PaintBar();}
        }
        void Animate(){
            bool more=false;
            for(int i=0;i<hover.Length;i++){
                float d=(hot==i?1f:0f)-hover[i];
                if(Math.Abs(d)>.015f){hover[i]+=.39f*d;more=true;}
                else hover[i]=i==hot?1:0;
            }
            if(!more)pulse.Stop();
            PaintBar();
        }
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);Highlight(Hit(e.Location));}
        protected override void OnMouseLeave(EventArgs e){Highlight(-1);base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);pressed=Hit(e.Location);pressedKey=pressed>=0?items[pressed].Key:null;PaintBar();
        }
        protected override void OnMouseUp(MouseEventArgs e){
            base.OnMouseUp(e);
            int k=Hit(e.Location),was=pressed;pressed=-1;PaintBar();
            var a=k>=0?items[k]:null;
            if(k!=was||pressedKey!=a?.Key)return;
            if(e.Button==MouseButtons.Right)owner.ShowSwitcher(PointToScreen(e.Location),side||a?.Key=="more"?null:a);
            else if(a!=null&&e.Button==MouseButtons.Left)owner.Launch(a,owner.Pinned(a)&&(ModifierKeys&Keys.Shift)!=0);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x21){m.Result=3;return;}
            if((m.Msg==0x317||m.Msg==0x318)&&m.WParam!=0&&Visible&&!IsDisposed){
                using(var g=Graphics.FromHdc(m.WParam))RenderSurface(g);
                m.Result=0;
                BeginInvoke((Action)PaintBar);
                return;
            }
            base.WndProc(ref m);
            if((m.Msg==0x7e||m.Msg==0x31e)&&Visible&&!IsDisposed)BeginInvoke((Action)PaintBar);
        }
        protected override void OnPaintBackground(PaintEventArgs e){}
        protected override void OnPaint(PaintEventArgs e){
            if(Visible&&!IsDisposed&&scale>0)RenderSurface(e.Graphics);
        }
        void RenderSurface(Graphics g){
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.ScaleTransform(scale,scale);
                owner.PaintBase(g,units,side,divider);
                for(int k=0;k<items.Length;k++)
                    owner.PaintItem(g,items[k],Center(k),hover[k],k==pressed);
        }
        public void PaintBar(){
            if(!Visible||scale<=0||IsDisposed)return;
            using var image=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(image))RenderSurface(g);
#if TEST
            if(!pulse.Enabled&&hot==-1&&pressed==-1)image.Save(Path.Combine(AppContext.BaseDirectory,side?"island.png":"dock.png"),ImageFormat.Png);
#endif
            var dc=CreateCompatibleDC(0);
            var handle=image.GetHbitmap(Color.FromArgb(0));
            var prev=SelectObject(dc,handle);
            try{
                Point pt=Location,z=Point.Empty;Size sz=image.Size;
                int blend=0x01ff0000;
                if(!UpdateLayeredWindow(Handle,0,ref pt,ref sz,dc,ref z,0,ref blend,2))
                    throw new System.ComponentModel.Win32Exception();
            }finally{SelectObject(dc,prev);DeleteObject(handle);DeleteDC(dc);}
        }
        protected override void Dispose(bool disposing){
            if(disposing){pulse.Dispose();tip.Dispose();}
            base.Dispose(disposing);
        }
        [DllImport("user32.dll")]static extern bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,int flags);
        [DllImport("user32.dll",SetLastError=true)]static extern bool UpdateLayeredWindow(nint h,nint dst,ref Point xy,ref Size sz,nint src,ref Point from,uint color,ref int blend,int flags);
        [DllImport("gdi32.dll")]static extern nint CreateCompatibleDC(nint handle);
        [DllImport("gdi32.dll")]static extern nint SelectObject(nint dc,nint h);
        [DllImport("gdi32.dll")]static extern bool DeleteDC(nint dc);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(nint h);
    }
}
