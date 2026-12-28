using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

/// <summary>Owns only the temporary relationship between a dedicated Form and Explorer.
/// Use from the UI thread. The caller owns and disposes the Form.</summary>
public sealed class WallpaperHost : IDisposable
{
    private const int Style = -16, ExStyle = -20;
    private const int Child = 0x40000000, Popup = unchecked((int)0x80000000);
    private const int Layered = 0x80000, NoRedirection = 0x200000;
    private const int NoActivate = 0x08000000, ToolWindow = 0x80, Transparent = 0x20;
    private const uint Next = 2, FirstChild = 5, NoFocus = 0x10, Reframe = 0x20, Show = 0x40;
    private Form? surface;
    private nint hwnd, shell, parent, icons, wallpaper;
    private int originalStyle, originalExStyle;
    private Rectangle primary;
    private bool raised, disposed;
    private nint lastFront,coveringWindow;
    private Rectangle lastWork;
    private long nextBackgroundCheck;

    public bool Alive => surface is { IsDisposed: false, IsHandleCreated: true } &&
        hwnd != 0 && surface.Handle == hwnd && GetShellWindow() == shell &&
        IsWindowVisible(hwnd) && IsChild(parent, hwnd) && IsWindow(icons) && IsWindow(wallpaper) &&
        Screen.PrimaryScreen?.Bounds == primary && (!raised ||
            (Follows(icons, hwnd) && Follows(hwnd, wallpaper)));

    // A maximized window covers the work area even with its title bar and the
    // system taskbar visible. Focus can be on a different monitor.
    public bool Covered
    {
        get
        {
            if (hwnd == 0) return false;
            var work=Screen.PrimaryScreen.WorkingArea;
            var front=GetForegroundWindow();
            // A borderless full-screen application may lose focus to another display.
            // Validate the cached window before walking the z-order again.
            if(Covers(front,work)){coveringWindow=front;return true;}
            if(coveringWindow!=0&&coveringWindow!=front&&Covers(coveringWindow,work))return true;
            if(coveringWindow==0&&lastFront==front&&work==lastWork&&Environment.TickCount64<nextBackgroundCheck)return false;
            coveringWindow=0;
            lastFront=front;lastWork=work;nextBackgroundCheck=Environment.TickCount64+1750;
            nint h=GetTopWindow(0);
            for(int i=0;h!=0&&i<512&&h!=shell;i++,h=GetWindow(h,Next)){
                if(h==front||!IsWindowVisible(h)||IsIconic(h))continue;
                if(!IsZoomed(h)&&(!GetWindowRect(h,out var rect)||rect.Left>work.Left+2||
                    rect.Top>work.Top+2||rect.Right<work.Right-2||rect.Bottom<work.Bottom-2))continue;
                if(Covers(h,work)){coveringWindow=h;return true;}
            }
            return false;
        }
    }
    private static bool Covers(nint h,Rectangle work){
        if(h==0||!IsWindowVisible(h)||IsIconic(h)||ProcessOf(h)==Environment.ProcessId ||
            (GetWindowLongW(h,ExStyle)&(Transparent|NoActivate))!=0)return false;
        if(ClassOf(h) is "Progman" or "WorkerW" or "SmoothShell" or "XamlExplorerHostIslandWindow" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")return false;
        if(DwmGetWindowAttribute(h,14,out int cloaked,4)==0&&cloaked!=0)return false;
        if(Frame(h,9,out Rect r,16)!=0&&!GetWindowRect(h,out r))return false;
        return r.Left<=work.Left+2&&r.Top<=work.Top+2&&r.Right>=work.Right-2&&r.Bottom>=work.Bottom-2;
    }
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]private static extern int Frame(nint h,int attr,out Rect r,int size);
    [DllImport("user32.dll")]private static extern bool IsZoomed(nint h);

    public bool Attach(Form surface, out string reason)
    {
        reason = "";
        if (disposed || hwnd != 0 || surface == null || surface.IsDisposed || surface.InvokeRequired ||
            !surface.TopLevel || surface.Owner != null || surface.FormBorderStyle != FormBorderStyle.None)
        {
            reason = "배경 전용 창을 준비할 수 없어요. 미리보기로 돌아가 다시 시도해 주세요.";
            return false;
        }
        try
        {
            primary = Screen.PrimaryScreen?.Bounds ?? Rectangle.Empty;
            shell = GetShellWindow();
            if (primary.IsEmpty || shell == 0 || ClassOf(shell) != "Progman" || ProcessOf(shell) == 0)
                return Failed(out reason, "Windows 바탕화면을 찾을 수 없어요.");

            // Windows 11 can already have a raised desktop. Only request a split
            // when the user explicitly applies and no existing layer is available.
            if (!Locate())
            {
                if (ForeignLayer(shell)) return Failed(out reason, Conflict);
                SendMessageTimeoutW(shell, 0x052C, 0xD, 0, 0x0002, 700, out _);
                if (!Locate())
                {
                    SendMessageTimeoutW(shell, 0x052C, 0xD, 1, 0x0002, 700, out _);
                    if (!Locate()) return Failed(out reason, "이 바탕화면에서는 아이콘 뒤에 배경을 표시할 수 없어요.");
                }
            }
            if (ForeignLayer(parent) || (raised && ForeignLayer(wallpaper))) return Failed(out reason, Conflict);
            Point pt = primary.Location;
            if (!ScreenToClient(parent, ref pt) || !GetClientRect(parent, out var area) ||
                pt.X < 0 || pt.Y < 0 || pt.X + primary.Width > area.Right || pt.Y + primary.Height > area.Bottom)
                return Failed(out reason, "기본 모니터의 바탕화면 위치를 확인하지 못했어요.");

            nint handle = surface.Handle;
            if (ProcessOf(handle) != Environment.ProcessId) return Failed(out reason, "배경 창이 닫혔어요.");
            originalStyle = GetWindowLongW(handle, Style);
            originalExStyle = GetWindowLongW(handle, ExStyle);
            if ((originalStyle & Child) != 0) return Failed(out reason, "이미 사용 중인 창이에요.");
            this.surface = surface;
            hwnd = handle;
            int ex = (originalExStyle & ~(0x40000 | 0x8 | NoRedirection)) | NoActivate | ToolWindow | Transparent;
            if (raised) ex |= Layered;
            if (!WriteStyle(Style, (originalStyle & ~Popup) | Child) || !WriteStyle(ExStyle, ex))
                return Failed(out reason, "배경 창의 표시 방식을 변경하지 못했어요.");
            // A previous top-level parent may be null even on success.
            SetParent(hwnd, parent);
            if (!IsChild(parent, hwnd) || (raised && !SetLayeredWindowAttributes(hwnd, 0, 255, 2)))
                return Failed(out reason, "Windows가 배경 창을 연결하지 못했어요.");
            surface.Visible = true;
            if (surface.Handle != hwnd ||
                !SetWindowPos(hwnd, raised ? icons : 0, pt.X, pt.Y, primary.Width, primary.Height,
                              NoFocus | Reframe | Show) || !Alive)
                return Failed(out reason, "아이콘 뒤의 배경 위치를 확인하지 못해 적용을 취소했어요.");
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return Failed(out reason, "바탕화면 연결이 끊어졌어요. 잠시 후 다시 시도해 주세요.");
        }
    }

    private const string Conflict = "다른 배경 프로그램이 기본 화면을 사용 중이에요. 기존 배경을 유지했어요.";

    private bool Locate()
    {
        uint explorer = ProcessOf(shell);
        if (explorer == 0 || GetShellWindow() != shell) return false;
        icons = FindWindowExW(shell, 0, "SHELLDLL_DefView", null);
        raised = (GetWindowLongW(shell, ExStyle) & NoRedirection) != 0;
        if (raised)
        {
            if (icons == 0 || (GetWindowLongW(icons, ExStyle) & Layered) == 0) return false;
            parent = shell;
            wallpaper = FindWindowExW(shell, icons, "WorkerW", null);
            return wallpaper != 0 && ProcessOf(icons) == explorer && ProcessOf(wallpaper) == explorer &&
                IsWindowVisible(wallpaper);
        }
        // In the older split layout the shell's wallpaper is the top-level
        // WorkerW immediately behind the container that owns the icon view.
        nint window = GetTopWindow(0);
        for (int count = 0; window != 0 && count < 2048; count++, window = GetWindow(window, Next))
        {
            if (ProcessOf(window) != explorer || (window != shell && ClassOf(window) != "WorkerW")) continue;
            nint view = FindWindowExW(window, 0, "SHELLDLL_DefView", null);
            if (view == 0 || ProcessOf(view) != explorer) continue;
            nint next = FindWindowExW(0, window, "WorkerW", null);
            if (next == 0 || !IsWindowVisible(next) || ProcessOf(next) != explorer ||
                FindWindowExW(next, 0, "SHELLDLL_DefView", null) != 0) continue;
            icons = view;
            parent = wallpaper = next;
            return true;
        }
        return false;
    }

    private bool ForeignLayer(nint root)
    {
        uint explorer = ProcessOf(shell);
        nint node = GetWindow(root, FirstChild);
        for (int i = 0; node != 0 && i < 256; i++, node = GetWindow(node, Next))
        {
            if (!IsWindowVisible(node) || ProcessOf(node) == explorer || !GetWindowRect(node, out var rect)) continue;
            if (Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom).IntersectsWith(primary)) return true;
        }
        return false;
    }

    private static bool Follows(nint start, nint target)
    {
        for (int i = 0; start != 0 && i < 256; i++)
        {
            start = GetWindow(start, Next);
            if (start == target) return true;
        }
        return false;
    }

    private bool WriteStyle(int index, int value) =>
        SetWindowLongW(hwnd, index, value) != 0 || Marshal.GetLastPInvokeError() == 0;

    private static uint ProcessOf(nint h) { GetWindowThreadProcessId(h, out var pid); return pid; }
    private static string ClassOf(nint h)
    {
        var name = new StringBuilder(128);
        GetClassNameW(h, name, name.Capacity);
        return name.ToString();
    }

    private bool Failed(out string reason, string text) { reason = text; Unpin(); return false; }

    private void Unpin()
    {
        var f = surface;
        var h = hwnd;
        surface = null;
        hwnd = 0;
        if (h == 0 || f is not { IsDisposed: false, IsHandleCreated: true } ||
            f.Handle != h || ProcessOf(h) != Environment.ProcessId) return;
        f.Hide();
        if (!IsWindow(h) || ProcessOf(h) != Environment.ProcessId) return;
        if (IsChild(parent, h)) SetParent(h, 0);
        SetWindowLongW(h, Style, originalStyle & ~0x10000000);
        SetWindowLongW(h, ExStyle, originalExStyle);
    }

    public void Dispose() { disposed = true; Unpin(); }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint GetTopWindow(nint parent);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint handle, uint cmd);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint handle);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint handle);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint handle);
    [DllImport("user32.dll")] private static extern bool IsChild(nint parent, nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(nint window, ref Point point);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint window, ref Point point);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, uint attr, out int value, int size);
    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint handle, StringBuilder name, int length);
    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern nint FindWindowExW(nint parent, nint after, string className, string? title);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern int GetWindowLongW(nint h, int index);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)] private static extern int SetWindowLongW(nint h, int index, int value);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern nint SendMessageTimeoutW(nint h, uint msg, nint w, nint l, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll")] private static extern nint SetParent(nint child, nint parent);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(nint h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int height, uint flags);
}
