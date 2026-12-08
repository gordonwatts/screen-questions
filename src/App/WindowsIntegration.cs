using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ScreenQuestions.Core;
using Forms = System.Windows.Forms;

namespace ScreenQuestions;

internal sealed class HotKey : Forms.NativeWindow, IDisposable
{
    const int Id = 0x5351;
    readonly Action capture;
    public bool Registered { get; }
    public HotKey(nint hwnd, Action capture)
    {
        this.capture = capture;
        AssignHandle(hwnd);
        Registered = RegisterHotKey(hwnd, Id, 0x4003, 'Q'); // Alt + Ctrl, suppress auto-repeat
    }
    protected override void WndProc(ref Forms.Message m)
    {
        if (m.Msg == 0x0312 && m.WParam == Id) { capture(); return; }
        base.WndProc(ref m);
    }
    public void Dispose()
    {
        if (Registered) UnregisterHotKey(Handle, Id);
        ReleaseHandle();
    }
    [DllImport("user32")] static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32")] static extern bool UnregisterHotKey(nint hwnd, int id);
}

internal static class Desktop
{
    public static string IconPath { get; } = Path.Combine(AppContext.BaseDirectory, "ScreenQuestions.ico");

    public static List<ZoomWindow> FindZoomWindows()
    {
        var result = new List<ZoomWindow>();
        var zoom = new HashSet<int>();
        foreach (var process in Process.GetProcessesByName("Zoom"))
        {
            using (process) zoom.Add(process.Id);
        }
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (!zoom.Contains(pid) || !IsWindowVisible(hwnd)) return true;
            var title = new StringBuilder(1024);
            var cls = new StringBuilder(256);
            GetWindowText(hwnd, title, title.Capacity);
            GetClassName(hwnd, cls, cls.Capacity);
            result.Add(new(hwnd, pid, title.ToString(), cls.ToString(), IsIconic(hwnd)));
            return true;
        }, 0);
        return result;
    }

    public static void Reveal(Microsoft.UI.Xaml.Window window)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        if (IsIconic(hwnd)) ShowWindow(hwnd, 9);
        window.AppWindow.Show();
        window.Activate();
        SetForegroundWindow(hwnd);
    }

    delegate bool EnumCallback(nint hwnd, nint context);
    [DllImport("user32")] static extern bool EnumWindows(EnumCallback callback, nint context);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint hwnd, out int pid);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(nint hwnd, StringBuilder text, int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(nint hwnd, StringBuilder text, int size);
    [DllImport("user32")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32")] static extern bool IsIconic(nint hwnd);
    [DllImport("user32")] static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32")] static extern bool SetForegroundWindow(nint hwnd);
}
