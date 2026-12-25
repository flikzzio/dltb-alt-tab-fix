// Alt+Tab mouse fix for Dying Light: The Beast.
//
// After Alt+Tab the game can keep hold of the mouse until both buttons are clicked.
// This watches for the game losing focus, releases the cursor and minimizes the
// game, which makes it let go of the mouse. No mouse or keyboard input is sent,
// and the game's memory and files are not read or modified.
//
// Usage (Steam launch options):  "...\DLTBAltTabFix.exe" %command%
// Usage (watch only):            DLTBAltTabFix.exe --watch [processName]

using System;
using System.Collections.Generic;
using System.Diagnostics;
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

        {
            var clock = Stopwatch.StartNew();
            var pids = new HashSet<int>();
            IntPtr gameWindow = IntPtr.Zero;
            IntPtr lastGameWindow = IntPtr.Zero;
            IntPtr left = IntPtr.Zero;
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
                        lastGameWindow = foreground;
                        pending = false;
                    }
                    else if (gameWindow != IntPtr.Zero)
                    {
                        // The game just lost focus.
                        gameWindow = IntPtr.Zero;
                        pending = true;
                        leftAt = now;
                        settledAt = now;
                        left = lastGameWindow;
                        Log.Write("Left the game (" + Native.MouseState(left) + ")");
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
                        // Minimize without activating, so the window you picked keeps focus.
                        Native.ShowWindowAsync(left, 7); // SW_SHOWMINNOACTIVE
                        Log.Write("Minimized the game");
                    }
                }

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
    private struct Rect { public int left, top, right, bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int size, flags;
        public IntPtr active, focus, capture, menuOwner, moveSize, caret;
        public Rect caretRect;
    }

    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll")] private static extern bool GetClipCursor(out Rect rect);

    // Logged for troubleshooting.
    public static string MouseState(IntPtr window)
    {
        uint pid;
        var info = new GuiThreadInfo();
        info.size = Marshal.SizeOf(typeof(GuiThreadInfo));
        GetGUIThreadInfo(GetWindowThreadProcessId(window, out pid), ref info);
        Rect clip;
        GetClipCursor(out clip);
        return "capture " + (info.capture != IntPtr.Zero ? "held" : "none") + ", cursor area " +
            (clip.right - clip.left) + "x" + (clip.bottom - clip.top);
    }

    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr window, StringBuilder name, int max);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern bool ClipCursor(IntPtr rect);
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr window, int command);
}
