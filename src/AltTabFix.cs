// Alt+Tab mouse fix for Dying Light: The Beast.
//
// After Alt+Tab the game can keep hold of the mouse until both buttons are clicked.
// This watches for the game losing focus, releases the cursor and performs that
// left + right click on a tiny invisible window of its own, so the click never
// lands on anything else. It does not read or modify the game's memory or files.
//
// Usage (Steam launch options):  "...\DLTBAltTabFix.exe" %command%
// Usage (watch only):            DLTBAltTabFix.exe --watch [processName]

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class Program
{
    private const string GameProcess = "DyingLightGame_TheBeast_x64_rwdi";
    private const int PollMs = 30;
    private const int SettleMs = 150;

    [STAThread]
    private static void Main(string[] args)
    {
        Native.SetProcessDPIAware();

        string game = GameProcess;
        Process child = null;

        if (args.Length > 0 && args[0] == "--watch")
        {
            if (args.Length > 1) game = args[1];
        }
        else if (args.Length > 0)
        {
            child = Launch();
            if (child == null) return;
        }
        else
        {
            MessageBox.Show(
                "This runs from the game's Steam launch options:\n\n\"" +
                Application.ExecutablePath + "\" %command%",
                "Dying Light: The Beast Alt+Tab fix");
            return;
        }

        bool first;
        using (new Mutex(true, @"Local\DLTBAltTabFix-" + game, out first))
        {
            try
            {
                if (first) Watch(game, child);
                else if (child != null) child.WaitForExit(); // keeps Steam's "running" state
            }
            catch (Exception e)
            {
                Log.Write("Stopped: " + e);
                if (child != null) child.WaitForExit();
            }
        }
    }

    // Starts the command Steam passed in, keeping its quoting exactly as received.
    private static Process Launch()
    {
        string rest = AfterFirstToken(Environment.CommandLine);
        string arguments = AfterFirstToken(rest);
        string target = rest.Substring(0, rest.Length - arguments.Length).Trim().Trim('"');

        var info = new ProcessStartInfo(target, arguments.TrimStart());
        info.UseShellExecute = false;
        try
        {
            return Process.Start(info);
        }
        catch (Exception e)
        {
            Log.Write("Could not start " + target + ": " + e.Message);
            MessageBox.Show("Could not start the game:\n" + target + "\n\n" + e.Message,
                "Dying Light: The Beast Alt+Tab fix");
            return null;
        }
    }

    private static string AfterFirstToken(string line)
    {
        line = line.TrimStart();
        int i = 0;
        bool quoted = false;
        while (i < line.Length && (quoted || !char.IsWhiteSpace(line[i])))
        {
            if (line[i] == '"') quoted = !quoted;
            i++;
        }
        return line.Substring(i).TrimStart();
    }

    private static void Watch(string game, Process child)
    {
        Log.Write("Watching " + game);

        using (var absorber = new ClickAbsorber())
        {
            var clock = Stopwatch.StartNew();
            var pids = new HashSet<int>();
            IntPtr gameWindow = IntPtr.Zero;
            long nextScan = 0;
            long lastAlive = 0;
            long leftAt = 0;
            long settledAt = 0;
            bool seen = false;
            bool pending = false;

            while (true)
            {
                long now = clock.ElapsedMilliseconds;

                if (now >= nextScan)
                {
                    nextScan = now + 1000;
                    pids.Clear();
                    foreach (Process p in Process.GetProcessesByName(game))
                    {
                        pids.Add(p.Id);
                        p.Dispose();
                    }
                    // What Steam launched counts too, in case the game's exe is renamed.
                    if (child != null && !child.HasExited) pids.Add(child.Id);
                    if (pids.Count > 0)
                    {
                        seen = true;
                        lastAlive = now;
                    }

                    // Give a launcher time to hand over before deciding the game is gone.
                    long grace = seen ? 5000 : 120000;
                    if (now - lastAlive > grace) break;
                }

                IntPtr foreground = Native.GetForegroundWindow();
                if (foreground != IntPtr.Zero)
                {
                    uint pid;
                    Native.GetWindowThreadProcessId(foreground, out pid);

                    if (pids.Contains((int)pid))
                    {
                        gameWindow = foreground;
                        pending = false;
                    }
                    else if (gameWindow != IntPtr.Zero)
                    {
                        // The game just lost focus.
                        gameWindow = IntPtr.Zero;
                        pending = true;
                        leftAt = now;
                        settledAt = now;
                        Native.ClipCursor(IntPtr.Zero);
                    }
                }

                if (pending)
                {
                    // Some games re-lock the cursor for a moment after losing focus.
                    if (now - leftAt < 2000) Native.ClipCursor(IntPtr.Zero);

                    // Wait until the Alt+Tab switcher is closed and nothing is held down.
                    if (IsSwitcher(foreground) || InputHeld()) settledAt = now;
                    else if (now - settledAt >= SettleMs)
                    {
                        pending = false;
                        Native.ClipCursor(IntPtr.Zero);
                        absorber.ClickBoth();
                    }
                }

                Application.DoEvents();
                Thread.Sleep(PollMs);
            }
        }

        // The game can leave the cursor locked after it closes.
        Native.ClipCursor(IntPtr.Zero);
        Log.Write("Game closed");
    }

    private static bool IsSwitcher(IntPtr window)
    {
        if (window == IntPtr.Zero) return true;
        var name = new StringBuilder(128);
        Native.GetClassName(window, name, name.Capacity);
        switch (name.ToString())
        {
            case "XamlExplorerHostIslandWindow": // Windows 11 Alt+Tab
            case "MultitaskingViewFrame":        // Windows 10 Alt+Tab
            case "TaskSwitcherWnd":              // classic Alt+Tab
            case "ForegroundStaging":
                return true;
            default:
                return false;
        }
    }

    private static bool InputHeld()
    {
        int[] keys = { 0x01, 0x02, 0x09, 0x12, 0x5B, 0x5C }; // mouse L/R, Tab, Alt, Win
        foreach (int key in keys)
        {
            if ((Native.GetAsyncKeyState(key) & 0x8000) != 0) return true;
        }
        return false;
    }
}

// A nearly transparent window that receives the fix-up click and discards it.
internal sealed class ClickAbsorber : Form
{
    private const int Side = 24;
    private bool leftUp;
    private bool rightUp;

    public ClickAbsorber()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Opacity = 0.01;
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008; // NOACTIVATE, TOOLWINDOW, TOPMOST
            return p;
        }
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x0021: m.Result = (IntPtr)3; return; // WM_MOUSEACTIVATE: MA_NOACTIVATE
            case 0x0202: leftUp = true; return;        // WM_LBUTTONUP
            case 0x0205: rightUp = true; return;       // WM_RBUTTONUP (no context menu)
        }
        base.WndProc(ref m);
    }

    public void ClickBoth()
    {
        Point original;
        Native.GetCursorPos(out original);

        // Try under the cursor first. If something sits above us there (taskbar,
        // Start menu, overlay), try the middle of the main screen instead.
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Point middle = new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);

        foreach (Point spot in new[] { original, middle })
        {
            Native.SetCursorPos(spot.X, spot.Y);
            Native.SetWindowPos(Handle, (IntPtr)(-1), spot.X - Side / 2, spot.Y - Side / 2,
                Side, Side, 0x0010 | 0x0040); // NOACTIVATE, SHOWWINDOW
            Application.DoEvents();

            // Only click if the click is certain to land on our own window.
            if (Native.WindowFromPoint(spot) != Handle) continue;

            leftUp = rightUp = false;
            bool sent = Native.Click();
            var timer = Stopwatch.StartNew();
            while ((!leftUp || !rightUp) && timer.ElapsedMilliseconds < 500)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
            Log.Write(sent && leftUp && rightUp
                ? "Released the mouse after Alt+Tab"
                : "Click was not delivered (is the game running as administrator?)");
            Finish(original);
            return;
        }

        Log.Write("Skipped: another window was covering the click position");
        Finish(original);
    }

    private void Finish(Point original)
    {
        Native.ShowWindow(Handle, 0);
        Native.SetCursorPos(original.X, original.Y);
    }
}

internal static class Log
{
    private static readonly string FilePath = Path.Combine(
        Path.GetDirectoryName(Application.ExecutablePath), "fix.log");

    public static void Write(string message)
    {
        try
        {
            var file = new FileInfo(FilePath);
            if (file.Exists && file.Length > 200000) file.Delete();
            File.AppendAllText(FilePath,
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int dx, dy;
        public uint mouseData, flags, time;
        public IntPtr extraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint type; // 0 = mouse
        public MouseInput mouse;
    }

    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);

    public static bool Click()
    {
        uint[] flags = { 0x0008, 0x0010, 0x0002, 0x0004 }; // right down/up, left down/up
        var inputs = new Input[flags.Length];
        for (int i = 0; i < flags.Length; i++) inputs[i].mouse.flags = flags[i];
        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input))) == inputs.Length;
    }

    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr window, StringBuilder name, int max);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern bool ClipCursor(IntPtr rect);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
}
