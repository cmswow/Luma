using System.Runtime.InteropServices;
using System.Drawing.Drawing2D;

internal sealed partial class DesktopDock
{
    Launcher launcher;
    bool LauncherVisible=>launcher?.Visible==true;
    Task<List<App>> catalog;
    long catalogUntil;
    public void CloseLauncher(){launcher?.Close();}

    // Browsers and media players add bookkeeping arguments to their own shortcuts.
    // Treat those as the plain program so that its open windows still match.
    static string LaunchArguments(string text)=>string.Join(' ',(text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries)
        .Where(a=>!a.StartsWith("--source-shortcut-location=",StringComparison.OrdinalIgnoreCase)&&
            !a.StartsWith("/prefetch:",StringComparison.OrdinalIgnoreCase)));
    static App FromShortcut(string id,string name,string path,string arguments){
        string extra=LaunchArguments(arguments);
        // Squirrel: Update.exe --processStart name.exe starts the launcher beside it.
        const string start="--processStart ";
        if(extra.StartsWith(start,StringComparison.OrdinalIgnoreCase)&&Path.GetFileName(path).Equals("Update.exe",StringComparison.OrdinalIgnoreCase)){
            string file=extra[start.Length..].Trim('"');
            if(file.IndexOfAny(['\\','/',':','"'])<0&&file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)){
                file=Path.Combine(Path.GetDirectoryName(path),file);
                if(File.Exists(file)){path=file;extra="";}
            }
        }
        if(extra.Length>0)return IsShell(id)?new(ShellKey(id),name,-1,path,null,id):null;
        path=StableExe(path);
        return new("exe:"+path.ToUpperInvariant(),name,-1,path);
    }
    // Read the shell catalog on demand. Never persist it, titles, or search text.
    Task<List<App>> Installed(){
#if TEST
        if(catalogOnly)return Task.FromResult(new List<App>());
#endif
        if(catalog!=null&&(!catalog.IsCompleted||Environment.TickCount64<catalogUntil))return catalog;
        var pending=new TaskCompletionSource<List<App>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>{
            var list=new List<App>();
            object shell=null,folder=null,items=null;
            static void Release(object x){if(x!=null&&Marshal.IsComObject(x))Marshal.ReleaseComObject(x);}
            try{
                var type=Type.GetTypeFromProgID("Shell.Application");
                if(type==null)return;
                shell=Activator.CreateInstance(type);
                folder=((dynamic)shell).NameSpace("shell:AppsFolder");
                items=((dynamic)folder).Items();
                int n=((dynamic)items).Count;
                for(int i=0;i<n&&!disposed;i++){
                    object item=null;
                    try{
                        item=((dynamic)items).Item(i);
                        string name=((dynamic)item).Name;
                        string path=((dynamic)item).Path;
                        if(string.IsNullOrWhiteSpace(name)||name.Length>255||string.IsNullOrEmpty(path))continue;
                        int known=Array.FindIndex(targets,id=>id.Equals(path,StringComparison.OrdinalIgnoreCase));
                        if(known is >=2 and <=9){list.Add(BuiltIn(known));continue;}
                        if(IsPackage(path)){
                            list.Add(new("app:"+path.ToUpperInvariant(),name,-1,null,path));
                            continue;
                        }
                        string id=path;
                        if(!IsLocalExe(path)){
                            object target=((dynamic)item).ExtendedProperty("System.Link.TargetParsingPath");
                            if(target is not string file||!IsLocalExe(file))continue;
                            path=file;
                        }
                        if(new DriveInfo(path[..1]).DriveType is not (DriveType.Fixed or DriveType.Removable))continue;
                        if(!File.Exists(path))continue;
                        var app=FromShortcut(id,name,path,((dynamic)item).ExtendedProperty("System.Link.Arguments") as string);
                        if(app==null)continue;
                        int slot=app.Shell!=null?-1:Array.IndexOf(classes,Path.GetFileNameWithoutExtension(app.FilePath).ToLowerInvariant());
                        list.Add(slot>=2?BuiltIn(slot):app);
                    }catch(Exception){ /* An app may be uninstalled during enumeration. */ }
                    finally{Release(item);}
                }
            }catch(Exception){ /* Use pinned and running apps while Explorer is unavailable. */ }
            finally{
                Release(items);Release(folder);Release(shell);
                pending.TrySetResult(list.DistinctBy(a=>a.Key).OrderBy(a=>a.Label,StringComparer.CurrentCultureIgnoreCase).ToList());
            }
        }){IsBackground=true,Name="Luma app catalog"};
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        catalogUntil=Environment.TickCount64+45000;
        return catalog=pending.Task;
    }
    void OpenLauncher(Point pt,Action<App> pick){
        if(disposed)return;
        if(LauncherVisible){CloseLauncher();return;}
        Scan();
        var win=launcher=new Launcher(this,pt,pick);
        win.FormClosed+=(_,_)=>{
            if(launcher==win)launcher=null;
            nextScan=0;
        };
        win.Show();win.Activate();
    }

    sealed class Launcher:Form
    {
        readonly DesktopDock owner;
        readonly Action<App> pick;
        readonly TextBox query=new(){BorderStyle=BorderStyle.None,AccessibleName="앱 이름 검색",PlaceholderText="앱 이름 검색"};
        readonly ListBox rows=new(){BorderStyle=BorderStyle.None,IntegralHeight=false,DrawMode=DrawMode.OwnerDrawFixed,AccessibleName="앱 검색 결과"};
        readonly Label info=new(){AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
        readonly Label empty=new(){TextAlign=ContentAlignment.MiddleCenter};
        readonly List<App> results=new();
        List<App> installed;
        readonly Color surface,field,ink,accent,sub;
        readonly float z;
        readonly Font main,strong,small;
        int lastTop=-1;
        bool browsing,changing;
        int Px(int value)=>(int)Math.Round(value*z);
        public IEnumerable<App> VisibleIcons=>results.Skip(Math.Max(0,rows.TopIndex)).Take(12);
        public void RefreshIcons(){if(!IsDisposed)rows.Invalidate();}
        public Launcher(DesktopDock owner,Point anchor,Action<App> pick){
            this.owner=owner;this.pick=pick;
            Name="LumaLauncher";Text=pick==null?"Luma • 시작":"Luma • 앱 선택";
            AccessibleName=Text;
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
            TopMost=true;KeyPreview=true;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;
            var area=Screen.FromPoint(anchor).WorkingArea;
            z=Math.Clamp(Math.Min(DeviceDpi/96f,Math.Min((area.Width-18)/374f,(area.Height-20)/505f)),.58f,2.5f);
            Size=new(Px(374),Px(505));
            bool fromEdge=anchor.X<area.Left+area.Width/5||anchor.X>area.Right-area.Width/5;
            int x=anchor.X-(anchor.X>area.Left+area.Width/2?Width:0);
            int y=fromEdge&&pick!=null?anchor.Y-Height/2:anchor.Y-Height-Px(52);
            Location=new(Math.Clamp(x,area.Left+4,Math.Max(area.Left+4,area.Right-Width-4)),
                Math.Clamp(y,area.Top+4,Math.Max(area.Top+4,area.Bottom-Height-4)));
            var p=owner.prefs;
            bool light=p.Theme==1;
            surface=C(p.Theme switch{1=>0xe5f2fd,2=>0x151a21,3=>0x292143,_=>0x1b1c32});
            field=C(p.Theme switch{1=>0xffffff,2=>0x262d35,3=>0x3d3159,_=>0x2a2c46});
            ink=C(light?0x162644:0xfaf6ff);sub=C(light?0x475c75:0xbec3dd);
            accent=C(p.Accent);
            BackColor=surface;ForeColor=ink;
            main=new("Malgun Gothic",Px(14),FontStyle.Regular,GraphicsUnit.Pixel);
            strong=new("Malgun Gothic",Px(16),FontStyle.Bold,GraphicsUnit.Pixel);
            small=new("Malgun Gothic",Px(12),FontStyle.Regular,GraphicsUnit.Pixel);
            Font=main;
            using(var shape=Round(0,0,Width,Height,Px(20)))Region=new Region(shape);
            void Place(Control c,int a,int b,int w,int h){
                c.SetBounds(Px(a),Px(b),Px(w),Px(h));Controls.Add(c);
            }
            Button ButtonAt(string title,int a,int b,int w,Action call){
                var btn=new Button{Text=title,ForeColor=ink,BackColor=field,FlatStyle=FlatStyle.Flat,Font=small,Cursor=Cursors.Hand};
                btn.FlatAppearance.BorderSize=0;btn.Click+=(_,_)=>call();Place(btn,a,b,w,30);return btn;
            }
            Place(new Label{Text=pick==null?"앱 찾기":"고정할 앱 선택",Font=strong,TextAlign=ContentAlignment.MiddleLeft},46,12,210,32);
            ButtonAt("닫기",298,14,56,Close);
            query.PlaceholderText=pick==null?"설치된 앱과 실행 중인 앱 검색":"추가할 앱 이름 검색";
            query.BackColor=field;query.ForeColor=ink;query.Font=main;Place(query,31,65,312,25);
            info.Font=small;info.ForeColor=sub;Place(info,21,97,335,28);
            rows.BackColor=surface;rows.ForeColor=ink;rows.ItemHeight=Px(40);Place(rows,14,129,346,320);
            empty.ForeColor=sub;Place(empty,22,179,330,168);
            if(pick==null){
                ButtonAt("Windows 시작",18,458,117,()=>{Close();SendKeys.SendWait("^{ESC}");});
                ButtonAt("독 편집 · 테마",221,458,133,()=>{Close();owner.Customize();});
            }else ButtonAt("실행 파일 또는 바로 가기 선택…",18,458,336,Browse);
            rows.DrawItem+=PaintRow;
            rows.MouseDown+=(_,e)=>{
                int i=rows.IndexFromPoint(e.Location);
                if(i<0||i>=results.Count)return;
                if(pick==null&&(e.X>rows.ClientSize.Width-Px(64)||e.Button==MouseButtons.Right))Pin(i);
                else if(e.Button==MouseButtons.Left)Choose(i);
            };
            rows.MouseWheel+=(_,_)=>BeginInvoke((Action)UpdateIcons);
            rows.SelectedIndexChanged+=(_,_)=>{if(!changing)UpdateIcons();};
            query.TextChanged+=(_,_)=>Filter();
            Shown+=async (_,_)=>{
                Filter();query.Focus();
                var apps=await owner.Installed();
                if(!IsDisposed&&!owner.disposed){installed=apps;Filter();}
            };
            Deactivate+=(_,_)=>{if(!browsing&&!IsDisposed)Close();};
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            using var rim=Round(1,1,Width-2,Height-2,Px(20));
            using var edge=new Pen(Color.FromArgb(145,accent),1.4f*z);
            g.DrawPath(edge,rim);
            g.DrawIcon(owner.icon,new Rectangle(Px(19),Px(18),Px(20),Px(20)));
            using var searchBox=Round(Px(18),Px(54),Px(338),Px(40),Px(11));
            using var fill=new SolidBrush(field);g.FillPath(fill,searchBox);
        }
        void Filter(){
            int was=rows.SelectedIndex;
            string key=was>=0&&was<results.Count?results[was].Key:null;
            string q=query.Text.Trim();
            var seed=owner.prefs.Pins.Concat(owner.running).Concat(Enumerable.Range(2,8).Select(owner.BuiltIn));
            changing=true;rows.BeginUpdate();
            results.Clear();
            results.AddRange(seed.Concat(installed??[]).Where(a=>a.Launchable&&a.Slot is not (0 or 1)&&a.Label.Contains(q,StringComparison.CurrentCultureIgnoreCase)).DistinctBy(a=>a.Key));
            rows.Items.Clear();foreach(var a in results)rows.Items.Add(a.Label);
            if(results.Count>0)rows.SelectedIndex=Math.Max(0,results.FindIndex(a=>a.Key==key));
            rows.EndUpdate();changing=false;
            empty.Visible=results.Count==0;empty.Text=installed==null?"앱 목록을 읽고 있어요.":"일치하는 앱이 없습니다.";
            if(empty.Visible)empty.BringToFront();
            info.Text=installed==null?"설치된 앱을 찾고 있어요…":$"{results.Count}개 앱   ·   "+(pick==null?"오른쪽에서 하단 바에 고정":"선택하면 고정 목록에 추가합니다");
            lastTop=-1;UpdateIcons();
        }
        void UpdateIcons(){
            if(IsDisposed||Disposing||owner.disposed||changing||lastTop==rows.TopIndex)return;
            lastTop=rows.TopIndex;
            owner.SyncIcons(owner.prefs.Pins.Concat(owner.running).Concat(owner.designer?.DraftIcons??[]));
        }
        void PaintRow(object sender,DrawItemEventArgs e){
            if((uint)e.Index>=results.Count)return;
            var a=results[e.Index];var r=e.Bounds;var g=e.Graphics;
            bool selected=(e.State&DrawItemState.Selected)!=0;
            using var fill=new SolidBrush(selected?field:surface);
            g.FillRectangle(fill,r);
            var state=g.Save();g.TranslateTransform(r.Left+Px(23),r.Top+Px(20)-37*.72f*z);
            g.ScaleTransform(.72f*z,.72f*z);g.SmoothingMode=SmoothingMode.AntiAlias;
            owner.PaintItem(g,a,0,0,false,owner.prefs,0);
            g.Restore(state);
            var label=r;label.X+=Px(47);label.Width-=Px(120);
            const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g,a.Label,main,label,ink,flags);
            var action=r;action.X=r.Right-Px(68);action.Width=Px(62);
            string text=pick!=null?"추가":owner.Pinned(a)?"고정 해제":"고정";
            TextRenderer.DrawText(g,text,small,action,owner.Pinned(a)&&pick==null&&Contrast(owner.prefs.Accent)!=(owner.prefs.Theme==1?0x131527:0xffffff)?accent:sub,flags|TextFormatFlags.HorizontalCenter);
            if(!changing&&lastTop!=rows.TopIndex&&IsHandleCreated)BeginInvoke((Action)UpdateIcons);
        }
        void Browse(){
            browsing=true;
            using var dlg=new OpenFileDialog{CheckFileExists=true,RestoreDirectory=true,DereferenceLinks=false,Filter="앱과 바로 가기|*.exe;*.lnk"};
            try{
                if(dlg.ShowDialog(this)!=DialogResult.OK)return;
                var a=owner.SideFile(dlg.FileName);
                if(a==null){owner.notice("이 PC에서 실행할 수 있는 앱을 선택해 주세요.");return;}
                Close();pick(a);
            }finally{browsing=false;}
        }
        void Pin(int i){
            if(pick!=null||(uint)i>=results.Count)return;
            owner.TogglePin(results[i]);if(!IsDisposed)Filter();
        }
        void Choose(int i){
            if((uint)i>=results.Count)return;
            var a=results[i];Close();
            if(pick!=null)pick(a);else owner.Launch(a,true);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
            switch(keyData){
                case Keys.Escape:Close();return true;
                case Keys.Enter:Choose(rows.SelectedIndex);return true;
                case Keys.Control|Keys.P:Pin(rows.SelectedIndex);return true;
                case Keys.Up:case Keys.Down:
                    if(results.Count>0)rows.SelectedIndex=Math.Clamp(rows.SelectedIndex+(keyData==Keys.Down?1:-1),0,results.Count-1);
                    return true;
            }
            return base.ProcessCmdKey(ref msg,keyData);
        }
        protected override void Dispose(bool disposing){
            base.Dispose(disposing);
            if(disposing){main.Dispose();strong.Dispose();small.Dispose();}
        }
    }
}
