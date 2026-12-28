#if TEST
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
internal sealed partial class DesktopDock{
    readonly HashSet<nint> testHandles=new();
    [DllImport("user32.dll")]static extern bool PostMessageW(nint h,int m,nint w,nint l);
    void Catalog(){
        using var preview=new Preview();
        using var sheet=new Bitmap(2200,860);
        using var g=Graphics.FromImage(sheet);
        g.Clear(C(0x131523));g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        for(int k=0;k<4;k++){
            var set=DefaultSettings() with{Theme=k,Accent=accents[k]};
            var state=g.Save();
            g.TranslateTransform(36+k%2*1080,14+k/2*415);
            using(var ink=new SolidBrush(C(accents[k])))g.FillEllipse(ink,4,28,17,17);
            using(var font=new Font("Malgun Gothic",26,FontStyle.Bold,GraphicsUnit.Pixel))g.DrawString(titles[k],font,Brushes.White,34,17);
            g.TranslateTransform(0,73);
            using(var clip=Round(0,0,1048,271,20))g.SetClip(clip);
            preview.Render(this,g,set,1048,271);
            g.Restore(state);
        }
        using var note=new Font("Malgun Gothic",19,FontStyle.Regular,GraphicsUnit.Pixel);
        using var muted=new SolidBrush(C(0xa3a7c5));
        g.DrawString("Luma     /     테마 미리보기     ·     날씨와 재생 정보는 예시입니다.",note,muted,37,800);
        sheet.Save(Path.Combine(AppContext.BaseDirectory,"Themes.png"),ImageFormat.Png);
    }
    public async Task CheckTasks(Action<string> log){
        void Check(bool ok,string name){log(name+" "+ok);if(!ok)throw new InvalidOperationException(name);}
        void Tick(){nextScan=0;Sync(true,15);}
        int Xy(){
            int i=Array.FindIndex(visible,a=>a.Key=="fixture");
            if(i<0)throw new InvalidOperationException("Fixture missing");
            float scale=(float)center.Width/Units(visible.Length,split);
            return (int)((48+65*i+(split>0&&i>=split?13:0))*scale)+((center.Height/2)<<16);
        }
        async Task Tap(){
            int xy=Xy();
            PostMessageW(center.Handle,0x200,0,xy);PostMessageW(center.Handle,0x201,1,xy);
            await Task.Delay(55);
            PostMessageW(center.Handle,0x202,0,xy);await Task.Delay(330);
        }
        void Click(string label){
            var b=designer.Controls.OfType<Button>().Single(b=>b.Text==label);
            b.PerformClick();
        }
        prefs=DefaultSettings();
        Catalog();
        foreach(int w in new[]{640,800,1024,1280,1920,2560,3840})foreach(int count in new[]{1,10,22,33,54,105})foreach(int zoom in new[]{75,100,125}){
            var f=Fit(w,count,2,zoom);
            int r=f.side?(int)((StatusUnits+8)*Math.Clamp(w/1610f,.70f,1.55f)):0;
            var half=Units(f.count,2)*f.scale/2;
            if(f.mid-half<0||f.mid+half>w-r||f.count<1)throw new Exception("fit "+w);
        }
        log("FIT 126 layouts");
        Tick();await Task.Delay(650);Tick();
        log($"LIVE groups={running.Count} eligible={windows.Count} icons={pictures.Count(p=>p.Value.Image!=null)}");
        File.Copy(Path.Combine(AppContext.BaseDirectory,"dock.png"),Path.Combine(AppContext.BaseDirectory,"observed.png"),true);
        prefTemp();
        void prefTemp(){if(!Commit(prefs with{Pins=Enumerable.Range(0,55).Select(i=>new App("v"+i,"Virtual "+i)).ToArray()}))throw new Exception();}
        ShowSwitcher(new Point(460,350),more:true);
        Check(visible.Length-1+overflow.Length==55+running.Count&&popup.Items.Count>overflow.Length,"OVERFLOW");
        popup.Close();Commit(DefaultSettings());
        Customize();await Task.Delay(380);
        using(var image=new Bitmap(designer.Width,designer.Height)){
            designer.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
            image.Save(Path.Combine(AppContext.BaseDirectory,"Designer.png"),ImageFormat.Png);
        }
        Click("↓ 아래로");Click("고정 해제");Click("오로라");Click("저장");
        await Task.Delay(350);
        var result=ReadSettings();
        Check(result.Pins.Length==9&&result.Pins[0].Slot==1&&result.Theme==3&&result.Accent==accents[3],"SAVE / LOAD");
        Customize();Click("초기화");Click("차콜");Click("취소");Check(prefs.Theme==3&&prefs.Pins.Length==9,"CANCEL");
        var sampleApp=running.FirstOrDefault(a=>a.Slot<0&&a.Launchable);
        if(sampleApp!=null){
            TogglePin(sampleApp);Tick();
            Check(ReadSettings().Pins.Last().Key==sampleApp.Key&&visible.Count(a=>a.Key==sampleApp.Key)==1,"PIN / MERGE");
            TogglePin(sampleApp);Tick();
            Check(!Pinned(sampleApp)&&visible.Count(a=>a.Key==sampleApp.Key)==1,"UNPIN / RETAIN");
        }
        Commit(DefaultSettings());Tick();
        using var a=new Form{Text="Fixture A",StartPosition=FormStartPosition.Manual,Bounds=new Rectangle(100,120,230,100)};
        using var b=new Form{Text="Fixture B",StartPosition=FormStartPosition.Manual,Bounds=new Rectangle(100,240,230,100)};
        testHandles.Add(a.Handle);testHandles.Add(b.Handle);
        a.Show();a.Activate();await Task.Delay(240);Tick();
        Check(windows.Count(e=>e.App.Key=="fixture")==1,"SINGLE");
        var before=GetForegroundWindow()==a.Handle;log("FOREGROUND "+before);
        if(before){await Tap();Check(IsIconic(a.Handle),"MINIMIZE");}
        else{
            ActivateEntry(windows.Single(e=>e.Handle==a.Handle),a.Handle);
            await Task.Delay(310);
            Check(IsIconic(a.Handle),"MINIMIZE (simulated foreground)");
        }
        Tick();Check(visible.Any(v=>v.Key=="fixture"),"RETAIN");
        await Tap();Check(!IsIconic(a.Handle),"RESTORE");
        b.Show();await Task.Delay(200);Tick();
        Check(counts["fixture"]==2&&visible.Count(a=>a.Key=="fixture")==1,"GROUP");
        await Tap();Check(popup.Visible&&popup.Items.Cast<ToolStripItem>().Count(i=>i.Text.StartsWith("Fixture"))==2,"PICKER");
        b.Close();popup.Close();Tick();
        int pos=Xy();PostMessageW(center.Handle,0x201,1,pos);await Task.Delay(40);a.Close();Tick();
        PostMessageW(center.Handle,0x202,0,pos);await Task.Delay(100);
        Check(visible.All(a=>a.Key!="fixture")&&!pictures.ContainsKey("fixture"),"CLOSE AFTER PRESS");
        Sync(false,15);
    }
}
#endif
