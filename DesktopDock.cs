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
    const int StatusUnits=360;
    long statusMinute=-1;
    public bool AboveApps=>prefs.AboveApps;
    public void SetBarPin(bool top){
        center.Pin(top);
        status.Pin(top);
    }

    // A maximized window leaves room for the desktop taskbar. A borderless
    // game can cover the whole monitor while focus is on another display.
    public bool BarAllowed(bool covered)=>!covered||AboveApps&&!FullscreenOnPrimary();
    public static bool FullscreenOnPrimary(){
        var bounds=Screen.PrimaryScreen.Bounds;
        nint desktop=GetShellWindow(),h=GetTopWindow(0);
        for(int i=0;i<512&&h!=0&&h!=desktop;i++,h=GetWindow(h,2)){
            if(!IsWindowVisible(h)||IsIconic(h)||(GetWindowLongW(h,-20)&0x08000020)!=0)continue;
            if(!GetClientRect(h,out var r)||r.Right<bounds.Width-1||r.Bottom<bounds.Height-1)continue;
            Point origin=Point.Empty;
            if(!ClientToScreen(h,ref origin)||origin.X>bounds.Left+1||origin.Y>bounds.Top+1||
                origin.X+r.Right<bounds.Right-1||origin.Y+r.Bottom<bounds.Bottom-1)continue;
            GetWindowThreadProcessId(h,out int pid);
            if(pid==Environment.ProcessId||DwmGetWindowAttribute(h,14,out int hidden,4)==0&&hidden!=0)continue;
            var cls=new System.Text.StringBuilder(96);
            GetClassNameW(h,cls,cls.Capacity);
            if(cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "SmoothShell" or "XamlExplorerHostIslandWindow")continue;
            return true;
        }
        return false;
    }
    [StructLayout(LayoutKind.Sequential)]struct ClientBounds{public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")]static extern bool GetClientRect(nint h,out ClientBounds rect);
    [DllImport("user32.dll")]static extern bool ClientToScreen(nint h,ref Point pt);
    [DllImport("user32.dll")]static extern nint GetTopWindow(nint h);
    static int Units(int count,int split)=>31+65*count+(split>0?13:0);
    static (int count,float scale,int mid,bool side) Fit(int width,int n,int cut,int percent){
        float normal=Math.Clamp(width/1610f,.70f,1.55f);
        bool show=width>=860*normal;
        int reserve=show?(int)Math.Ceiling((StatusUnits+18)*normal):8;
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
        var area=BarWorkArea();
        float scale=Math.Clamp(area.Width/1610f,.70f,1.55f);
        bool layout=work!=area||center.IsMinimized||status.IsMinimized||!center.Visible;
        bool invalidate=cap!=fps;
        fps=cap;
        long now=Environment.TickCount64;
        if(layout||now>=nextScan||lastFront!=GetForegroundWindow()){
            nextScan=now+850;
            Scan();
            dockItems.Clear();
            dockItems.AddRange(prefs.Pins);
            foreach(var app in running)if(!Pinned(app))dockItems.Add(app);
            OrderTasks();
            bool extra=dockItems.Count>prefs.Pins.Length;
            if(dockItems.Count==0)dockItems.Add(BuiltIn(1));
            // Only separate contiguous groups. A mixed order has no pin boundary.
            int divider=extra?(dockItems.Take(prefs.Pins.Length).All(Pinned)?prefs.Pins.Length:-1):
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
                if(fit.side)status.Place(scale,area.Right-(int)((StatusUnits/2+9)*scale),baseline,
                    [BuiltIn(13),BuiltIn(10),BuiltIn(11),BuiltIn(12),BuiltIn(15),BuiltIn(14)],-1);
                else status.HideBar();
            }
        }
        long minute=DateTime.Now.Ticks/TimeSpan.TicksPerMinute;
        invalidate|=statusMinute!=minute;
        statusMinute=minute;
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
        disposed=true;CloseLauncher();ClearIdentities();designer?.Dispose();
        popup?.Dispose();center.Dispose();status.Dispose();DisposeSide();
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
        MouseButtons button;
        Point start;
        nint focus;
        bool dragging,motion;
        int heldKey;
        int drop=-1;
        float[] slide=[];
        int hot=-1,pressed=-1;
        float scale;
        int units=>side?StatusUnits:Units(items.Length,divider);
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
            EndPress();
            Hide();
            pulse.Stop();
        }
        public void Place(float z,int mid,int bottom,App[] items,int cut){
            EndPress();
            pulse.Stop();hot=-1;Cursor=Cursors.Default;tip.SetToolTip(this,null);
            slide=new float[items.Length];
            this.items=items;divider=cut;hover=new float[items.Length];
            scale=z;
            int width=(int)Math.Round(units*z),height=(int)Math.Round(82*z);
            Bounds=new Rectangle(mid-width/2,bottom-height,width,height);
            if(IsMinimized)WindowState=FormWindowState.Normal;
            if(!Visible)Show();
            Pin(owner.AboveApps);
        }
        public void Pin(bool top){
            if(Visible&&!IsDisposed)SetWindowPos(Handle,top?-1:1,0,0,0,0,0x13);
        }
        float Center(int i)=>side?i switch{0=>35,1=>78,2=>121,3=>187,4=>265,_=>326}:48+65*i+(divider>0&&i>=divider?13:0);
        int Hit(Point pt){
            float x=pt.X/scale,y=pt.Y/scale;
            if(y<7||y>71)return -1;
            for(int k=0;k<items.Length;k++)
                if(Math.Abs(x-Center(k))<(side?k is 3 or 4?38:21:30))return k;
            return -1;
        }
        // A no-activate layered window doesn't receive ordinary key presses.
        // Check Esc only during the captured gesture, including stationary drags.
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]static extern bool SystemParametersInfoW(uint action,uint arg,out int value,uint flags);
        static bool MotionAllowed()=>SystemInformation.UIEffectsEnabled&&
            (!SystemParametersInfoW(0x1042,0,out int enabled,0)||enabled!=0);
        bool Interrupted()=>focus!=GetForegroundWindow()||GetAsyncKeyState((int)Keys.Escape)<0;
        int TaskCount=>side?0:items.Length-(items.Length>0&&items[^1].Key=="more"?1:0);
        void Highlight(int id){
            if(hot==id||dragging)return;
            hot=id;
            Cursor=id==-1?Cursors.Default:Cursors.Hand;
            var a=id<0?null:items[id];
            int count=a==null?0:owner.Count(a);
            tip.SetToolTip(this,a==null?null:a.Label+(count>1?"  ·  창 "+count+"개":"")+
                (!side&&a.Launchable&&a.Slot is not (0 or 1)?"  ·  Shift+클릭으로 실행":"")+
                (id<TaskCount&&TaskCount>1?"  ·  끌어서 이동":""));
            motion=MotionAllowed();
            if(motion)pulse.Start();
            else{Array.Clear(hover);if(id>=0)hover[id]=1;PaintBar();}
        }
        float Shift(int i){
            if(!dragging||drop<0)return 0;
            if(pressed<i&&i<=drop)return Center(i-1)-Center(i);
            if(drop<=i&&i<pressed)return Center(i+1)-Center(i);
            return 0;
        }
        void Animate(){
            // A no-activate window can miss mouse-up outside its visible bounds.
            if(button!=MouseButtons.None&&(!Capture||Interrupted()||heldKey!=0&&GetAsyncKeyState(heldKey)>=0)){
                CancelPress();return;
            }
            bool more=false;
            for(int i=0;i<hover.Length;i++){
                float goal=hot==i?1:0;
                if(Math.Abs(goal-hover[i])>.015f){hover[i]+=.39f*(goal-hover[i]);more=true;}
                else hover[i]=goal;
                float target=Shift(i);
                if(Math.Abs(target-slide[i])>.25f){slide[i]+=.46f*(target-slide[i]);more=true;}
                else if(slide[i]!=target){slide[i]=target;more=true;}
            }
            if(!more&&button==MouseButtons.None)pulse.Stop();
            if(more)PaintBar();
        }
        void EndPress(){
            button=MouseButtons.None;
            pressed=drop=-1;pressedKey=null;dragging=false;
            Array.Clear(slide);
            if(Capture)Capture=false;
        }
        void CancelPress(){
            if(button==MouseButtons.None)return;
            EndPress();
            hot=-1;Array.Clear(hover);tip.SetToolTip(this,null);
            Cursor=Cursors.Default;
            PaintBar();
        }
        int DropTarget(Point pt){
            float x=pt.X/scale,y=pt.Y/scale;
            if(y<7||y>71||x<7||x>units-7)return -1;
            int i=0;
            // Use resting midpoints even while neighbouring icons are moving.
            while(i+1<items.Length&&x>=(Center(i)+Center(i+1))*.5f)i++;
            return i<TaskCount?i:-1;
        }
        bool PastThreshold(Point pt){
            var delta=SystemInformation.DragSize;
            return Math.Abs(pt.X-start.X)>=delta.Width||Math.Abs(pt.Y-start.Y)>=delta.Height;
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            if(button==MouseButtons.Left&&pressed>=0&&pressed<TaskCount&&TaskCount>1){
                if(!dragging&&PastThreshold(e.Location)){
                    if(owner.designer!=null){CancelPress();return;}
                    dragging=true;
                    hot=-1;Array.Clear(hover);tip.SetToolTip(this,null);
                    Cursor=Cursors.SizeWE;
                    drop=pressed;
                    PaintBar();
                }
                if(dragging){
                    int k=DropTarget(e.Location);
                    if(k!=drop){
                        drop=k;
                        Cursor=drop<0?Cursors.No:Cursors.SizeWE;
                        if(!motion)for(int i=0;i<slide.Length;i++)slide[i]=Shift(i);
                        PaintBar();
                    }
                    return;
                }
            }
            Highlight(Hit(e.Location));
        }
        protected override void OnMouseLeave(EventArgs e){Highlight(-1);base.OnMouseLeave(e);}
        protected override void OnMouseCaptureChanged(EventArgs e){
            base.OnMouseCaptureChanged(e);
            if(!Capture&&!IsDisposed&&!Disposing)CancelPress();
        }
        protected override void OnDeactivate(EventArgs e){CancelPress();base.OnDeactivate(e);}
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);
            if(button!=MouseButtons.None){CancelPress();return;}
            if(e.Button is not (MouseButtons.Left or MouseButtons.Right))return;
            start=e.Location;focus=GetForegroundWindow();button=e.Button;motion=MotionAllowed();
            int physical=(button==MouseButtons.Left)^SystemInformation.MouseButtonsSwapped?1:2;
            heldKey=GetAsyncKeyState(physical)<0?physical:0;
            pressed=Hit(e.Location);pressedKey=pressed>=0?items[pressed].Key:null;
            Capture=true;pulse.Start();PaintBar();
        }
        protected override void OnMouseUp(MouseEventArgs e){
            base.OnMouseUp(e);
            if(button==MouseButtons.None)return;
            if(button!=e.Button||Interrupted()){CancelPress();return;}
            int k=Hit(e.Location),was=pressed;
            bool moved=dragging;
            string key=pressedKey;
            EndPress();
            if(moved){
                Cursor=Cursors.Default;
                PaintBar();
                owner.MoveTask(was,DropTarget(e.Location));
                return;
            }
            PaintBar();
            var a=k>=0?items[k]:null;
            if(k!=was||key!=a?.Key)return;
            if(e.Button==MouseButtons.Right)owner.ShowSwitcher(PointToScreen(e.Location),side||a?.Key=="more"?null:a);
            else if(a?.Slot==13)owner.OpenOverflow(PointToScreen(new Point((int)Math.Round(Center(k)*scale),0)));
            else if(a!=null)owner.Launch(a,!side&&a.Launchable&&(ModifierKeys&Keys.Shift)!=0);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x21){m.Result=3;return;}
            if(m.Msg==0x1f||m.Msg==0x100&&m.WParam==(int)Keys.Escape)CancelPress();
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
                owner.PaintBase(g,units,side,dragging&&drop>=0&&drop!=pressed?-1:divider);
                for(int k=0;k<items.Length;k++){
                    if(dragging&&drop>=0&&k==pressed)continue;
                    owner.PaintItem(g,items[k],Center(k)+slide[k],hover[k],!dragging&&k==pressed);
                }
                if(dragging&&drop>=0){
                    float x=Center(drop);
                    int accent=owner.prefs.Accent;
                    Box(g,x-27,11,54,53,12,accent,accent,65);
                    owner.PaintItem(g,items[pressed],x,motion?1:0,false);
                    if(pressed!=drop){
                        float line=x+(drop>pressed?31:-31);
                        using var rim=Stroke(Contrast(accent),5,180);
                        using var ink=Stroke(accent,3);
                        g.DrawLine(rim,line,22,line,53);g.DrawLine(ink,line,22,line,53);
                    }
                }
        }
        public void PaintBar(){
            if(!Visible||scale<=0||IsDisposed)return;
            using var image=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(image))RenderSurface(g);
#if TEST
            if(!pulse.Enabled&&hot==-1&&pressed==-1)image.Save(Path.Combine(AppContext.BaseDirectory,side?"island.png":"dock.png"),ImageFormat.Png);
#endif
            // A display mode switch can reject one frame. Draw it again on the next sync.
            try{Present(this,image);}
            catch(System.Runtime.InteropServices.ExternalException){owner.dirty=true;owner.work=Rectangle.Empty;}
        }
        internal static void Present(Form form,Bitmap image){
            var dc=CreateCompatibleDC(0);
            var handle=image.GetHbitmap(Color.FromArgb(0));
            var prev=SelectObject(dc,handle);
            try{
                Point pt=form.Location,z=Point.Empty;Size sz=image.Size;
                int blend=0x01ff0000;
                if(!UpdateLayeredWindow(form.Handle,0,ref pt,ref sz,dc,ref z,0,ref blend,2))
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
