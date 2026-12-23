// Build with .NET Framework 4.8 csc.exe /target:winexe /platform:x64 /optimize+
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class CodexWatcher
{
    const string AppId = "OpenAI.Codex_2p2nqsd0c76g0!App";
    const string AppSuffix = @"__2p2nqsd0c76g0\app\ChatGPT.exe";
    const string SkySuffix = @"__2p2nqsd0c76g0\app\resources\skydive\Skydive.exe";
    const int PollMs = 800, SkyGraceMs = 4000, AppGraceMs = 2000;
    static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string User = WindowsIdentity.GetCurrent().User.Value;
    static readonly string QuitName = @"Local\CodexWatcher.Quit." + User;
    static readonly string ProxyName = @"Local\EasyProxy.Skydive." + User;
    static readonly int Session = Process.GetCurrentProcess().SessionId;
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    static Process owned;

    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
    class ActivationManager {}
    [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivationManager
    {
        void ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string id,
            [MarshalAs(UnmanagedType.LPWStr)] string args, uint options, out uint pid);
    }
    static void OpenCodex()
    {
        uint pid;
        ((IActivationManager)new ActivationManager()).ActivateApplication(AppId, null, 0, out pid);
    }

    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder text, ref int length);

    // Limited information works across integrity levels. Ignore other sessions and unrelated apps.
    static bool Running(string name, string suffix)
    {
        var all = Process.GetProcessesByName(name);
        try {
            foreach (var p in all) {
                try { if (p.SessionId != Session) continue; }
                catch (InvalidOperationException) { continue; }
                var h = OpenProcess(0x1000, false, p.Id);
                if (h == IntPtr.Zero) continue;
                try {
                    int size = 2048;
                    var path = new StringBuilder(size);
                    if (QueryFullProcessImageName(h, 0, path, ref size) &&
                        path.ToString().EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return true;
                } finally { CloseHandle(h); }
            }
            return false;
        } finally { foreach (var p in all) p.Dispose(); }
    }

    static void Log(string message)
    {
        try {
            string file = Path.Combine(Home, "Watcher.log");
            if (File.Exists(file) && new FileInfo(file).Length > 256*1024) File.WriteAllText(file, "");
            File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + message + Environment.NewLine);
        } catch (IOException) {} catch (UnauthorizedAccessException) {}
    }

    static void StartProxy()
    {
        EventWaitHandle prior;
        if (EventWaitHandle.TryOpenExisting(ProxyName, out prior)) {
            prior.Dispose();
            Log("Existing manual Skydive proxy left alone.");
            return;
        }
        var settings = ProxySettings.Load(Home);
        if (!File.Exists(settings.Executable))
            throw new FileNotFoundException("EasyProxy.exe missing. Check EasyProxyPath in CodexWatcher.ini.");
        int port = settings.Resolve();
        string mode = settings.Port == 0 ? "auto" : "manual";
        if (port == 0) {
            Log("No local SOCKS5 UDP proxy (" + mode + ", Port=" +
                (settings.Port == 0 ? "auto" : settings.Port.ToString()) + "). Check CodexWatcher.ini.");
            return;
        }
        string Socks = "socks5://127.0.0.1:" + port;
        Log("Selected " + Socks + " (" + mode + ").");
        var start = new ProcessStartInfo(settings.Executable,
            "skydive start --proxy " + Socks + " --tray");
        start.WorkingDirectory = Path.GetDirectoryName(settings.Executable);
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.WindowStyle = ProcessWindowStyle.Hidden;
        // EasyProxy targets .NET 10. A SOCKS-only port may not accept HTTP CONNECT.
        start.EnvironmentVariables["HTTP_PROXY"] = Socks;
        start.EnvironmentVariables["HTTPS_PROXY"] = Socks;
        start.EnvironmentVariables["ALL_PROXY"] = Socks;
        start.EnvironmentVariables["NO_PROXY"] = "localhost,127.0.0.1";
        owned = Process.Start(start);
        Log("Skydive detected. Started EasyProxy PID " + owned.Id);
    }

    static void StopProxy()
    {
        if (owned == null) return;
        using (var child = owned) {
            owned = null;
            // Same stop event as EasyProxy 1.15.0 'skydive stop'. Never kill by process name.
            bool signalled = false;
            while (!child.HasExited) {
                EventWaitHandle signal;
                if (EventWaitHandle.TryOpenExisting(ProxyName, out signal)) {
                    using (signal) { if (!child.HasExited) { signal.Set(); signalled = true; } }
                    break;
                }
                if (child.WaitForExit(150)) break;
            }
            if (signalled) Log("Requested shutdown. Waiting for EasyProxy.");
            child.WaitForExit();
            Log("EasyProxy exited, code " + child.ExitCode);
        }
    }

    static void Watch(EventWaitHandle quit, bool attach)
    {
        bool seenApp = false, attempted = false;
        long lastApp = 0, lastSky = 0;
        try {
            do {
                long now = Clock.ElapsedMilliseconds;
                if (!Running("ChatGPT", AppSuffix)) {
                    if (seenApp ? now - lastApp >= AppGraceMs : attach || now > 60000) {
                        Log(seenApp ? "ChatGPT exited." : "ChatGPT not found.");
                        break;
                    }
                    continue;
                }
                if (!seenApp) Log("ChatGPT running. Watching Skydive.");
                seenApp = true;
                lastApp = now;
                if (owned != null && owned.HasExited) {
                    Log("EasyProxy exited, code " + owned.ExitCode + ". Waiting for a fresh Skydive session.");
                    owned.Dispose();
                    owned = null;
                }
                if (Running("Skydive", SkySuffix)) {
                    lastSky = now;
                    if (!attempted) {
                        attempted = true; // No UAC prompt loop after cancellation or manual stop.
                        try { StartProxy(); }
                        catch (Exception ex) { Log("Start failed. " + ex.Message); }
                    }
                } else if (attempted && now - lastSky >= SkyGraceMs) {
                    Log("Skydive exited.");
                    StopProxy();
                    attempted = false;
                }
            } while (!quit.WaitOne(PollMs));
        } finally {
            StopProxy();
            Log("Watcher stopped.");
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        try {
            string mode = args.Length == 0 ? "" : args[0];
            if (mode == "--stop") {
                EventWaitHandle ev;
                if (EventWaitHandle.TryOpenExisting(QuitName, out ev)) using (ev) ev.Set();
                return 0;
            }
            if (mode != "" && mode != "--attach") return 2;
            if (mode == "") OpenCodex();
            bool first;
            using (var quit = new EventWaitHandle(false, EventResetMode.ManualReset, QuitName, out first)) {
                if (first) Watch(quit, mode == "--attach");
            }
            return 0;
        } catch (Exception ex) {
            Log(ex.Message);
            MessageBox.Show(ex.Message, "Codex + Skydive", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
