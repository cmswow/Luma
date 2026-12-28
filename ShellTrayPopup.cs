using System;
using System.Drawing;
using Point = System.Drawing.Point;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

// Let Explorer present its own notification overflow, including each app's native context menu.
internal static class ShellTrayPopup
{
    const string Bridge = "Windows.UI.Composition.DesktopWindowContentBridge";

    static AutomationElement? Chevron(nint parent, bool modern)
    {
        if (parent == 0) return null;
        var names = new OrCondition(
            new PropertyCondition(AutomationElement.NameProperty, "숨겨진 아이콘 표시"),
            new PropertyCondition(AutomationElement.NameProperty, "숨겨진 아이콘 표시 숨기기"),
            new PropertyCondition(AutomationElement.NameProperty, "숨겨진 아이콘 숨기기"),
            new PropertyCondition(AutomationElement.NameProperty, "Show hidden icons"),
            new PropertyCondition(AutomationElement.NameProperty, "Hide Show hidden icons"),
            new PropertyCondition(AutomationElement.NameProperty, "Hide hidden icons"));
        var target = new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new PropertyCondition(AutomationElement.ClassNameProperty, modern ? "SystemTray.NormalButton" : "Button"),
            new PropertyCondition(AutomationElement.AutomationIdProperty, modern ? "SystemTrayIcon" : "1502"),
            names);
        var matches = AutomationElement.FromHandle(parent).FindAll(TreeScope.Descendants, target);
        return matches.Count == 1 ? matches[0] : null;
    }

    internal readonly record struct Anchor(int CenterX, int BarTop, int Gap, Rectangle WorkArea)
    {
        public Point Position(int width, int height)
        {
            int right = Math.Max(WorkArea.Left, WorkArea.Right - width);
            int bottom = Math.Max(WorkArea.Top, WorkArea.Bottom - height);
            return new Point(Math.Clamp(CenterX - width / 2, WorkArea.Left, right),
                Math.Clamp(BarTop - Gap - height, WorkArea.Top, bottom));
        }
    }

    internal readonly record struct Native(nint Window, uint ShellPid, bool Xaml);

    // The WinUI host includes an invisible composition margin. A grid of 40-DIP
    // buttons starts 17 DIPs from the HWND but only 4 DIPs from the painted card.
    // Match both axes before applying this metric. Classic Explorer and unfamiliar
    // layouts retain their native bounds. A short last row does not shrink the card.
    internal static Rectangle Panel(Rectangle host, bool xaml, uint dpi)
    {
        if (!xaml || dpi == 0) return host;
        double scale = dpi / 96d;
        int Margin(int span)
        {
            double cells = Math.Round((span / scale - 34) / 40);
            if (cells < 1 || Math.Abs(span - (40 * cells + 34) * scale) > 2) return 0;
            return (int)Math.Round((span - (40 * cells + 8) * scale) / 2, MidpointRounding.AwayFromZero);
        }
        int x = Margin(host.Width), y = Margin(host.Height);
        return x > 0 && y > 0 ? Rectangle.Inflate(host, -x, -y) : host;
    }

    static nint Popup(uint shellPid)
    {
        bool Owned(nint hwnd) => hwnd != 0 && IsWindowVisible(hwnd) &&
            GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid == shellPid;
        var modern = FindWindow("TopLevelWindowForOverflowXamlIsland", null);
        if (Owned(modern)) return modern;
        var classic = FindWindow("NotifyIconOverflowWindow", null);
        return Owned(classic) ? classic : 0;
    }

    // Follow only the popup opened by this click, never the taskbar or another Explorer window.
    internal static bool Track(Native popup, Anchor anchor, out Rectangle rect)
    {
        rect = Rectangle.Empty;
        if (popup.Window == 0 || Popup(popup.ShellPid) != popup.Window || !GetWindowRect(popup.Window, out var bounds))
            return false;
        int w = bounds.Right - bounds.Left, h = bounds.Bottom - bounds.Top;
        if (w <= 1 || h <= 1) return true;
        var host = new Rectangle(bounds.Left, bounds.Top, w, h);
        var panel = Panel(host, popup.Xaml, GetDpiForWindow(popup.Window));
        var destination = anchor.Position(panel.Width, panel.Height);
        if (Math.Abs(panel.Left - destination.X) <= 1 && Math.Abs(panel.Top - destination.Y) <= 1)
        {
            rect = panel;
            return true;
        }
        const uint noSize = 0x1, noZOrder = 0x4, noActivate = 0x10, noOwnerOrder = 0x200, asyncMove = 0x4000;
        // SetWindowPos moves the host, while the dock gap and rim use the visible card.
        return SetWindowPos(popup.Window, 0, destination.X - (panel.Left - host.Left),
            destination.Y - (panel.Top - host.Top), 0, 0,
            noSize | noZOrder | noActivate | noOwnerOrder | asyncMove);
    }

    // The XAML host reaches its final rectangle before its first icon slides into place.
    // Sample only the button bounds, on the same MTA worker as the Explorer invocation.
    internal static bool AtRest(double firstTop, double panelTop, uint dpi)
        => double.IsFinite(firstTop) && Math.Abs(firstTop - panelTop - 4 * dpi / 96d) <= 1.5;

    static bool? Ready(Native popup, Rectangle panel, ref AutomationElement? first)
    {
        if (!popup.Xaml) return true;
        try
        {
            first ??= AutomationElement.FromHandle(popup.Window).FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.NormalButton"));
            if (first == null) return null;
            var rect = first.Current.BoundingRectangle;
            return !rect.IsEmpty && AtRest(rect.Top, panel.Top, GetDpiForWindow(popup.Window));
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or
            COMException or ArgumentException or UnauthorizedAccessException or TimeoutException or NotSupportedException)
        {
            first = null;
            return null;
        }
    }

    static bool Place(Native popup, Anchor anchor, Action<Native>? opened)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        AutomationElement? first = null;
        Rectangle prior = Rectangle.Empty;
        int stable = 0;
        while (clock.ElapsedMilliseconds < 850)
        {
            if (!Track(popup, anchor, out var rect)) return Popup(popup.ShellPid) != popup.Window;
            stable = !rect.IsEmpty && rect == prior ? stable + 1 : 0;
            prior = rect;
            if (!rect.IsEmpty)
            {
                var ready = Ready(popup, rect, ref first);
                // Some shell builds do not expose a button provider. Keep the
                // native panel usable, and never frame a visibly moving button.
                if (ready == true || (ready == null && stable >= 3 && clock.ElapsedMilliseconds >= 350))
                {
                    if (Popup(popup.ShellPid) == popup.Window) opened?.Invoke(popup);
                    return true;
                }
            }
            Thread.Sleep(16);
        }
        return Popup(popup.ShellPid) == popup.Window;
    }

    // Called from an MTA worker so even a busy Explorer cannot block dock input.
    internal static bool TryToggle(Anchor anchor, Action<Native>? opened = null)
    {
        try
        {
            nint taskbar = FindWindow("Shell_TrayWnd", null);
            if (taskbar == 0 || GetWindowThreadProcessId(taskbar, out uint shellPid) == 0 || shellPid == 0) return false;
            // An auto-hidden Windows 11 taskbar can expose its buttons only via the WinUI child.
            var button = Chevron(FindWindowEx(taskbar, 0, Bridge, null), true)
                ?? Chevron(taskbar, true)
                ?? Chevron(FindWindowEx(taskbar, 0, "TrayNotifyWnd", null), false);
            if (button == null || !button.Current.IsEnabled ||
                !button.TryGetCurrentPattern(InvokePattern.Pattern, out object pattern) || pattern is not InvokePattern invoke)
                return false;
            bool open = Popup(shellPid) != 0;
            invoke.Invoke();
            for (int i = 0; i < 60; i++)
            {
                nint popup = Popup(shellPid);
                if (open && popup == 0) return true;
                if (!open && popup != 0) return Place(new Native(popup, shellPid,
                    popup == FindWindow("TopLevelWindowForOverflowXamlIsland", null)), anchor, opened);
                Thread.Sleep(i < 10 ? 5 : 16);
            }
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or
            COMException or ArgumentException or UnauthorizedAccessException or TimeoutException or NotSupportedException)
        { /* Explorer may have restarted during the request. */ }
        return false;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint FindWindow(string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint FindWindowEx(nint parent, nint after, string className, string? title);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [StructLayout(LayoutKind.Sequential)]
    struct WindowBounds { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint hwnd, out WindowBounds bounds);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
}
