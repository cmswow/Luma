#if TEST
using System.Runtime.InteropServices;
using System.Drawing.Imaging;

internal sealed partial class DesktopDock
{
    bool catalogOnly;
    [DllImport("user32.dll",EntryPoint="SendMessageW")]
    static extern nint InputDock(nint h,int msg,nint key,nint xy);
    public async Task CheckLaunchers(Action<string> log){
        void Assert(bool pass,string feature){
            log(feature+" "+pass);
            if(!pass)throw new InvalidOperationException(feature);
        }
        var root=AppContext.BaseDirectory;
        void Snapshot(string file,Form f){
            using var bitmap=new Bitmap(f.Width,f.Height);
            f.DrawToBitmap(bitmap,new Rectangle(Point.Empty,f.Size));
            bitmap.Save(Path.Combine(root,file+".png"),ImageFormat.Png);
        }
        void Export(string file){
            File.Copy(Path.Combine(root,file+".png"),Path.Combine(root,"public-"+file+".png"),true);
        }
        static int Coord(double x,double y)=>(ushort)(int)Math.Round(x)+((int)Math.Round(y)<<16);
        static void Gesture(Form bar,int from,int to,bool cancel=false){
            InputDock(bar.Handle,0x201,1,from);
            InputDock(bar.Handle,0x200,1,to);
            if(cancel)InputDock(bar.Handle,0x100,(int)Keys.Escape,0);
            InputDock(bar.Handle,0x202,0,to);
        }
        var old=DefaultSettings();
        File.WriteAllText(prefFile,System.Text.Json.JsonSerializer.Serialize(new{old.Pins,Theme=2,Size=95,Opacity=77,Accent=0xabcde0}));
        prefs=ReadSettings();
        Assert(prefs.Theme==2&&prefs.Size==95&&prefs.Opacity==77&&prefs.Accent==0xabcde0&&
            prefs.Pins.Length==10&&SideEnabled&&SideAutoHide&&SidePins.Length>0,"MIGRATE 0.6");
        catalogOnly=true;
        Commit(DefaultSettings() with{SideAutoHide=false});
        Sync(true,15);SyncSide(true);await Task.Delay(300);
        center.PaintBar();status.PaintBar();
        Assert(visible.Length==10&&running.Count==0&&!sideLauncher.Bounds.IntersectsWith(center.Bounds),"DEMO ISOLATED");
        Export("side");Export("island");Export("dock");
        log("GEOMETRY "+center.Bounds+" "+status.Bounds+" "+sideLauncher.Bounds);
        OpenLauncher(new(280,600),null);await Task.Delay(280);
        Assert(LauncherVisible,"START");
        Snapshot("public-launcher",launcher);
        CloseLauncher();
        int Pos(int i){
            double scale=center.Width/(double)Units(visible.Length,split);
            return Coord((48+65*i+(split>0&&i>=split?13:0))*scale,center.Height/2);
        }
        Gesture(center,Pos(2),Pos(5),true);
        Assert(ReadSettings().Pins[2].Slot==2,"BAR ESC");
        Gesture(center,Pos(2),Pos(5));
        Assert(ReadSettings().Pins[5].Slot==2,"BAR ORDER SAVED");
        Gesture(center,Pos(5),Coord(-80,40));
        Assert(ReadSettings().Pins[5].Slot==2,"BAR OUTSIDE");
        int At(int y)=>Coord(sideLauncher.Width/2,y*sideLauncher.Width/84d);
        Gesture(sideLauncher,At(45),At(184),true);
        Assert(SidePins[0].Slot==2,"SIDE ESC");
        Gesture(sideLauncher,At(45),At(184));
        Assert(ReadSettings().SidePins?[2].Slot==2&&ReadSettings().Pins[5].Slot==2,"SIDE ORDER SAVED");
        int plus=At(16+SidePins.Length*58+31);
        Gesture(sideLauncher,plus,plus);
        await Task.Delay(360);
        Assert(LauncherVisible,"SIDE ADD");
        var query=launcher.Controls.OfType<TextBox>().Single();
        query.Text="Outlook";
        var list=launcher.Controls.OfType<ListBox>().Single();
        Assert(list.Items.Count==1&&list.SelectedIndex==0,"SEARCH");
        PostMessageW(query.Handle,0x100,(int)Keys.Return,0);
        await Task.Delay(400);
        Assert(!LauncherVisible&&SidePins.Last().Slot==4,"ENTER PICK");
        var saved=ReadSettings();
        Assert(saved.SidePins.Length==6&&saved.Pins[5].Slot==2&&saved.Order.Length==10,"PERSISTENCE");
        var mixed=new List<string>{"pin:2","pin:6","pin:8","pin:4"};
        Assert(MoveTaskbarItem(mixed,["pin:2","pin:8","pin:4"],2,0)&&
            mixed.SequenceEqual(["pin:4","pin:6","pin:2","pin:8"]),"CLOSED SLOT");
        using(var m=new ToolStripMenuItem()){
            FillSideMenu(m);FillSideMenu(m);
            Assert(m.DropDownItems.Count==SidePins.Length+2,"KEYBOARD MENU");
        }
        ToggleSide();Assert(!sideLauncher.Visible&&center.Visible,"INDEPENDENT");
        ToggleSide();ToggleSideAutoHide();SyncSide(true);
        await Task.Delay(2500);SyncSide(true);await Task.Delay(250);
        if(!sideLauncher.Bounds.Contains(Cursor.Position))Assert(sideLauncher.Width<=8,"AUTOHIDE");
        Sync(false,15);SyncSide(false);
        Assert(!center.Visible&&!status.Visible&&!sideLauncher.Visible,"HIDE");
        catalogOnly=false;
        var items=await Installed().WaitAsync(TimeSpan.FromSeconds(15));
        log("INSTALLED "+items.Count);
        Assert(items.Count>0&&items.All(a=>a.Launchable),"LOCAL CATALOG");
        Commit(DefaultSettings());
    }
}
#endif
