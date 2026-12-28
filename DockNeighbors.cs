using System.Runtime.InteropServices;

internal sealed partial class DesktopDock
{
    [StructLayout(LayoutKind.Sequential)]
    struct SurfaceBounds { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll",EntryPoint="GetWindowRect")]
    static extern bool SurfaceRect(nint window,out SurfaceBounds rect);
    long nextNeighborCheck;
    int otherBottom;
    internal bool OtherSideDock {get;private set;}
    public void UpdateNeighbors(){
        long now=Environment.TickCount64;
        if(nextNeighborCheck>now)return;
        nextNeighborCheck=now+1200;
        var area=Screen.PrimaryScreen.WorkingArea;
        static Rectangle Surface(string name){
            nint h=FindWindowExW(0,0,null,name);
            if(h==0||!IsWindowVisible(h)||IsIconic(h)||!SurfaceRect(h,out var r))return Rectangle.Empty;
            if(DwmGetWindowAttribute(h,14,out int hidden,4)==0&&hidden!=0)return Rectangle.Empty;
            return Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
        }
        // Read geometry only. Never change the other process or its preferences.
        var left=Surface("Halo 사이드 독");
        OtherSideDock=left.Height>0&&left.Left<=area.Left+64&&left.Right>=area.Left-120&&
            left.Bottom>area.Top&&left.Top<area.Bottom;
        var bottom=Surface("Halo 작업 표시줄");
        otherBottom=area.IntersectsWith(bottom)&&bottom.Bottom>=area.Bottom-120&&bottom.Top>=area.Bottom-area.Height/3
            ?Math.Max(0,area.Bottom-bottom.Top):0;
    }
    Rectangle BarWorkArea(){
        var area=Screen.PrimaryScreen.WorkingArea;
        area.Height-=Math.Min(otherBottom,area.Height/3);
        return area;
    }
    public bool SideAllowed(bool covered)=>!covered||(prefs.SideAutoHide||AboveApps)&&!FullscreenOnPrimary();
    public void ToggleAbove(){
        if(designer!=null){designer.Activate();return;}
        Commit(prefs with{AboveApps=!AboveApps});
    }
}
