using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

internal sealed partial class DesktopDock
{
    SideLauncher sideLauncher;
    App[] defaultSide;
    App[] SidePins=>prefs.SidePins??(defaultSide??=[BuiltIn(2),BuiltIn(3),BuiltIn(5),BuiltIn(8),BuiltIn(9)]);
    IEnumerable<App> SideIcons=>SideEnabled?SidePins:Array.Empty<App>();
    public bool SideEnabled=>prefs.SideEnabled;
    public bool SideAutoHide=>prefs.SideAutoHide;
    bool sideEligible;

    public void SyncSide(bool eligible){
        sideEligible=eligible;
        if(disposed)return;
        if(!eligible||!SideEnabled){sideLauncher?.SuspendBar();return;}
        (sideLauncher??=new SideLauncher(this)).RefreshBar();
    }
    bool CanEditSide(){
        if(disposed)return false;
        if(designer==null)return true;
        designer.Activate();
        return false;
    }
    public void FillSideMenu(ToolStripMenuItem menu){
        foreach(var item in menu.DropDownItems.Cast<ToolStripItem>().ToArray()){
            menu.DropDownItems.Remove(item);
            item.Dispose();
        }
        foreach(var app in SidePins)
            menu.DropDownItems.Add(Escape(app.Label),null,(_,_)=>Launch(app,true));
        if(menu.DropDownItems.Count!=0)menu.DropDownItems.Add(new ToolStripSeparator());
        menu.DropDownItems.Add("사이드 독에 앱 추가…",null,(_,_)=>{
            if(!CanEditSide())return;
            OpenLauncher(Cursor.Position,a=>{
                if(!CanEditSide())return;
                if(SidePins.Any(pin=>pin.Key==a.Key)){notice("이미 사이드 독에 있어요.");return;}
                Commit(prefs with{SidePins=[..SidePins,a]});
            });
        });
    }
    public void ToggleSide(){
        if(CanEditSide()&&Commit(prefs with{SideEnabled=!SideEnabled}))SyncSide(sideEligible);
    }
    public void ToggleSideAutoHide(){
        if(CanEditSide()&&Commit(prefs with{SideAutoHide=!SideAutoHide}))SyncSide(sideEligible);
    }
    public void DisposeSide(){
        sideLauncher?.Dispose();
        sideLauncher=null;
    }

    // Read just the raw target. Never resolve a link over the network, execute a
    // shortcut, or persist its arguments, working directory or icon location.
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISideLink{
        void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int size,nint data,uint flags);
    }
    static string LocalSidePath(string path){
        if(path is not {Length:>4 and <32767}||!char.IsAsciiLetter(path[0])||path[1]!=':'||path[2]!='\\'||
            path.AsSpan(2).Contains(':')||path.IndexOfAny(['"','\r','\n','\0'])>=0)return null;
        path=Path.GetFullPath(path);
        if(new DriveInfo(path[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable))return null;
        // A local drive letter can still contain a junction to a different volume.
        for(int i=path.IndexOf('\\',3);i>=0;i=path.IndexOf('\\',i+1))
            if((File.GetAttributes(path[..i])&FileAttributes.ReparsePoint)!=0)return null;
        return (File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))==0?path:null;
    }
    App SideFile(string path){
        try{
            if(!IsLocalExe(path)&&path?.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)!=true)return null;
            path=LocalSidePath(path);
            if(path==null)return null;
            string label=Path.GetFileNameWithoutExtension(path);
            if(path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)){
                var link=Activator.CreateInstance(Type.GetTypeFromCLSID(new("00021401-0000-0000-C000-000000000046")));
                try{
                    ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(path,0);
                    var target=new StringBuilder(32768);
                    ((ISideLink)link).GetPath(target,target.Capacity,0,4); // SLGP_RAWPATH
                    path=LocalSidePath(Environment.ExpandEnvironmentVariables(target.ToString()));
                }finally{Marshal.ReleaseComObject(link);}
            }
            if(!IsLocalExe(path)||string.IsNullOrWhiteSpace(label)||label.Length>=260)return null;
            var known=running.Concat(prefs.Pins).FirstOrDefault(a=>string.Equals(path,a.FilePath,StringComparison.OrdinalIgnoreCase));
            if(known!=null)return known;
            var app=Identify(path,Path.GetFileNameWithoutExtension(path),null,0,0);
            return app.Slot>=0?app:new("exe:"+path.ToUpperInvariant(),label,-1,path);
        }catch(Exception){return null;}
    }

    sealed class SideLauncher:Form
    {
        readonly DesktopDock owner;
        readonly ToolTip tip=new(){InitialDelay=280,ReshowDelay=70,ShowAlways=true};
        readonly System.Windows.Forms.Timer pulse=new(){Interval=16};
        ContextMenuStrip menu;
        Settings style;
        App[] pins=[];
        Rectangle area;
        const int Cell=58,TopPad=16,BarWidth=84;
        int first,rows,hot=-1,pressed=-1,gap=-1,wheel;
        int End=>first+rows;
        int PlusY=>TopPad+rows*Cell+31;
        int UnitsHigh=>PlusY+37;
        float scale=1,slide;
        float[] hover=[];
        Point start,dragAt;
        bool moving,dropping,expanded,rightEdge;
        long holdUntil,scrollAt,scanAt,lastFrame;
        int contents;
        bool retry;
        [DllImport("user32.dll")]static extern bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,int flags);
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]static extern bool SystemParametersInfoW(uint action,uint parameter,out int value,uint flags);
        static bool Motion=>SystemInformation.UIEffectsEnabled&&
            (!SystemParametersInfoW(0x1042,0,out int enabled,0)||enabled!=0); // SPI_GETCLIENTAREAANIMATION
        protected override bool ShowWithoutActivation=>true;
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle=(p.ExStyle|0x08080080)&~0x40000;return p;}
        }
        public SideLauncher(DesktopDock dock){
            owner=dock;
            Text="Luma • 사이드 독";AccessibleName=Text;AccessibleRole=AccessibleRole.ToolBar;
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=false;TabStop=false;
            AllowDrop=true;
            pulse.Tick+=(_,_)=>Animate();
        }
        public void SuspendBar(){
            if(!Visible)return;
            menu?.Close();ResetPress();SetHot(-1);
            dropping=expanded=false;slide=0;
            pulse.Stop();Hide();
        }
        public void RefreshBar(){
            long now=Environment.TickCount64;
            var work=owner.BarWorkArea();
            if(owner.showing){
                int reserve=(int)Math.Ceiling(95*Math.Clamp(work.Width/1610f,.70f,1.55f));
                work.Height-=Math.Min(reserve,work.Height/3);
            }
            bool layout=!Visible||area!=work||rightEdge!=owner.OtherSideDock||style!=owner.prefs||IsIconic(Handle);
            if(layout){
                bool start=!Visible;
                area=work;rightEdge=owner.OtherSideDock;style=owner.prefs;pins=owner.SidePins;
                ResetPress();SetHot(-1);menu?.Close();
                scale=Math.Min(Math.Clamp(area.Width/1610f,.70f,1.55f)*style.Size/100f,area.Height/160f);
                rows=Math.Min(pins.Length,Math.Max(1,((int)(area.Height/scale)-100)/Cell));
                first=Math.Clamp(first,0,pins.Length-rows);
                hover=new float[pins.Length+1];
                expanded=true;holdUntil=now+(start?2200:1300);scanAt=0;
                if(!Motion||!style.SideAutoHide)slide=1;
                Place();
                if(WindowState!=FormWindowState.Normal)WindowState=FormWindowState.Normal;
                if(start)Show();
                bool onTop=style.SideAutoHide||style.AboveApps;
                SetWindowPos(Handle,onTop?-1:1,0,0,0,0,0x13);
                if(slide<1)AnimateSoon();
                AccessibilityNotifyClients(AccessibleEvents.Reorder,-1);
            }
            if(expanded&&style.SideAutoHide){
                if(pressed>=0||dropping||menu?.Visible==true||owner.LauncherVisible||owner.popup?.Visible==true||
                    Bounds.Contains(Cursor.Position))holdUntil=Math.Max(holdUntil,now+440);
                else if(now>=holdUntil){expanded=false;SetHot(-1);AnimateSoon();}
            }
            if(!expanded&&slide==0){
                if(WidgetHitRegion.Missing(this))PaintSide();
                return;
            }
            if(!owner.showing&&now>=scanAt){
                scanAt=now+1100;
                owner.Scan();
                owner.SyncIcons(owner.designer?.DraftIcons??Enumerable.Empty<App>());
            }
            var hash=new HashCode();
            hash.Add(owner.foreground);
            for(int i=first;i<End;i++){
                hash.Add(owner.Count(pins[i]));
                hash.Add(owner.pictures.GetValueOrDefault(pins[i].Key)?.Image);
            }
            int latest=hash.ToHashCode();
            if(layout||retry||contents!=latest||WidgetHitRegion.Missing(this))PaintSide();
            contents=latest;
        }
        void Place(){
            int h=(int)Math.Round(UnitsHigh*scale);
            int w=slide==0&&!expanded?Math.Max(3,(int)Math.Round(4*scale)):(int)Math.Round(BarWidth*scale);
            var work=Screen.PrimaryScreen.WorkingArea;
            int top=Math.Min(work.Top+(work.Height-h)/2,area.Bottom-h);
            Bounds=new Rectangle(rightEdge?area.Right-w:area.Left,top,w,h);
        }
        void Reveal(int hold=460){
            holdUntil=Math.Max(holdUntil,Environment.TickCount64+hold);
            if(expanded)return;
            expanded=true;scanAt=0;Place();AnimateSoon();
        }
        void AnimateSoon(){
            if(!pulse.Enabled){lastFrame=Environment.TickCount64;pulse.Start();}
        }
        void Animate(){
            if(!Visible){pulse.Stop();return;}
            if(pressed>=0&&(GetAsyncKeyState((int)Keys.Escape)<0||!Capture)){ResetPress();PaintSide();}
            long now=Environment.TickCount64;
            if(moving&&gap>=0&&now>=scrollAt){
                float y=dragAt.Y/scale-TopPad;
                int direction=y<16?-1:y>rows*Cell-16?1:0;
                if(direction!=0&&ScrollBy(direction)){gap=GapAt(dragAt);scrollAt=now+155;}
            }
            bool motion=Motion;
            float dt=Math.Clamp(now-lastFrame,1,64);lastFrame=now;
            float to=expanded?1:0;
            slide=motion?Math.Clamp(slide+(expanded?dt/165:-dt/130),0,1):to;
            if(slide==0&&!expanded)Place();
            bool changed=slide!=to;
            for(int i=0;i<hover.Length;i++){
                float target=hot==i?1:0;
                hover[i]=!motion||Math.Abs(target-hover[i])<.015f?target:
                    target+(hover[i]-target)*MathF.Exp(-dt/47f);
                changed|=hover[i]!=target;
            }
            if(!changed&&pressed<0)pulse.Stop();
            PaintSide();
        }
        int Hit(Point p){
            if(slide<.97f||!expanded||p.X<6*scale||p.X>78*scale)return -1;
            float y=p.Y/scale;
            if(Math.Abs(y-PlusY)<26)return pins.Length;
            return y>=TopPad&&y<TopPad+rows*Cell?first+(int)((y-TopPad)/Cell):-1;
        }
        string LabelFor(int i)=>i==pins.Length?"앱 추가":pins[i].Label;
        void SetHot(int i){
            if(hot==i)return;
            hot=i;
            Cursor=hot>=0?Cursors.Hand:Cursors.Default;
            tip.SetToolTip(this,i<0?null:LabelFor(i));
            AnimateSoon();
        }
        bool ScrollBy(int n){
            int next=Math.Clamp(first+n,0,pins.Length-rows);
            if(first==next)return false;
            first=next;
            AccessibilityNotifyClients(AccessibleEvents.Reorder,-1);
            return true;
        }
        protected override void OnMouseWheel(MouseEventArgs e){
            base.OnMouseWheel(e);
            if(pressed>=0||!expanded)return;
            int step=SystemInformation.MouseWheelScrollDelta;
            wheel+=e.Delta;
            if(ScrollBy(-wheel/step)){SetHot(Hit(e.Location));PaintSide();}
            wheel%=step;
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Reveal();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);SetHot(-1);}
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);
            if(pressed>=0){ResetPress();PaintSide();return;}
            int hit=Hit(e.Location);
            if(e.Button==MouseButtons.Right){if(expanded)Options(hit,PointToScreen(e.Location));return;}
            if(e.Button!=MouseButtons.Left||hit<0)return;
            pressed=hit;start=e.Location;
            Capture=true;AnimateSoon();PaintSide();
        }
        int GapAt(Point p){
            float y=p.Y/scale-TopPad;
            if(p.X<0||p.X>=Width||y< -8||y>rows*Cell+8)return -1;
            int direction=Math.Sign(y-(pressed-first+.5f)*Cell);
            return first+Math.Clamp((int)MathF.Floor((y+direction*3)/Cell+.5f),0,rows);
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            if(pressed<0){Reveal();SetHot(Hit(e.Location));return;}
            if(!moving&&pressed<pins.Length&&
                (Math.Abs(e.X-start.X)>=SystemInformation.DragSize.Width||Math.Abs(e.Y-start.Y)>=SystemInformation.DragSize.Height)){
                if(!owner.CanEditSide()){ResetPress();return;}
                SetHot(-1);moving=true;Cursor=Cursors.SizeNS;
                scrollAt=Environment.TickCount64+250;
            }
            if(moving){dragAt=e.Location;gap=GapAt(dragAt);PaintSide();}
        }
        void ResetPress(){
            moving=false;pressed=gap=-1;
            if(Capture)Capture=false;
            Cursor=hot>=0?Cursors.Hand:Cursors.Default;
        }
        protected override void OnMouseCaptureChanged(EventArgs e){
            base.OnMouseCaptureChanged(e);
            if(!Capture&&pressed>=0){ResetPress();PaintSide();}
        }
        protected override void OnMouseUp(MouseEventArgs e){
            base.OnMouseUp(e);
            int from=pressed;
            if(from<0)return;
            bool drag=moving;
            int dest=drag?GapAt(e.Location):-1;
            ResetPress();SetHot(Hit(e.Location));PaintSide();
            if(e.Button!=MouseButtons.Left||GetAsyncKeyState((int)Keys.Escape)<0)return;
            if(drag){if(dest>=0)MovePin(from,dest>from?dest-1:dest);}
            else if(hot==from)ActivatePin(from);
        }
        void ActivatePin(int index){
            if(!Visible||index<0||index>pins.Length)return;
            if(index==pins.Length){
                if(!owner.CanEditSide())return;
                owner.OpenLauncher(PointToScreen(new(rightEdge?0:Width,(int)(PlusY*scale))),a=>{
                    if(!IsDisposed&&Visible&&a!=null)AddPins([a]);
                });
                return;
            }
            var app=pins[index];
            if((ModifierKeys&Keys.Shift)==0&&app.Slot is not (0 or 1)){
                owner.Scan();
                var active=owner.windows.Where(w=>w.App.Key==app.Key).OrderBy(w=>IsIconic(w.Handle)).FirstOrDefault();
                if(active!=null){owner.FocusWindow(active);return;}
            }
            owner.Launch(app,true);
        }
        bool Save(List<App> list,int reveal){
            if(!owner.CanEditSide()||!ReferenceEquals(owner.SidePins,pins))return false;
            if(!owner.Commit(owner.prefs with{SidePins=list.ToArray()}))return false;
            if(!Visible)return true;
            RefreshBar();
            if(reveal>=0){
                ScrollBy(reveal<first?reveal-first:Math.Max(0,reveal-End+1));
                PaintSide();
            }
            Reveal(1350);
            return true;
        }
        void MovePin(int from,int to){
            if(to<0||to>=pins.Length||from==to)return;
            var list=pins.ToList();
            list.RemoveAt(from);list.Insert(to,pins[from]);Save(list,to);
        }
        bool AddPins(IEnumerable<App> apps){
            if(!owner.CanEditSide())return false;
            var list=pins.ToList();
            var keys=pins.Select(a=>a.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool valid=false;
            foreach(var app in apps){
                if(app?.Launchable!=true)continue;
                valid=true;
                if(keys.Add(app.Key))list.Add(app);
            }
            if(list.Count==pins.Length){
                owner.notice(valid?"이미 사이드 독에 있어요.":"이 PC에 있는 앱(.exe)이나 앱 바로 가기(.lnk)를 놓아 주세요.");
                return false;
            }
            return Save(list,list.Count-1);
        }
        void Options(int i,Point at){
            menu?.Dispose();
            menu=new ContextMenuStrip{AccessibleName="사이드 독 메뉴",ShowImageMargin=false};
            void Item(string label,Action fn,bool enabled=true){
                var item=menu.Items.Add(label,null,(_,_)=>fn());item.Enabled=enabled;
            }
            if(i>=0&&i<pins.Length){
                var a=pins[i];
                Item(Escape(a.Label)+" 열기",()=>owner.Launch(a,true));
                menu.Items.Add(new ToolStripSeparator());
                Item("위로 이동",()=>MovePin(i,i-1),i>0);
                Item("아래로 이동",()=>MovePin(i,i+1),i+1<pins.Length);
                Item("사이드 독에서 빼기",()=>{
                    var list=pins.ToList();list.RemoveAt(i);Save(list,-1);
                });
                menu.Items.Add(new ToolStripSeparator());
            }
            Item("앱 추가…",()=>ActivatePin(pins.Length));
            Item(style.SideAutoHide?"항상 표시":"자동 숨기기",owner.ToggleSideAutoHide);
            Item("사이드 독 끄기",owner.ToggleSide);
            menu.Show(at);
        }
        static DragDropEffects Effect(DragEventArgs e){
            if(e.Data?.GetDataPresent(DataFormats.FileDrop,false)!=true)return DragDropEffects.None;
            return e.AllowedEffect.HasFlag(DragDropEffects.Link)?DragDropEffects.Link:e.AllowedEffect&DragDropEffects.Copy;
        }
        protected override void OnDragEnter(DragEventArgs e){base.OnDragEnter(e);OnDragOver(e);}
        protected override void OnDragOver(DragEventArgs e){
            base.OnDragOver(e);
            e.Effect=owner.designer==null?Effect(e):DragDropEffects.None;
            if(e.Effect==DragDropEffects.None)return;
            Reveal();
            if(!dropping){dropping=true;PaintSide();}
        }
        protected override void OnDragLeave(EventArgs e){base.OnDragLeave(e);dropping=false;PaintSide();}
        protected override void OnDragDrop(DragEventArgs e){
            base.OnDragDrop(e);
            dropping=false;PaintSide();
            e.Effect=Effect(e);
            if(e.Effect==DragDropEffects.None)return;
            try{
                if(e.Data.GetData(DataFormats.FileDrop,false) is not string[] paths||!AddPins(paths.Select(owner.SideFile)))
                    e.Effect=DragDropEffects.None;
            }catch(COMException){e.Effect=DragDropEffects.None;}
        }

        void Render(Graphics g){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            int accent=style.Accent,ink=style.Theme==1?0x16364e:0xf3efff;
            if(slide==0){
                // Keep only the narrow edge hot. No invisible overlay over other apps.
                g.Clear(Color.FromArgb(1,0,0,0));
                using var hint=Stroke(accent,Math.Max(2,Width-1),185);
                g.DrawLine(hint,Width/2f,Height/2f-22*scale,Width/2f,Height/2f+22*scale);
                return;
            }
            g.ScaleTransform(scale,scale);
            g.TranslateTransform((rightEdge?BarWidth:-BarWidth)*MathF.Pow(1-slide,3),0);
            var baseState=g.Save();
            if(rightEdge){g.TranslateTransform(4,UnitsHigh);g.RotateTransform(-90);}
            else{g.TranslateTransform(80,0);g.RotateTransform(90);}
            owner.PaintBase(g,UnitsHigh,false,-1,style);
            g.Restore(baseState);
            if(dropping){
                using var path=Round(9,7,65,UnitsHigh-14,style.Theme==2?10:22);
                using var pen=Stroke(accent,2.5f);g.DrawPath(pen,path);
            }
            for(int i=first;i<End;i++){
                float y=TopPad+(i-first+.5f)*Cell;
                if(moving&&i==pressed){
                    Box(g,19,y-23,46,46,12,accent,accent,40);
                    continue;
                }
                var state=g.Save();
                g.TranslateTransform(42+hover[i]*2,y-37);
                owner.PaintItem(g,pins[i],0,hover[i],i==pressed,style);
                g.Restore(state);
            }
            if(rows<pins.Length){
                float track=rows*Cell,h=Math.Max(10,track*rows/pins.Length);
                Box(g,68,TopPad+(track-h)*first/(pins.Length-rows),2,h,1,accent,accent,176);
            }
            if(rows>0){
                using var divider=Stroke(ink,1,62);g.DrawLine(divider,24,PlusY-30,60,PlusY-30);
            }
            float plus=hover[pins.Length];
            int cy=PlusY+(pressed==pins.Length?1:0);
            Box(g,24,cy-18,36,36,11,accent,accent,(int)(16+plus*37));
            using(var outline=Stroke(ink,1.3f,(int)(92+plus*100))){
                outline.DashStyle=DashStyle.Dash;
                using var path=Round(24,cy-18,36,36,11);g.DrawPath(outline,path);
            }
            using(var pen=Stroke(ink,2)){
                float r=pressed==pins.Length?6:8+plus;
                g.DrawLine(pen,42-r,cy,42+r,cy);g.DrawLine(pen,42,cy-r,42,cy+r);
            }
            if(moving&&gap>=0){
                float y=TopPad+(gap-first)*Cell;
                Box(g,16,y-1.5f,52,3,1.5f,accent,accent);
                var state=g.Save();
                g.TranslateTransform(rightEdge?30:54,Math.Clamp(dragAt.Y/scale,31,UnitsHigh-31)-37);
                owner.PaintItem(g,pins[pressed],0,0,true,style,0);
                g.Restore(state);
            }
        }
        void PaintSide(){
            if(!Visible||IsDisposed||style==null||Width<=0||Height<=0)return;
            using var image=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(image))Render(g);
#if TEST
            if(!style.SideAutoHide&&hot<0&&pressed<0)image.Save(Path.Combine(AppContext.BaseDirectory,"side.png"),ImageFormat.Png);
#endif
            try{Bar.Present(this,image);retry=false;}
            catch(ExternalException){retry=true;}
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x21){m.Result=3;return;} // WM_MOUSEACTIVATE / MA_NOACTIVATE
            if(m.Msg==0x100&&m.WParam==(int)Keys.Escape&&pressed>=0){ResetPress();PaintSide();return;}
            if((m.Msg==0x317||m.Msg==0x318)&&m.WParam!=0&&Visible&&!IsDisposed){
                using(var g=Graphics.FromHdc(m.WParam))Render(g);
                m.Result=0;BeginInvoke((Action)PaintSide);return;
            }
            base.WndProc(ref m);
            if((m.Msg==0x7e||m.Msg==0x31e)&&Visible&&!IsDisposed)BeginInvoke((Action)PaintSide);
        }
        protected override AccessibleObject CreateAccessibilityInstance()=>new SideAccess(this);
        sealed class SideAccess(SideLauncher bar):ControlAccessibleObject(bar){
            public override int GetChildCount()=>bar.expanded?bar.rows+1:1;
            public override AccessibleObject GetChild(int index){
                if(index<0||index>=GetChildCount())return null;
                int pin=!bar.expanded?-1:index==bar.rows?bar.pins.Length:bar.first+index;
                return new SideButton(bar,this,pin);
            }
            public override AccessibleObject HitTest(int x,int y){
                if(!Bounds.Contains(x,y))return null;
                if(!bar.expanded)return GetChild(0);
                int i=bar.Hit(bar.PointToClient(new(x,y)));
                return i<0?this:GetChild(i==bar.pins.Length?bar.rows:i-bar.first);
            }
        }
        sealed class SideButton(SideLauncher bar,SideAccess parent,int index):AccessibleObject{
            readonly App[] snapshot=bar.pins;
            public override AccessibleObject Parent=>parent;
            public override string Name {get=>index<0?"사이드 독 열기":index==snapshot.Length?"앱 추가":snapshot[index].Label;set{}}
            public override AccessibleRole Role=>AccessibleRole.PushButton;
            public override string DefaultAction=>"열기";
            public override Rectangle Bounds{
                get{
                    if(index<0)return bar.Bounds;
                    float y=index==snapshot.Length?bar.PlusY:TopPad+(index-bar.first+.5f)*Cell;
                    return bar.RectangleToScreen(Rectangle.Round(new RectangleF(9*bar.scale,(y-26)*bar.scale,65*bar.scale,52*bar.scale)));
                }
            }
            public override void DoDefaultAction(){
                if(bar.IsDisposed||!bar.Visible)return;
                if(index<0)bar.Reveal(3000);
                else if(snapshot==bar.pins)bar.ActivatePin(index);
            }
        }
        protected override void Dispose(bool disposing){
            if(disposing){pulse.Dispose();tip.Dispose();menu?.Dispose();}
            base.Dispose(disposing);
        }
    }
}
