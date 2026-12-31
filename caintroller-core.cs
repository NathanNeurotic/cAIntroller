// Shared core for caintroller.exe (CLI) and cAIntroller-gui.exe (WinForms GUI).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Pipes;
using System.IO.Ports;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Windows.Foundation;
using Windows.Devices.Enumeration;

public static class AppMeta
{
    public static string Version()
    {
        try
        {
            string v = FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location).ProductVersion;
            return string.IsNullOrWhiteSpace(v) ? "local build" : v;
        }
        catch { return "local build"; }
    }

    public static string InstallDir()
    {
        return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
    }

    public static string DefaultFirmwarePath()
    {
        return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "firmware", "firmware.bin");
    }

    public static string DefaultSettingsPath()
    {
        string envPath = Environment.GetEnvironmentVariable("CAINTROLLER_SETTINGS");
        if (!string.IsNullOrWhiteSpace(envPath)) return envPath;
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(appData, "cAIntroller", "settings.ini");
    }
}

public class AppSettings
{
    public bool CloseToTray = true;
    public bool MinimizeToTray = true;
    public string ComPort = "Auto";
    public volatile bool DisablePads;                   // none of the person's controllers reach the PS2
    public volatile string[] IgnoredPads = new string[0]; // or only these do not, by name

    public static AppSettings Load(string path = null)
    {
        var s = new AppSettings();
        string file = string.IsNullOrWhiteSpace(path) ? AppMeta.DefaultSettingsPath() : path;
        try
        {
            if (!File.Exists(file)) return s;
            foreach (var raw in File.ReadAllLines(file))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1).Trim();
                bool b;
                if (key.Equals("CloseToTray", StringComparison.OrdinalIgnoreCase) && bool.TryParse(val, out b))
                    s.CloseToTray = b;
                else if (key.Equals("MinimizeToTray", StringComparison.OrdinalIgnoreCase) && bool.TryParse(val, out b))
                    s.MinimizeToTray = b;
                else if (key.Equals("ComPort", StringComparison.OrdinalIgnoreCase) && val.Length > 0)
                    s.ComPort = val;
                else if (key.Equals("DisablePads", StringComparison.OrdinalIgnoreCase) && bool.TryParse(val, out b))
                    s.DisablePads = b;
                else if (key.Equals("IgnoredPads", StringComparison.OrdinalIgnoreCase))
                    s.IgnoredPads = val.Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToArray();
            }
        }
        catch { }
        return s;
    }

    public void Save(string path = null)
    {
        string file = string.IsNullOrWhiteSpace(path) ? AppMeta.DefaultSettingsPath() : path;
        string dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string port = string.IsNullOrWhiteSpace(ComPort) ? "Auto" : ComPort.Trim();
        File.WriteAllLines(file, new[] {
            "CloseToTray=" + (CloseToTray ? "true" : "false"),
            "MinimizeToTray=" + (MinimizeToTray ? "true" : "false"),
            "ComPort=" + port,
            "DisablePads=" + (DisablePads ? "true" : "false"),
            "IgnoredPads=" + string.Join(", ", IgnoredPads)
        });
    }
}

public static class StartupRegistry
{
    public const string DefaultRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string DefaultValueName = "cAIntroller";

    public static bool IsEnabled(string subKey = DefaultRunKey, string valueName = DefaultValueName, string expectedExePath = null)
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(subKey, false))
            {
                if (k == null) return false;
                var val = k.GetValue(valueName) as string;
                if (string.IsNullOrWhiteSpace(val)) return false;
                if (string.IsNullOrWhiteSpace(expectedExePath)) return true;
                string trimmed = val.Trim();
                string quoted = "\"" + expectedExePath.Trim() + "\"";
                return trimmed.StartsWith(quoted, StringComparison.OrdinalIgnoreCase)
                    || trimmed.Equals(expectedExePath.Trim(), StringComparison.OrdinalIgnoreCase);
            }
        }
        catch { return false; }
    }

    public static void SetEnabled(bool enabled, string exePath, string subKey = DefaultRunKey, string valueName = DefaultValueName)
    {
        if (enabled)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(subKey))
            {
                if (k != null) k.SetValue(valueName, "\"" + exePath + "\" --tray", RegistryValueKind.String);
            }
        }
        else
        {
            using (var k = Registry.CurrentUser.OpenSubKey(subKey, true))
            {
                if (k != null) k.DeleteValue(valueName, false);
            }
        }
    }
}

public static class ProcessLauncher
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO
    {
        public int cb;
        public string lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CreateProcessW(
        string lpApplicationName,
        string lpCommandLine,
        IntPtr lpProcessAttributes,
        IntPtr lpThreadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool bInheritHandles,
        uint dwCreationFlags,
        IntPtr lpEnvironment,
        string lpCurrentDirectory,
        ref STARTUPINFO lpStartupInfo,
        out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CloseHandle(IntPtr hObject);

    public static void LaunchDetachedNoInherit(string exePath, string[] args)
    {
        string argStr = args != null && args.Length > 0 ? " " + string.Join(" ", args) : "";
        string cmdLine = "\"" + exePath + "\"" + argStr;
        var si = new STARTUPINFO { cb = Marshal.SizeOf(typeof(STARTUPINFO)) };
        PROCESS_INFORMATION pi;
        if (!CreateProcessW(exePath, cmdLine, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, null, ref si, out pi))
            throw new Exception("failed to launch " + Path.GetFileName(exePath) + " (win32 error " + Marshal.GetLastWin32Error() + ")");
        if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
        if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
    }
}

[DataContract]
public sealed class ReleaseInfo
{
    [DataContract]
    class Asset
    {
        [DataMember(Name = "name")] public string Name = null;
        [DataMember(Name = "digest")] public string Digest = null;
    }

    [DataMember(Name = "name")] public string Name = null;
    [DataMember(Name = "body")] string body = null;
    [DataMember(Name = "assets")] Asset[] assets = null;

    public int BuildNumber { get { return AppUpdater.ParseBuildNumber(Name); } }
    public bool FirmwareChanged
    {
        get { return body != null && body.IndexOf("The board firmware changed", StringComparison.OrdinalIgnoreCase) >= 0; }
    }

    public string SetupDigest
    {
        get
        {
            if (assets == null || !assets.Any(a => a != null && a.Name == AppUpdater.SetupName + ".sha256")) return null;
            var setup = assets.FirstOrDefault(a => a != null && a.Name == AppUpdater.SetupName);
            return setup == null ? null : setup.Digest;
        }
    }
}

public static class AppUpdater
{
    const string Repo = "NathanNeurotic/cAIntroller";
    const string ReleaseApi = "https://api.github.com/repos/" + Repo + "/releases/tags/rolling";
    public const string ReleasePage = "https://github.com/" + Repo + "/releases/tag/rolling";
    public const string SetupName = "cAIntroller-setup.exe";
    const string SetupUrl = "https://github.com/" + Repo + "/releases/download/rolling/" + SetupName;

    public static int ParseBuildNumber(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        var m = Regex.Match(text, @"\bbuild\s+(\d+)\b", RegexOptions.IgnoreCase);
        int n;
        return m.Success && int.TryParse(m.Groups[1].Value, out n) && n > 0 ? n : 0;
    }

    public static bool IsUpdateAvailable(string localVersion, int remoteBuild, bool force = false)
    {
        if (remoteBuild <= 0) return false;
        if (force) return true;
        int localBuild = ParseBuildNumber(localVersion);
        if (localBuild <= 0) return false;
        return remoteBuild > localBuild;
    }

    public static bool IsInstalledCopy(string dir = null)
    {
        string target = string.IsNullOrWhiteSpace(dir) ? AppMeta.InstallDir() : dir;
        try { return Directory.Exists(target) && Directory.GetFiles(target, "unins*.exe").Length > 0; }
        catch { return false; }
    }

    public static ReleaseInfo ParseReleaseJson(string json)
    {
        var ser = new DataContractJsonSerializer(typeof(ReleaseInfo));
        using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
        {
            var info = (ReleaseInfo)ser.ReadObject(ms);
            if (info == null || info.BuildNumber == 0)
                throw new InvalidDataException("release has no valid build number");
            return info;
        }
    }

    public static string ParseExpectedSha256(string sha256Text, string expectedFileName = SetupName)
    {
        if (string.IsNullOrWhiteSpace(sha256Text)) throw new Exception("empty SHA-256 checksum file");
        string firstLine = sha256Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        var parts = firstLine.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !Regex.IsMatch(parts[0], "^[0-9a-fA-F]{64}$"))
            throw new Exception("invalid SHA-256 checksum format");
        if (parts.Length >= 2 && !string.IsNullOrEmpty(expectedFileName))
        {
            string fileToken = parts[1].TrimStart('*');
            if (!fileToken.Equals(expectedFileName, StringComparison.OrdinalIgnoreCase))
                throw new Exception("checksum filename mismatch: " + fileToken);
        }
        return parts[0].ToLowerInvariant();
    }

    public static string ComputeFileSha256(string path)
    {
        using (var sha = SHA256.Create())
        using (var fs = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
    }

    static HttpWebRequest CreateRequest(string url, int timeoutMs, string accept)
    {
#if CAINTROLLER_TESTS
        string testUrl = Environment.GetEnvironmentVariable("CAINTROLLER_UPDATE_URL");
        if (!String.IsNullOrEmpty(testUrl))
            url = url == ReleaseApi ? testUrl : new Uri(new Uri(testUrl), Path.GetFileName(url)).AbsoluteUri;
#endif
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
        var req = (HttpWebRequest)WebRequest.Create(url);
        req.Method = "GET";
        req.Timeout = timeoutMs;
        req.ReadWriteTimeout = timeoutMs;
        req.UserAgent = "cAIntroller/" + AppMeta.Version();
        if (!string.IsNullOrEmpty(accept)) req.Accept = accept;
        return req;
    }

    static string DownloadString(string url, int timeoutMs, string accept)
    {
        var req = CreateRequest(url, timeoutMs, accept);
        using (var resp = (HttpWebResponse)req.GetResponse())
        using (var stream = resp.GetResponseStream())
        using (var rd = new StreamReader(stream, Encoding.UTF8))
            return rd.ReadToEnd();
    }

    public static ReleaseInfo FetchLatestRelease(int timeoutMs = 8000)
    {
        return ParseReleaseJson(DownloadString(ReleaseApi, timeoutMs, "application/vnd.github+json"));
    }

    public static bool IsValidComPort(string port)
    {
        return !string.IsNullOrWhiteSpace(port) && Regex.IsMatch(port.Trim(), @"^COM\d+$", RegexOptions.IgnoreCase);
    }

    public static string[] BuildInstallerArgs(bool relaunchGui, bool startInTray, string comPort = null)
    {
        var args = new List<string> { "/VERYSILENT", "/NORESTART", "/SUPPRESSMSGBOXES" };
        if (relaunchGui)
        {
            args.Add("/RELAUNCH");
            if (startInTray) args.Add("/TRAY");
            if (IsValidComPort(comPort)) args.Add("/PORT=" + comPort.Trim().ToUpperInvariant());
        }
        return args.ToArray();
    }

    public static void CleanupStaleInstallers(string tempDir = null, TimeSpan? minAge = null)
    {
        string dir = string.IsNullOrWhiteSpace(tempDir) ? Path.GetTempPath() : tempDir;
        TimeSpan threshold = minAge.HasValue ? minAge.Value : TimeSpan.FromMinutes(10);
        try
        {
            if (!Directory.Exists(dir)) return;
            DateTime now = DateTime.UtcNow;
            foreach (string file in Directory.GetFiles(dir, "cAIntroller-setup-*.exe"))
            {
                try
                {
                    if (now - File.GetLastWriteTimeUtc(file) >= threshold)
                        File.Delete(file);
                }
                catch { }
            }
        }
        catch { }
    }

    public static string DownloadAndVerifyInstaller(ReleaseInfo info, Action<string> progress = null)
    {
        if (info == null || string.IsNullOrEmpty(info.SetupDigest))
            throw new InvalidDataException("release is missing the installer, digest or checksum");

        CleanupStaleInstallers(minAge: TimeSpan.FromMinutes(10));

        Action<string> emit = progress ?? (s => { });
        emit("Downloading SHA-256 checksum...");
        string expectedHash = ParseExpectedSha256(DownloadString(SetupUrl + ".sha256", 15000, null));
        // The rolling URLs can point to a different build by the time the user clicks Update.
        if (!String.Equals(info.SetupDigest, "sha256:" + expectedHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The rolling release changed. Check for updates again.");

        string tempExe = Path.Combine(Path.GetTempPath(), "cAIntroller-setup-" + Guid.NewGuid().ToString("N") + ".exe");
        try
        {
            emit("Downloading cAIntroller-setup.exe...");
            var req = CreateRequest(SetupUrl, 60000, null);
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var src = resp.GetResponseStream())
            using (var dst = File.Create(tempExe))
            {
                byte[] buf = new byte[65536];
                int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0) dst.Write(buf, 0, n);
            }

            emit("Verifying SHA-256 checksum...");
            string actualHash = ComputeFileSha256(tempExe);
            if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new Exception("SHA-256 verification failed (expected " + expectedHash + ", got " + actualHash + ")");

            return tempExe;
        }
        catch
        {
            try { if (File.Exists(tempExe)) File.Delete(tempExe); } catch { }
            throw;
        }
    }

    public static void LaunchInstallerDetached(string installerPath, bool relaunchGui, bool startInTray, string comPort = null)
    {
        var args = BuildInstallerArgs(relaunchGui, startInTray, comPort);
        try { ProcessLauncher.LaunchDetachedNoInherit(installerPath, args); }
        catch
        {
            try { File.Delete(installerPath); } catch { }
            throw;
        }
    }
}

public static class PipeClient
{
    public static int Send(string line, string pipeName, int timeoutMs, out string response)
    {
        using (var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut))
        {
            try { pipe.Connect(timeoutMs); }
            catch (TimeoutException)
            {
                response = "ERROR 'caintroller serve' is not running, or is busy";
                return 1;
            }
            catch (IOException)
            {
                response = "ERROR 'caintroller serve' is not running, or is busy";
                return 1;
            }
            try
            {
                var wr = new StreamWriter(pipe);
                wr.WriteLine(line);
                wr.Flush();
                response = new StreamReader(pipe).ReadLine() ?? "ERROR no answer";
                return response.StartsWith("ERROR") ? 1 : 0;
            }
            catch (IOException)
            {
                response = "ERROR connection closed";
                return 1;
            }
            catch (ObjectDisposedException)
            {
                response = "ERROR connection closed";
                return 1;
            }
        }
    }
}

public static class ScreenShot
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    struct RECT { public int L, T, R, B; }

    public static int CaptureObs(string file)
    {
        SetProcessDPIAware();
        var all = Process.GetProcessesByName("obs64");
        if (all.Length == 0) throw new Exception("OBS is not open");
        var p = all.FirstOrDefault(x => x.MainWindowHandle != IntPtr.Zero);
        if (p == null) throw new Exception("OBS is running but hidden; click its icon near the clock to show its window");
        if (IsIconic(p.MainWindowHandle)) throw new Exception("OBS is minimized; restore it");
        RECT r; GetWindowRect(p.MainWindowHandle, out r);
        using (var bmp = new Bitmap(r.R - r.L, r.B - r.T))
        {
            bool ok;
            using (var g = Graphics.FromImage(bmp))
            {
                IntPtr dc = g.GetHdc();
                ok = PrintWindow(p.MainWindowHandle, dc, 2);
                g.ReleaseHdc(dc);
            }
            if (!ok) throw new Exception("window capture failed");
            bmp.Save(file, ImageFormat.Png);
        }
        Console.WriteLine("OK " + Path.GetFullPath(file));
        return 0;
    }
}

public static class BoardUpdater
{
    public static void ParseUpdateArgs(string[] args, out string comPort, out string firmwarePath)
    {
        comPort = args.FirstOrDefault(x =>
            x.StartsWith("COM", StringComparison.OrdinalIgnoreCase)
            && !x.EndsWith(".bin", StringComparison.OrdinalIgnoreCase));
        firmwarePath = args.FirstOrDefault(x =>
            x.EndsWith(".bin", StringComparison.OrdinalIgnoreCase));
    }

    public static string OnlyPort(string command)
    {
        var all = SerialPort.GetPortNames().Distinct().ToArray();
        if (all.Length == 1) return all[0];
        throw new Exception(all.Length == 0 ? "board is not plugged in"
            : "several serial ports, run 'caintroller " + command + " COMx' with one of: " + string.Join(" ", all));
    }

    static string WaitLine(SerialPort p, int ms, params string[] starts)
    {
        var t = Stopwatch.StartNew();
        while (t.ElapsedMilliseconds < ms)
        {
            string l;
            try { l = p.ReadLine().Trim(); } catch (TimeoutException) { continue; }
            if (starts.Any(x => l.StartsWith(x))) return l;
        }
        return null;
    }

    public static void Update(string comPort, string firmwarePath, Action<string> progress)
    {
        Action<string> emit = progress ?? (s => Console.WriteLine(s));
        string name = string.IsNullOrWhiteSpace(comPort) || comPort.Equals("Auto", StringComparison.OrdinalIgnoreCase)
            ? OnlyPort("update") : comPort;
        string file = string.IsNullOrWhiteSpace(firmwarePath) ? AppMeta.DefaultFirmwarePath() : firmwarePath;
        var data = File.ReadAllBytes(file);
        if (data.Length < 100000 || data[0] != 0xE9) throw new Exception("not a firmware file: " + file);
        string md5;
        using (var h = System.Security.Cryptography.MD5.Create())
            md5 = BitConverter.ToString(h.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        using (var p = new SerialPort(name, 115200) { DtrEnable = false, RtsEnable = false, NewLine = "\n", ReadTimeout = 500, WriteTimeout = 5000 })
        {
            try { p.Open(); }
            catch (UnauthorizedAccessException) { throw new Exception(name + " is in use. Close cAIntroller first"); }
            string v = null;
            for (int i = 0; i < 4 && v == null; i++) { p.Write("\nV\n"); v = WaitLine(p, 1000, "V "); }
            if (v == null) throw new Exception("this board cannot update over USB yet. Install the firmware once with the BOOT button");
            emit("board firmware " + v.Substring(2) + ", sending " + file);
            p.Write("U " + data.Length + " " + md5 + "\n");
            string l = WaitLine(p, 15000, "U ");
            if (l != "U READY") throw new Exception("board refused: " + (l ?? "no answer"));
            for (int at = 0; at < data.Length; at += 1024)
            {
                p.Write(data, at, Math.Min(1024, data.Length - at));
                l = WaitLine(p, 8000, "K", "U ");
                if (l != "K") throw new Exception("update stopped: " + (l ?? "no answer") + ". The old firmware is still there");
                if (at / 1024 % 50 == 0) emit((at * 100L / data.Length) + "%");
            }
            l = WaitLine(p, 15000, "U ");
            if (l != "U DONE") throw new Exception("update failed: " + (l ?? "no answer") + ". The old firmware is still there");
            v = null;
            for (int i = 0; i < 8 && v == null; i++) { Thread.Sleep(500); p.Write("\nV\n"); v = WaitLine(p, 1000, "V "); }
            if (v == null) throw new Exception("the board did not answer after restarting");
            emit("OK board firmware " + v.Substring(2));
        }
    }
}

public class BridgeCore : IDisposable
{
    public const string DefaultPipeName = "caintroller";
    public const string DefaultMutexName = @"Local\cAIntroller-Bridge";

    // Bit positions follow BlueRetro's default generic-HID button table.
    public static readonly Dictionary<string, int> Buttons = new Dictionary<string, int> {
        {"cross",0},{"circle",1},{"square",3},{"triangle",4},
        {"l1",6},{"r1",7},{"l2",8},{"r2",9},
        {"select",10},{"start",11},{"l3",13},{"r3",14}
    };

    readonly string pipeName;
    readonly string mutexName;
    readonly bool headless;
    readonly bool enableLocalPads;
    readonly byte[] state = { 128, 128, 128, 128, 0, 0, 0 };
    readonly object sendLock = new object();
    readonly Stopwatch sinceSend = Stopwatch.StartNew();
    readonly Stopwatch sinceAsk = Stopwatch.StartNew();
    readonly AutoResetEvent inputEvent = new AutoResetEvent(false);
    readonly ManualResetEventSlim boardAllowed = new ManualResetEventSlim(true);
    readonly ManualResetEventSlim boardIdle = new ManualResetEventSlim(true);
    readonly ManualResetEventSlim stoppedEvent = new ManualResetEventSlim(false);
    readonly object boardStateLock = new object();

    byte[] lastSent = new byte[7];
    SerialPort port;
    Mutex instanceMutex;
    bool mutexOwned;
    int mutexOwnerThreadId = -1;
    Thread boardThread;
    Thread pumpThread;
    Thread pipeThread;
    bool timerPeriodSet;
    int stopped;
    volatile string link = "NO BOARD";
    volatile string activePort = "";
    volatile string requestedPort;
    volatile bool isBoardPaused;
    volatile string rumbleSetting;

    static BridgeCore activeInstance;

    public Action<string> OnLog;
    public Action OnStateChanged;
    public Action OnShowRequested;
    public Func<bool> OnStopRequested;

    public string Link { get { return link; } }
    public string ActivePort { get { return activePort; } }
    public string RequestedPort { get { return requestedPort ?? "Auto"; } }
    public bool IsBoardPaused { get { return isBoardPaused; } }

    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

    public BridgeCore(string pipeName = DefaultPipeName, string mutexName = DefaultMutexName, bool headless = true, bool enableLocalPads = true)
    {
        this.pipeName = string.IsNullOrWhiteSpace(pipeName) ? DefaultPipeName : pipeName;
        this.mutexName = string.IsNullOrWhiteSpace(mutexName) ? DefaultMutexName : mutexName;
        this.headless = headless;
        this.enableLocalPads = enableLocalPads;
    }

    public static void NotifyInputChanged()
    {
        var inst = activeInstance;
        if (inst != null) inst.inputEvent.Set();
    }

    public static bool IsRunning(string mutexName = DefaultMutexName)
    {
        Mutex m;
        if (!Mutex.TryOpenExisting(mutexName, out m)) return false;
        try { m.Dispose(); } catch { }
        return true;
    }

    public static string QueryRunningMode(string pipeName, string mutexName, int attempts = 3, int timeoutMs = 500, int retryDelayMs = 150)
    {
        if (!IsRunning(mutexName)) return "stopped";
        for (int i = 0; i < Math.Max(1, attempts); i++)
        {
            string resp;
            int rc = PipeClient.Send("status mode", pipeName, timeoutMs, out resp);
            if (rc == 0)
            {
                string trimmed = (resp ?? "").Trim().ToLowerInvariant();
                if (trimmed == "gui" || trimmed == "headless") return trimmed;
                return "unknown";
            }
            if (!IsRunning(mutexName)) return "stopped";
            if (i + 1 < attempts && retryDelayMs > 0) Thread.Sleep(retryDelayMs);
        }
        return IsRunning(mutexName) ? "unknown" : "stopped";
    }

    public static bool WaitUntilStopped(string mutexName = DefaultMutexName, int timeoutMs = 4000)
    {
        var sw = Stopwatch.StartNew();
        while (IsRunning(mutexName))
        {
            if (sw.ElapsedMilliseconds >= timeoutMs) return false;
            Thread.Sleep(100);
        }
        return true;
    }

    public bool TryAcquireSingleInstance()
    {
        if (mutexOwned) return true;
        Mutex m = null;
        try
        {
            m = new Mutex(false, mutexName);
            bool acquired = false;
            try { acquired = m.WaitOne(0, false); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired)
            {
                m.Dispose();
                return false;
            }
            instanceMutex = m;
            mutexOwned = true;
            mutexOwnerThreadId = Thread.CurrentThread.ManagedThreadId;
            return true;
        }
        catch
        {
            if (m != null) try { m.Dispose(); } catch { }
            return false;
        }
    }

    void Log(string s)
    {
        string line = DateTime.Now.ToString("HH:mm:ss.fff ") + s;
        var cb = OnLog;
        if (cb != null) cb(line);
        else { Console.WriteLine(line); Console.Out.Flush(); }
    }

    void NotifyState()
    {
        var cb = OnStateChanged;
        if (cb != null) cb();
    }

    void SetLink(string value)
    {
        if (link != value)
        {
            link = value;
            NotifyState();
        }
    }

    public void Start(string comPort)
    {
        requestedPort = NormalizeComPort(comPort);
        activeInstance = this;
        timeBeginPeriod(1);  // without this, Windows rounds every short wait up to about 16 ms
        timerPeriodSet = true;
        if (enableLocalPads) LocalPads.Start(Log, NotifyState);
        boardThread = new Thread(BoardLoop) { IsBackground = true };
        pumpThread = new Thread(Pump) { IsBackground = true };
        pipeThread = new Thread(ServePipe) { IsBackground = true };
        boardThread.Start();
        pumpThread.Start();
        pipeThread.Start();
    }

    public void WaitForStop()
    {
        stoppedEvent.Wait();
    }

    static string NormalizeComPort(string comPort)
    {
        if (string.IsNullOrWhiteSpace(comPort) || comPort.Equals("Auto", StringComparison.OrdinalIgnoreCase))
            return null;
        return comPort.Trim();
    }

    public void Reconnect(string comPort)
    {
        requestedPort = NormalizeComPort(comPort);
        CloseActivePort();
        NotifyState();
    }

    public void PauseBoard()
    {
        lock (boardStateLock)
        {
            isBoardPaused = true;
            boardAllowed.Reset();
            CloseActivePort();
            activePort = "";
            SetLink("PAUSED");
        }
        try { boardIdle.Wait(4000); } catch (ObjectDisposedException) { }
    }

    public void ResumeBoard()
    {
        lock (boardStateLock)
        {
            isBoardPaused = false;
            SetLink("NO BOARD");
            boardAllowed.Set();
        }
    }

    void ReleaseMutexIfOwner()
    {
        if (mutexOwned && instanceMutex != null && Thread.CurrentThread.ManagedThreadId == mutexOwnerThreadId)
        {
            try { instanceMutex.ReleaseMutex(); } catch { }
            mutexOwned = false;
            try { instanceMutex.Dispose(); } catch { }
            instanceMutex = null;
        }
    }

    void CloseActivePort()
    {
        lock (sendLock)
        {
            if (port != null)
            {
                try { port.Close(); } catch { }
                try { port.Dispose(); } catch { }
                port = null;
            }
        }
    }

    public void Stop()
    {
        if (Interlocked.Exchange(ref stopped, 1) == 0)
        {
            Neutral();
            lock (boardStateLock)
            {
                isBoardPaused = false;
                try { boardAllowed.Set(); } catch (ObjectDisposedException) { }
                CloseActivePort();
            }
            try { inputEvent.Set(); } catch (ObjectDisposedException) { }
            // Wake ServePipe if it is blocked in WaitForConnection() on another thread.
            if (!ReferenceEquals(Thread.CurrentThread, pipeThread))
            {
                try
                {
                    using (var wake = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut))
                        wake.Connect(150);
                }
                catch { }
            }
            if (timerPeriodSet)
            {
                timerPeriodSet = false;
                try { timeEndPeriod(1); } catch { }
            }
            if (ReferenceEquals(activeInstance, this)) activeInstance = null;
            stoppedEvent.Set();
        }
        JoinWorker(boardThread);
        JoinWorker(pumpThread);
        JoinWorker(pipeThread);
        ReleaseMutexIfOwner();
    }

    static void JoinWorker(Thread t)
    {
        if (t != null && !ReferenceEquals(Thread.CurrentThread, t) && t.IsAlive)
        {
            try { t.Join(2000); } catch { }
        }
    }

    public void Dispose()
    {
        Stop();
        ReleaseMutexIfOwner();
        bool anyAlive = (boardThread != null && boardThread.IsAlive)
            || (pumpThread != null && pumpThread.IsAlive)
            || (pipeThread != null && pipeThread.IsAlive);
        if (!anyAlive)
        {
            try { inputEvent.Dispose(); } catch { }
            try { boardAllowed.Dispose(); } catch { }
            try { boardIdle.Dispose(); } catch { }
            try { stoppedEvent.Dispose(); } catch { }
        }
    }

    void ServePipe()
    {
        while (Volatile.Read(ref stopped) == 0)
        {
            try
            {
                using (var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1))
                {
                    pipe.WaitForConnection();
                    if (Volatile.Read(ref stopped) != 0) break;
                    try
                    {
                        var rd = new StreamReader(pipe);
                        var wr = new StreamWriter(pipe);
                        string line = rd.ReadLine();
                        if (line == null) continue;
                        string trimmed = line.Trim().ToLowerInvariant();
                        if (trimmed == "stop")
                        {
                            var onStop = OnStopRequested;
                            bool allow = onStop == null || onStop();
                            if (!allow)
                            {
                                string denied = "ERROR stop cancelled";
                                Log(line + " -> " + denied);
                                wr.WriteLine(denied);
                                wr.Flush();
                                pipe.WaitForPipeDrain();
                                continue;
                            }
                            Neutral();
                            CloseActivePort();
                            Log(line + " -> OK");
                            wr.WriteLine("OK");
                            wr.Flush();
                            pipe.WaitForPipeDrain();
                            Stop();
                            return;
                        }
                        string ans;
                        try { ans = HandleCommand(trimmed); }
                        catch (Exception x) { Neutral(); ans = "ERROR " + x.GetBaseException().Message; }
                        if (trimmed != "status" && trimmed != "show") Log(line + " -> " + ans);
                        wr.WriteLine(ans);
                        wr.Flush();
                        pipe.WaitForPipeDrain();
                    }
                    catch (IOException) { Neutral(); }
                }
            }
            catch (Exception)
            {
                if (Volatile.Read(ref stopped) != 0) break;
                Thread.Sleep(50);
            }
        }
    }

    void BoardLoop()
    {
        string last = "";
        int lastRumbleLow = -1, lastRumbleHigh = -1;
        while (Volatile.Read(ref stopped) == 0)
        {
            boardIdle.Set();
            try { boardAllowed.Wait(); }
            catch (ObjectDisposedException) { break; }
            lock (boardStateLock)
            {
                if (isBoardPaused || Volatile.Read(ref stopped) != 0) continue;
                boardIdle.Reset();
            }
            SerialPort p = null;
            try
            {
                string n = requestedPort ?? BoardUpdater.OnlyPort("serve");
                // DTR and RTS are wired to the board's reset and BOOT pins, so leave them off.
                p = new SerialPort(n, 115200) { DtrEnable = false, RtsEnable = false, NewLine = "\n", ReadTimeout = 3000, WriteTimeout = 500 };
                p.Open();
                lock (boardStateLock)
                {
                    if (isBoardPaused || Volatile.Read(ref stopped) != 0)
                    {
                        try { p.Dispose(); } catch { }
                        p = null;
                        continue;
                    }
                    lock (sendLock) port = p;
                    activePort = n;
                    NotifyState();
                }
                Log("board open on " + n);
                last = "";
                while (Volatile.Read(ref stopped) == 0 && !isBoardPaused)
                {
                    // Never pause here. Short rumble pulses that wait in the queue are played back
                    // all at once, and the motors do not move. Pump asks for the status.
                    string l = p.ReadLine().Trim();
                    if (l.StartsWith("S "))
                    {
                        string nextLink = l.Substring(2);
                        lock (boardStateLock)
                        {
                            if (isBoardPaused || Volatile.Read(ref stopped) != 0) break;
                            if (nextLink != link) Log("bluetooth: " + nextLink);
                            SetLink(nextLink);
                        }
                    }
                    else if (l.StartsWith("A ")) { rumbleSetting = l.Substring(2); Log("board: " + l); }
                    else if (l.Length == 5 && l[0] == 'F')
                    {
                        try
                        {
                            byte low = Convert.ToByte(l.Substring(1, 2), 16);
                            byte high = Convert.ToByte(l.Substring(3, 2), 16);
                            LocalPads.SetRumble(low, high);  // before the log, which can be slow
                            if (low != lastRumbleLow || high != lastRumbleHigh)
                            {
                                Log("PS2 rumble request: large=" + low + "/255, small=" + high + "/255");
                                lastRumbleLow = low;
                                lastRumbleHigh = high;
                            }
                        }
                        catch (Exception x) { Log("rumble: " + x.GetBaseException().Message); }
                    }
                    else if (l.Length > 0) Log("board: " + l);
                }
            }
            catch (Exception e)
            {
                lock (boardStateLock)
                {
                    if (!isBoardPaused && Volatile.Read(ref stopped) == 0)
                    {
                        activePort = "";
                        SetLink("NO BOARD");
                        string m = e.GetBaseException().Message;
                        if (m != last) Log("board: " + m);
                        last = m;
                    }
                }
            }
            finally
            {
                lock (sendLock)
                {
                    if (ReferenceEquals(port, p)) port = null;
                    if (p != null) try { p.Dispose(); } catch { }
                }
                boardIdle.Set();
            }
            if (Volatile.Read(ref stopped) != 0) break;
            for (int w = 0; w < 20 && Volatile.Read(ref stopped) == 0 && !isBoardPaused; w++)
                Thread.Sleep(50);
        }
    }

    // Agent commands and the person's own controller are merged into one report:
    // buttons and directions are combined, and the stick pushed furthest wins.
    byte[] Merged()
    {
        var o = (byte[])state.Clone();
        foreach (var h in LocalPads.Read())
        {
            for (int i = 0; i < 4; i += 2)
            {
                int hx = h[i] - 128, hy = h[i + 1] - 128, ox = o[i] - 128, oy = o[i + 1] - 128;
                int hm = hx * hx + hy * hy;
                if (hm > 20 * 20 && hm > ox * ox + oy * oy) { o[i] = h[i]; o[i + 1] = h[i + 1]; }
            }
            o[4] = DirsToHat(HatToDirs(o[4]) | HatToDirs(h[4]));
            o[5] |= h[5]; o[6] |= h[6];
        }
        return o;
    }

    static int HatToDirs(int hat) { return new[] { 0, 1, 3, 2, 6, 4, 12, 8, 9 }[hat]; }

    public static byte DirsToHat(int d)
    {
        if ((d & 5) == 5) d &= ~5;
        if ((d & 10) == 10) d &= ~10;
        return (byte)Array.IndexOf(new[] { 0, 1, 3, 2, 6, 4, 12, 8, 9 }, d);
    }

    bool Notify()
    {
        lock (sendLock)
        {
            if (port == null) return false;
            var m = Merged();
            try { port.Write("R" + BitConverter.ToString(m).Replace("-", "") + "\n"); }
            catch (Exception) { return false; }
            lastSent = m; sinceSend.Restart();
            return link == "CONNECTED";
        }
    }

    void AskStatus()
    {
        lock (sendLock)
        {
            if (port == null) return;
            sinceAsk.Restart();
            try { port.Write("?\n"); } catch (Exception) { }
        }
    }

    void Pump()
    {
        while (Volatile.Read(ref stopped) == 0)
        {
            try { inputEvent.WaitOne(20); }
            catch (ObjectDisposedException) { break; }
            if (Volatile.Read(ref stopped) != 0) break;
            if (sinceAsk.ElapsedMilliseconds > 200) AskStatus();
            if (port == null || (sinceSend.ElapsedMilliseconds <= 100 && Merged().SequenceEqual(lastSent))) continue;
            // Some controllers report faster than the serial port can carry, which would build up a delay.
            int early = 4 - (int)sinceSend.ElapsedMilliseconds;
            if (early > 0) Thread.Sleep(early);
            Notify();
        }
    }

    public void Neutral()
    {
        state[0] = state[1] = state[2] = state[3] = 128; state[4] = state[5] = state[6] = 0;
        try { Notify(); } catch { }
    }

    void SetButtons(string combo)
    {
        int bits = 0; bool u = false, r = false, dn = false, l = false;
        foreach (var raw in combo.Split('+'))
        {
            string b = raw == "x" ? "cross" : raw == "o" ? "circle" : raw;
            if (b == "up") u = true; else if (b == "right") r = true; else if (b == "down") dn = true; else if (b == "left") l = true;
            else if (Buttons.ContainsKey(b)) bits |= 1 << Buttons[b];
            else throw new Exception("unknown button '" + raw + "'");
        }
        if ((u && dn) || (l && r)) throw new Exception("opposite directions");
        int hat = u ? (r ? 2 : l ? 8 : 1) : dn ? (r ? 4 : l ? 6 : 5) : r ? 3 : l ? 7 : 0;
        state[4] = (byte)hat; state[5] = (byte)bits; state[6] = (byte)(bits >> 8);
    }

    string Press(string combo, int ms)
    {
        SetButtons(combo);
        bool ok = Notify(); Thread.Sleep(ms); Neutral();
        return ok ? "OK" : "ERROR report not delivered";
    }

    public string RunRumbleTest()
    {
        return LocalPads.TestRumble();
    }

    public string RunRumbleOn()
    {
        if (link != "CONNECTED") return "ERROR BlueRetro is not connected: " + link;
        rumbleSetting = "";
        for (var t = Stopwatch.StartNew(); t.ElapsedMilliseconds < 6000; Thread.Sleep(20))
        {
            string s = rumbleSetting;
            // The board is not ready for the first seconds of a connection, so ask again.
            bool early = s == "FAILED not connected" && t.ElapsedMilliseconds < 4000;
            if (s == "" || early)
            {
                if (early) Thread.Sleep(500);
                rumbleSetting = null;
                lock (sendLock)
                {
                    if (port == null) return "ERROR no board";
                    port.Write("A\n");
                }
                continue;
            }
            if (s == "ON") return "OK rumble is now on in the BlueRetro";
            if (s == "ALREADY") return "OK rumble was already on in the BlueRetro";
            if (s != null && s != "WAIT") return "ERROR BlueRetro did not accept the setting: " + s;
        }
        return rumbleSetting == null
            ? "ERROR the board needs firmware 7 or newer. Run 'caintroller update' or click Update Board"
            : "ERROR this BlueRetro does not answer. Set Accessories to Rumble at blueretro.io instead. The controller may reconnect once";
    }

    public string HandleCommand(string line)
    {
        var a = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (a.Length == 0) return "ERROR empty command";
        if (line == "status mode") return headless ? "headless" : "gui";
        if (a[0] == "status") return link + ", your controllers: " + LocalPads.Names();
        if (a[0] == "show")
        {
            if (headless) return "OK headless";
            var cb = OnShowRequested;
            if (cb != null) cb();
            return "OK";
        }
        if (a[0] == "stop") { Neutral(); return "OK"; }
        if (line == "pads on" || line == "pads off") { LocalPads.Use(null, a[1] == "on"); return "OK"; }
        if (a[0] == "pads") return "ERROR use pads on or pads off";
        if (a[0] == "rumble-test") return RunRumbleTest();
        if (link != "CONNECTED") return "ERROR BlueRetro is not connected: " + link;
        if (a[0] == "rumble-on") return RunRumbleOn();
        if (a[0] == "release") { Neutral(); return "OK"; }
        if (a[0] == "press" && a.Length >= 2) return Press(a[1], Ms(a.Length > 2 ? a[2] : "100"));
        if (a[0] == "seq" && a.Length >= 2)
        {
            foreach (var b in a.Skip(1)) { var r = Press(b, 100); if (r != "OK") return r; Thread.Sleep(200); }
            return "OK";
        }
        if (a[0] == "stick" && a.Length == 5)
        {
            int at = a[1] == "l" ? 0 : a[1] == "r" ? 2 : -1;
            if (at < 0) return "ERROR stick must be l or r";
            state[at] = Axis(a[2]); state[at + 1] = Axis(a[3]);
            bool ok = Notify(); Thread.Sleep(Ms(a[4])); Neutral();
            return ok ? "OK" : "ERROR report not delivered";
        }
        return "ERROR unknown command";
    }

    static int Ms(string s) { return Math.Max(20, Math.Min(10000, int.Parse(s))); }
    static byte Axis(string s) { return (byte)Math.Max(0, Math.Min(255, 128 + int.Parse(s) * 127 / 100)); }
}

// Reads the person's own controllers. Both paths work while other windows have focus.
public static class LocalPads
{
    class Pad
    {
        public string Name;
        public volatile byte[] State;
        public SafeFileHandle OutputHandle;
        public bool Usb, CanWrite, BluetoothEnhanced, VibrationV2;
        public int OutputReportLength, UpdateVersion;
        public byte Sequence;
        public int LastLow, LastHigh;
        public bool RumbleLogged, RumbleErrorLogged;
        public readonly object OutputLock = new object();
    }
    static readonly Dictionary<string, Pad> sony = new Dictionary<string, Pad>();
    static Action<string> log;
    static Action onPadsChanged;
    static int started;

    public static void Start(Action<string> logger, Action padsChanged = null)
    {
        log = logger;
        onPadsChanged = padsChanged;
        if (Interlocked.Exchange(ref started, 1) != 0) return;
        new Thread(FindSony) { IsBackground = true }.Start();
        new Thread(PollXbox) { IsBackground = true }.Start();
    }

    static void NotifyChanged()
    {
        var cb = onPadsChanged;
        if (cb != null) cb();
    }

    // Holds which controllers reach the PS2.
    public static AppSettings Settings = new AppSettings();

    static bool Used(string name) { return !Settings.DisablePads && !Settings.IgnoredPads.Contains(name); }

    // Turns one controller on or off for the PS2, or all of them if name is null.
    public static void Use(string name, bool use)
    {
        SetRumble(0, 0); // one that is turned off must not go on vibrating
        if (name == null) Settings.DisablePads = !use;
        else Settings.IgnoredPads = Settings.IgnoredPads.Where(n => n != name).Concat(use ? new string[0] : new[] { name }).ToArray();
        try { Settings.Save(); }
        catch (Exception e) { if (log != null) log("settings not saved: " + e.GetBaseException().Message); }
        BridgeCore.NotifyInputChanged();
        NotifyChanged();
    }

    static readonly byte[][] xbox = new byte[4][];
    static string XboxName(int slot) { return "Xbox pad " + (slot + 1); }

    public static List<byte[]> Read()
    {
        var l = xbox.Where((x, i) => x != null && Used(XboxName(i))).ToList();
        lock (sony) l.AddRange(sony.Values.Where(p => p.State != null && Used(p.Name)).Select(p => p.State));
        return l;
    }

    public static List<string> Connected()
    {
        var n = Enumerable.Range(0, 4).Where(i => xbox[i] != null).Select(XboxName).ToList();
        lock (sony) n.AddRange(sony.Values.Where(p => p.State != null).Select(p => p.Name));
        return n;
    }

    public static string Names()
    {
        var n = Connected().Select(name => name + (Used(name) ? "" : " (off)")).ToList();
        return n.Count == 0 ? "none" : string.Join(", ", n);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct XState { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint i, out XState s);

    static byte Stick(short v, bool flip) { int x = (v + 32768) >> 8; return (byte)(flip ? 255 - x : x); }
    static void PollXbox()
    {
        int tick = 0;
        while (true)
        {
            for (uint i = 0; i < 4; i++)
            {
                // Empty slots are slow to query, so check them about once a second.
                if (xbox[i] == null && tick % 256 != 0) continue;
                XState x;
                if (XInputGetState(i, out x) != 0)
                {
                    if (xbox[i] != null) { if (log != null) log(XboxName((int)i) + " gone"); xbox[i] = null; NotifyChanged(); }
                    continue;
                }
                bool found = xbox[i] == null;
                int w = x.Buttons, b = 0;
                int d = ((w & 1) != 0 ? 1 : 0) | ((w & 8) != 0 ? 2 : 0) | ((w & 2) != 0 ? 4 : 0) | ((w & 4) != 0 ? 8 : 0);
                if ((w & 0x1000) != 0) b |= 1 << 0;   // A = cross
                if ((w & 0x2000) != 0) b |= 1 << 1;   // B = circle
                if ((w & 0x4000) != 0) b |= 1 << 3;   // X = square
                if ((w & 0x8000) != 0) b |= 1 << 4;   // Y = triangle
                if ((w & 0x0100) != 0) b |= 1 << 6;
                if ((w & 0x0200) != 0) b |= 1 << 7;
                if (x.LT > 40) b |= 1 << 8;
                if (x.RT > 40) b |= 1 << 9;
                if ((w & 0x0020) != 0) b |= 1 << 10;
                if ((w & 0x0010) != 0) b |= 1 << 11;
                if ((w & 0x0040) != 0) b |= 1 << 13;
                if ((w & 0x0080) != 0) b |= 1 << 14;
                var now = new byte[] { Stick(x.LX, false), Stick(x.LY, true), Stick(x.RX, false), Stick(x.RY, true),
                    BridgeCore.DirsToHat(d), (byte)b, (byte)(b >> 8) };
                bool changed = found || !now.SequenceEqual(xbox[i]);
                xbox[i] = now;
                if (found) { if (log != null) log(XboxName((int)i) + " found"); NotifyChanged(); }
                if (changed) BridgeCore.NotifyInputChanged();
            }
            tick++; Thread.Sleep(4);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string n, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool WriteFile(SafeFileHandle h, byte[] data, uint count, out uint written, IntPtr overlapped);
    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_SetOutputReport(SafeFileHandle h, byte[] report, uint length);
    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_GetFeature(SafeFileHandle h, byte[] report, uint length);
    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr preparsedData);
    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_FreePreparsedData(IntPtr preparsedData);
    [DllImport("hid.dll", SetLastError = true)]
    static extern int HidP_GetCaps(IntPtr preparsedData, out HidpCaps caps);

    [StructLayout(LayoutKind.Sequential)]
    struct HidpCaps
    {
        public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices;
        public ushort NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
    }

    static uint Crc32Byte(uint crc, byte value)
    {
        crc ^= value;
        for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xEDB88320u : 0u);
        return crc;
    }

    static uint DualSenseBluetoothCrc(byte[] report, int length)
    {
        uint crc = Crc32Byte(0xFFFFFFFFu, 0xA2);
        for (int i = 0; i < length; i++) crc = Crc32Byte(crc, report[i]);
        return ~crc;
    }

    static bool GetFeatureReport(SafeFileHandle h, byte reportId, out byte[] report)
    {
        report = new byte[64];
        report[0] = reportId;
        return HidD_GetFeature(h, report, (uint)report.Length);
    }

    static int GetOutputReportByteLength(SafeFileHandle h)
    {
        IntPtr preparsed = IntPtr.Zero;
        if (!HidD_GetPreparsedData(h, out preparsed) || preparsed == IntPtr.Zero) return 0;
        try
        {
            HidpCaps caps;
            int status = HidP_GetCaps(preparsed, out caps);
            return status == 0x00110000 ? caps.OutputReportByteLength : 0;
        }
        finally { HidD_FreePreparsedData(preparsed); }
    }

    static void InitializeDualSenseOutput(Pad p, SafeFileHandle readHandle, string id)
    {
        byte[] feature;
        bool calibrationRead = false;
        if (!p.Usb) calibrationRead = GetFeatureReport(readHandle, 0x05, out feature);
        bool firmwareRead = GetFeatureReport(readHandle, 0x20, out feature);
        p.UpdateVersion = firmwareRead ? feature[44] | (feature[45] << 8) : 0;

        // A feature read switches Bluetooth DualSense controllers from their simple
        // 0x01 input mode to the enhanced 0x31 mode required for full output support.
        p.BluetoothEnhanced = p.Usb || calibrationRead || firmwareRead;
        bool edge = id.Contains("pid_0df2") || id.Contains("pid&0df2");
        // If Bluetooth firmware info is unavailable, follow SDL's conservative assumption
        // that the controller is on updated firmware and use the V2 compatible mode.
        p.VibrationV2 = edge || (p.UpdateVersion == 0 && !p.Usb) || p.UpdateVersion >= 0x0215;

        p.OutputReportLength = GetOutputReportByteLength(readHandle);
        if (p.OutputReportLength <= 0) p.OutputReportLength = p.Usb ? 48 : 547;

        if (log != null)
        {
            log(p.Name + " HID output length " + p.OutputReportLength
                + ", rumble V" + (p.VibrationV2 ? "2" : "1")
                + (p.Usb ? "" : (p.BluetoothEnhanced ? ", Bluetooth enhanced mode enabled" : ", WARNING: Bluetooth enhanced mode not confirmed")));
        }
    }

    static bool WriteHidOutput(Pad p, byte[] report, out int error)
    {
        int length = Math.Max(report.Length, p.OutputReportLength);
        byte[] buffer = new byte[length];
        Buffer.BlockCopy(report, 0, buffer, 0, report.Length);
        uint written;
        bool ok = WriteFile(p.OutputHandle, buffer, (uint)buffer.Length, out written, IntPtr.Zero)
            && written == (uint)buffer.Length;
        error = ok ? 0 : Marshal.GetLastWin32Error();
        return ok;
    }

    static Pad[] RumblePads()
    {
        lock (sony) return sony.Values.Where(p => p.CanWrite && p.OutputHandle != null
            && !p.OutputHandle.IsClosed && !p.OutputHandle.IsInvalid && Used(p.Name)).ToArray();
    }

    public static string TestRumble()
    {
        if (RumblePads().Length == 0) return "ERROR no DualSense that is turned on here takes vibration";

        bool ok = true;
        try
        {
            if (!SetRumble(0, 255)) ok = false;
            Thread.Sleep(250);
            if (!SetRumble(255, 0)) ok = false;
            Thread.Sleep(250);
            if (!SetRumble(255, 255)) ok = false;
            Thread.Sleep(250);
        }
        finally
        {
            if (!SetRumble(0, 0)) ok = false;
        }
        return ok ? "OK Windows accepted the HID writes; check for three motor pulses"
            : "ERROR one or more HID writes failed; see the cAIntroller log";
    }

    public static bool SetRumble(byte lowFrequency, byte highFrequency)
    {
        bool allOk = true;
        foreach (var p in RumblePads())
        {
            lock (p.OutputLock)
            {
                if (p.LastLow == lowFrequency && p.LastHigh == highFrequency) continue;
                byte[] report;
                int writeError = 0, controlError = 0;
                bool ok;
                string method = "interrupt";
                if (p.Usb)
                {
                    // USB report: ID, common flags, weak motor, strong motor, reserved bytes.
                    // 48 bytes is the DualSense's own length. Windows sends no more than that, so a longer
                    // buffer looks like a failed write.
                    report = new byte[48];
                    report[0] = 0x02;
                    report[1] = p.VibrationV2 ? (byte)0x02 : (byte)0x03;
                    report[3] = highFrequency;
                    report[4] = lowFrequency;
                    if (p.VibrationV2) report[39] = 0x04; // valid_flag2: compatible vibration v2
                }
                else
                {
                    // Bluetooth report: ID, sequence, tag, common block, reserved bytes, CRC32.
                    report = new byte[78];
                    report[0] = 0x31;
                    report[1] = (byte)((p.Sequence++ & 0x0F) << 4);
                    report[2] = 0x10;
                    report[3] = p.VibrationV2 ? (byte)0x02 : (byte)0x03;
                    report[5] = highFrequency; // weak/right motor
                    report[6] = lowFrequency;  // strong/left motor
                    if (p.VibrationV2) report[41] = 0x04; // valid_flag2: compatible vibration v2
                    uint crc = DualSenseBluetoothCrc(report, report.Length - 4);
                    report[report.Length - 4] = (byte)crc;
                    report[report.Length - 3] = (byte)(crc >> 8);
                    report[report.Length - 2] = (byte)(crc >> 16);
                    report[report.Length - 1] = (byte)(crc >> 24);
                }

                try
                {
                    // WriteFile uses the HID interrupt output path. Windows requires the
                    // collection's longest output-report length, not just this report's length.
                    ok = WriteHidOutput(p, report, out writeError);
                    if (!ok)
                    {
                        // Keep the control-transfer path as a compatibility fallback only.
                        method = "control fallback";
                        int length = Math.Max(report.Length, p.OutputReportLength);
                        byte[] buffer = new byte[length];
                        Buffer.BlockCopy(report, 0, buffer, 0, report.Length);
                        ok = HidD_SetOutputReport(p.OutputHandle, buffer, (uint)buffer.Length);
                        if (!ok) controlError = Marshal.GetLastWin32Error();
                    }
                }
                catch (Exception e)
                {
                    ok = false;
                    writeError = Marshal.GetLastWin32Error();
                    if (log != null) log(p.Name + " rumble output exception: " + e.GetBaseException().Message);
                }

                if (ok)
                {
                    p.LastLow = lowFrequency;
                    p.LastHigh = highFrequency;
                    p.RumbleErrorLogged = false;
                    if (!p.RumbleLogged)
                    {
                        if (log != null) log(p.Name + " HID " + method + " write accepted; motors not independently observable");
                        p.RumbleLogged = true;
                    }
                }
                else
                {
                    allOk = false;
                    if (!p.RumbleErrorLogged)
                    {
                        if (log != null) log(p.Name + " rumble output failed: WriteFile error " + writeError
                            + (controlError != 0 ? ", HidD_SetOutputReport error " + controlError : ""));
                        p.RumbleErrorLogged = true;
                    }
                }
            }
        }
        return allOk;
    }

    static void FindSony()
    {
        const string sel = "System.Devices.InterfaceClassGuid:=\"{4D1E55B2-F16F-11CF-88CB-001111000030}\" AND System.Devices.InterfaceEnabled:=System.StructuredQueryType.Boolean#True";
        while (true)
        {
            try
            {
                var op = DeviceInformation.FindAllAsync(sel);
                while (op.Status == AsyncStatus.Started) Thread.Sleep(20);
                foreach (var d in op.GetResults())
                {
                    string id = d.Id.ToLowerInvariant();
                    // DualSense and DualSense Edge, by USB or Bluetooth
                    if (!id.Contains("054c") || !(id.Contains("pid_0ce6") || id.Contains("pid&0ce6") || id.Contains("pid_0df2") || id.Contains("pid&0df2"))) continue;
                    lock (sony) { if (sony.ContainsKey(id)) continue; }
                    // Prefer one read/write handle. If the driver refuses that, open separate
                    // read and write handles so controller input remains available.
                    var h = CreateFileW(d.Id, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    SafeFileHandle output = h;
                    bool canWrite = !h.IsInvalid;
                    if (h.IsInvalid)
                    {
                        h.Dispose();
                        h = CreateFileW(d.Id, 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        if (h.IsInvalid) { h.Dispose(); continue; }
                        output = CreateFileW(d.Id, 0x40000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        canWrite = !output.IsInvalid;
                    }
                    bool bluetoothPath = id.Contains("{00001124-0000-1000-8000-00805f9b34fb}")
                        || id.Contains("{00001812-0000-1000-8000-00805f9b34fb}")
                        || id.Contains("bthenum") || id.Contains("bthledevice");
                    bool usb = id.Contains("vid_054c") && !bluetoothPath;
                    string kind = "DualSense (" + (usb ? "USB" : "Bluetooth") + ")", name = kind;
                    lock (sony) for (int i = 2; sony.Values.Any(s => s.Name == name); i++) name = kind + " " + i;
                    var p = new Pad {
                        Name = name,
                        Usb = usb, CanWrite = canWrite, OutputHandle = canWrite ? output : null
                    };
                    if (!canWrite && !ReferenceEquals(output, h)) try { output.Dispose(); } catch { }
                    InitializeDualSenseOutput(p, h, id);
                    lock (sony) sony[id] = p;
                    if (log != null) log(p.Name + (canWrite ? " found" : " found (input only; rumble output unavailable)"));
                    NotifyChanged();
                    string key = id;
                    new Thread(() => ReadSony(key, p, h, usb)) { IsBackground = true }.Start();
                }
            }
            catch (Exception e) { if (log != null) log("controller search: " + e.GetBaseException().Message); }
            Thread.Sleep(3000);
        }
    }

    static void ReadSony(string id, Pad p, SafeFileHandle h, bool usb)
    {
        int[] hats = { 1, 2, 3, 4, 5, 6, 7, 8, 0, 0, 0, 0, 0, 0, 0, 0 };
        bool announcedState = false;
        try
        {
            using (var f = new FileStream(h, FileAccess.Read, 1, false))
            {
                var r = new byte[547];
                while (true)
                {
                    int n = f.Read(r, 0, r.Length);
                    if (n <= 0) break;
                    int st, bt; // where the sticks and the button bytes start
                    if (r[0] == 0x31) { st = 2; bt = 9; }
                    else if (r[0] == 0x01 && usb) { st = 1; bt = 8; }
                    else if (r[0] == 0x01) { st = 1; bt = 5; }
                    else continue;
                    int a = r[bt], c = r[bt + 1], b = 0;
                    if ((a & 0x20) != 0) b |= 1 << 0;
                    if ((a & 0x40) != 0) b |= 1 << 1;
                    if ((a & 0x10) != 0) b |= 1 << 3;
                    if ((a & 0x80) != 0) b |= 1 << 4;
                    if ((c & 0x01) != 0) b |= 1 << 6;
                    if ((c & 0x02) != 0) b |= 1 << 7;
                    if ((c & 0x04) != 0) b |= 1 << 8;
                    if ((c & 0x08) != 0) b |= 1 << 9;
                    if ((c & 0x10) != 0) b |= 1 << 10;
                    if ((c & 0x20) != 0) b |= 1 << 11;
                    if ((c & 0x40) != 0) b |= 1 << 13;
                    if ((c & 0x80) != 0) b |= 1 << 14;
                    var now = new byte[] { r[st], r[st + 1], r[st + 2], r[st + 3], (byte)hats[a & 15], (byte)b, (byte)(b >> 8) };
                    bool changed = p.State == null || !now.SequenceEqual(p.State);
                    p.State = now;
                    if (!announcedState) { announcedState = true; NotifyChanged(); }
                    if (changed) BridgeCore.NotifyInputChanged();
                }
            }
        }
        catch (Exception) { }
        p.State = null;
        if (p.OutputHandle != null && !ReferenceEquals(p.OutputHandle, h))
        {
            lock (p.OutputLock) try { p.OutputHandle.Dispose(); } catch { }
        }
        lock (sony) sony.Remove(id);
        if (log != null) log(p.Name + " gone");
        NotifyChanged();
    }
}
