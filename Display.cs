using System.Text.Json;

internal sealed partial class Studio
{
    Scene wallScene;
    DateTime deadline;
    DesktopDock dock;
    ToolStripMenuItem dockToggle;
    bool dockEnabled,sessionLocked,covered;
    int fps=15;
    bool trackPointer=true;
    string ResumeFile=>Path.Combine(data,"resume-station");
    void RememberDesktop(bool enabled){
        try{
            if(enabled)File.WriteAllText(ResumeFile,"coast-v2");
            else File.Delete(ResumeFile);
        }catch(Exception){Toast("다음 실행 설정을 저장할 수 없어요.");}
    }
    void SessionChanged(object sender,Microsoft.Win32.SessionSwitchEventArgs e){
        if(exiting||!IsHandleCreated)return;
        if(e.Reason is not (Microsoft.Win32.SessionSwitchReason.SessionLock or Microsoft.Win32.SessionSwitchReason.SessionUnlock))return;
        BeginInvoke((Action)(()=>{sessionLocked=e.Reason==Microsoft.Win32.SessionSwitchReason.SessionLock;idleTick=0;TickHost();}));
    }
    void ToggleDock(){
        dockEnabled=!dockEnabled;
        string f=Path.Combine(data,"hide-dock");
        try{if(dockEnabled)File.Delete(f);else File.WriteAllText(f,"off");}
        catch(IOException){Toast("앱 독 설정을 저장하지 못했어요.");}
        if(dockToggle!=null)dockToggle.Checked=dockEnabled;
        Post(new{type="dock",active=dockEnabled});
        if(!dockEnabled&&tray!=null&&WindowState==FormWindowState.Minimized)
            tray.ShowBalloonTip(3000,"하단 바를 숨겼어요","편집기 또는 트레이 메뉴의 ‘하단 작업 표시줄’로 다시 켤 수 있어요.",ToolTipIcon.Info);
        if(host!=null)SyncDock();
    }
    void SyncDock(){
        if(dock==null)return;
        try{
            dock.UpdateNeighbors();
            dock.Sync(dockEnabled&&!sessionLocked&&dock.BarAllowed(covered),frozen?0:fps);
            dock.SyncSide(!sessionLocked&&dock.SideAllowed(covered));
        }
        catch(Exception){
            dock.Dispose();dock=null;
            tray?.ShowBalloonTip(4000,"Luma","앱 독을 표시하지 못했어요. 배경은 계속 재생할 수 있어요.",ToolTipIcon.Info);
        }
    }
    void EnsureDock(){
        dock??=new DesktopDock(Icon,RestoreEditor,ToggleDock,ToggleFrozen,
            text=>WidgetNote(text),data,(theme,accent)=>{
                art.Theme=theme;art.Accent=accent;
                sign.RefreshArt();forecast.RefreshArt();PushWidgets();
                PushTheme();
            });
        dock.RefreshDockOptions=()=>{if(!exiting&&host!=null)SyncDock();};
    }
    void PushTheme(){
        if(art==null)return;
        var theme=new{type="theme",style=art.Theme,accent="#"+art.Accent.ToString("X6")};
        Post(theme);Send(display,theme);
    }
    void ToggleFrozen(){
        frozen=!frozen;freeze.Text=frozen?"배경 재생":"배경 일시정지";idleTick=0;TickHost();
    }
    async void Apply(JsonElement? config)
    {
        if(screen!=null && host?.Alive!=true)RemoveDisplay();
        applying=true;
        fps=config is JsonElement settings&&settings.TryGetProperty("fps",out var f)&&f.TryGetInt32(out var n)&&n is 15 or 24 or 30?n:15;
        wallScene=current with{project=config};
        Post(new{type="applying"});
        if(screen!=null && host?.Alive==true){
            Send(display,new{type="scene",scene=wallScene,id=0});
            deadline=DateTime.UtcNow.AddSeconds(12);
            return;
        }
        try {
            var bounds=Screen.PrimaryScreen.Bounds;
            screen=new Form{ FormBorderStyle=FormBorderStyle.None, StartPosition=FormStartPosition.Manual,
                Bounds=bounds,ShowInTaskbar=false,AutoScaleMode=AutoScaleMode.None,Text="Luma • 배경",BackColor=Color.Black };
            display=CreateView();
            screen.Controls.Add(display);
            var hwnd=screen.Handle;
            var h2=display.Handle;
            deadline=DateTime.UtcNow.AddSeconds(15);
            await Initialize(display,true);
        } catch { RemoveDisplay();Toast("배경 창을 만들지 못했어요."); }
    }
    void FinishAttach()
    {
        if(!applying||screen==null) return;
        applying=false;
#if TEST
        if(testingSurface) { ShowTestScreen(); return; }
#endif
        if(host==null){
            host=new WallpaperHost();
            if(!host.Attach(screen,out var reason)) { RemoveDisplay();Toast(reason);return; }
            var menu=new ContextMenuStrip();
            var state=new ToolStripMenuItem{Enabled=false};
            menu.Items.Add(state);
            menu.Opening+=(_,_)=>state.Text=covered?"다른 창이 바탕화면을 가려 위젯이 숨겨졌어요":
                wallScene?.key!="coast-v2"?"음악과 날씨는 하늘고래역 C에서 표시돼요":
                !opts.Music?"음악 표지판이 꺼져 있어요":frozen?"배경 일시정지 중":"하늘고래역 C 적용 중";
            menu.Items.Add("편집기 열기",null,(_,_)=>RestoreEditor());
            freeze=new ToolStripMenuItem("배경 일시정지");
            freeze.Click+=(_,_)=>ToggleFrozen();
            menu.Items.Add(freeze);
            dockToggle=new ToolStripMenuItem("하단 작업 표시줄"){Checked=dockEnabled};
            dockToggle.Click+=(_,_)=>ToggleDock();
            menu.Items.Add(dockToggle);
            var side=new ToolStripMenuItem("사이드 독 표시");
            var autoHide=new ToolStripMenuItem("사이드 독 자동 숨김");
            var above=new ToolStripMenuItem("하단 바를 다른 창 위에 표시");
            side.Click+=(_,_)=>{EnsureDock();dock.ToggleSide();};
            autoHide.Click+=(_,_)=>{EnsureDock();dock.ToggleSideAutoHide();};
            above.Click+=(_,_)=>{EnsureDock();dock.ToggleAbove();};
            menu.Items.AddRange(new ToolStripItem[]{side,autoHide,above});
            var quick=new ToolStripMenuItem("사이드 독 앱 열기");
            quick.DropDownOpening+=(_,_)=>{EnsureDock();dock.FillSideMenu(quick);};
            quick.DropDownItems.Add("앱 추가…");
            menu.Items.Add(quick);
            menu.Opening+=(_,_)=>{
                EnsureDock();side.Checked=dock.SideEnabled;quick.Enabled=dock.SideEnabled;
                side.Text=dock.OtherSideDock?"사이드 독 표시 (오른쪽)":"사이드 독 표시 (왼쪽)";
                autoHide.Enabled=dock.SideEnabled;autoHide.Checked=dock.SideAutoHide;
                above.Checked=dock.AboveApps;
            };
            AddWidgetTray(menu);
            EnsureDock();
            menu.Items.Add("독 편집 및 테마…",null,(_,_)=>{EnsureDock();dock.Customize();});
            var apps=new ToolStripMenuItem("앱 열기");
            dock.FillMenu(apps);menu.Items.Add(apps);
            menu.Items.Add("배경 해제",null,(_,_)=>{RememberDesktop(false); RemoveDisplay(); RestoreEditor();});
            menu.Items.Add("Luma 종료",null,(_,_)=>Close());
            tray=new NotifyIcon{Text="Luma • "+wallScene.name[..Math.Min(45,wallScene.name.Length)],Icon=Icon,ContextMenuStrip=menu,Visible=true};
            tray.DoubleClick+=(_,_)=>RestoreEditor();
            tray.ShowBalloonTip(5000,"기본 모니터에 Luma를 적용했어요","작업 표시줄에서 편집기를 다시 열 수 있어요. 이 아이콘을 우클릭하면 배경을 해제할 수 있어요.",ToolTipIcon.Info);
        }
        screen.Text="Luma • 배경 · "+fps+" FPS";
        trackPointer=wallScene.project is JsonElement settings&&settings.TryGetProperty("depth",out var depth)&&depth.GetDouble()>0;
        frozen=false;
        lastMouse=new(int.MinValue,int.MinValue);
        covered=host.Covered;
        idleTick=0;
        SyncDock();
        tray.Text="Luma • "+wallScene.name[..Math.Min(45,wallScene.name.Length)];
        freeze.Text="배경 일시정지";
        lastPause=null;
        Post(new{type="applied",active=true});
        WindowState=FormWindowState.Minimized;
        RememberDesktop(wallScene.key=="coast-v2");
        SyncWidgets();
    }
    void RestoreEditor() { WindowState=FormWindowState.Normal;Show();WakeEditor();Activate(); }
    void RemoveDisplay()
    {
        applying=false;
        var old=screen;
        if(exiting){dock?.Dispose();dock=null;}else{
            dock?.Sync(false,fps);dock?.SyncSide(false);dock?.CloseLauncher();
        }
        dockToggle=null;
        screen=null; display=null;
        showSign=null;showWeather=null;
        if(widgetsReady){sign.Hide();forecast.Hide();waveTime.Stop();}
        host?.Dispose(); host=null;
        old?.Dispose();
        if(tray!=null){ tray.Visible=false; tray.ContextMenuStrip?.Dispose();tray.Dispose();tray=null; }
        lastPause=null;
        if(!exiting) {
            launchToDesktop=false;
            if(WindowState==FormWindowState.Minimized||editor==null)RestoreEditor();
            Post(new{type="applied",active=false});
        }
    }
    void TickHost()
    {
        if(exiting) return;
        bool hidden=WindowState==FormWindowState.Minimized || !Visible||sessionLocked;
        if(lastHidden!=hidden&&editor?.CoreWebView2!=null) {
            Post(new{type="idle",paused=hidden}); lastHidden=hidden;
            if(!hidden){PushWidgets();PushTheme();}
            try {
                editor.CoreWebView2.MemoryUsageTargetLevel=hidden?
                    Microsoft.Web.WebView2.Core.CoreWebView2MemoryUsageTargetLevel.Low :
                    Microsoft.Web.WebView2.Core.CoreWebView2MemoryUsageTargetLevel.Normal;
            } catch(Exception e) when (e is NotImplementedException or InvalidOperationException or System.Runtime.InteropServices.COMException) {}
        }
        if(applying && DateTime.UtcNow>deadline){ RemoveDisplay(); Toast("배경 준비 시간이 초과됐어요.");return; }
        if(screen==null||host==null) {watch.Interval=320;if(!hidden&&idleTick++%8==0)SyncWidgets();return;}
        if(idleTick++%4==0 || lastPause==null||lastPause==true){
            if(!host.Alive) { RemoveDisplay(); RestoreEditor();Toast("화면 구성이 바뀌어 배경을 해제했어요. 다시 적용할 수 있어요.");return; }
            covered=!sessionLocked&&(host.Covered||(!hidden&&WindowState==FormWindowState.Maximized&&
                Screen.FromHandle(Handle).Primary));
            SyncDock();
            SyncWidgets();
            bool idle=frozen||covered||sessionLocked;
            int period=sessionLocked?2000:idle?600:140;
            if(watch.Interval!=period)watch.Interval=period;
            if(lastPause!=idle) {Send(display,new{type="idle",paused=idle});lastPause=idle;}
        }
        if(lastPause==true||sessionLocked||!trackPointer) return;
        var p=Cursor.Position;
        if(p!=lastMouse){
            lastMouse=p; var r=Screen.PrimaryScreen.Bounds;
            double x=r.Contains(p)?(p.X-r.X)*2d/r.Width-1:0;
            double y=r.Contains(p)?(p.Y-r.Y)*2d/r.Height-1:0;
            Send(display,new{type="mouse",x,y});
        }
    }
}
