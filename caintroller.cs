// caintroller: CLI entrypoint for driving the USB-to-Bluetooth gamepad board in bridge/,
// merging in the person's own controller, and capturing the OBS window.
// Build with build.ps1 (uses the C# compiler included with Windows).
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

static class Program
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

    static void LaunchDetachedNoInherit(string exePath, string[] args)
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
    static string PipeName()
    {
        string v = Environment.GetEnvironmentVariable("CAINTROLLER_PIPE");
        return string.IsNullOrWhiteSpace(v) ? BridgeCore.DefaultPipeName : v;
    }

    static string MutexName()
    {
        string v = Environment.GetEnvironmentVariable("CAINTROLLER_MUTEX");
        return string.IsNullOrWhiteSpace(v) ? BridgeCore.DefaultMutexName : v;
    }

    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0) return LaunchOrFocusGui(new string[0], fallbackToUsage: true);
            string cmd = args[0].ToLowerInvariant();
            if (cmd == "help" || cmd == "-h" || cmd == "--help") { Usage(); return 0; }
            if (cmd == "gui") return LaunchOrFocusGui(args.Skip(1).ToArray(), fallbackToUsage: false);
            if (cmd == "serve") return Serve(args.Length > 1 ? args[1] : null);
            if (cmd == "version") { Console.WriteLine("cAIntroller " + AppMeta.Version()); return 0; }
            if (cmd == "update") return UpdateBoard(args.Skip(1).ToArray());
            if (cmd == "shot") return ScreenShot.CaptureObs(args.Length > 1 ? args[1] : "ps2.png");
            string resp;
            int rc = PipeClient.Send(string.Join(" ", args), PipeName(), 3000, out resp);
            Console.WriteLine(resp);
            return rc;
        }
        catch (Exception e) { Console.Error.WriteLine("ERROR " + e.GetBaseException().Message); return 1; }
    }

    static int LaunchOrFocusGui(string[] guiArgs, bool fallbackToUsage)
    {
        bool startTray = guiArgs.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        if (!startTray)
        {
            string resp;
            if (PipeClient.Send("show", PipeName(), 500, out resp) == 0 && (resp == "OK" || resp == "OK headless"))
            {
                if (resp == "OK headless")
                    Console.WriteLine("cAIntroller is already running in console mode.");
                return 0;
            }
        }
        string guiExe = Path.Combine(AppMeta.InstallDir(), "cAIntroller-gui.exe");
        if (!File.Exists(guiExe))
        {
            if (fallbackToUsage) { Usage(); return 2; }
            Console.Error.WriteLine("ERROR cAIntroller-gui.exe not found");
            return 1;
        }
        LaunchDetachedNoInherit(guiExe, guiArgs);
        return 0;
    }

    static void Usage()
    {
        Console.WriteLine("caintroller                               open or focus the cAIntroller window");
        Console.WriteLine("caintroller gui [--tray] [COM5]           open the cAIntroller window");
        Console.WriteLine("caintroller serve [COM5]                  run the controller in this console");
        Console.WriteLine("caintroller status                        is the BlueRetro connected?");
        Console.WriteLine("caintroller press BUTTON[+BUTTON] [MS]    press and release (default 100 ms)");
        Console.WriteLine("caintroller seq BUTTON BUTTON ...         press several in order");
        Console.WriteLine("caintroller stick l|r X Y MS              tilt a stick, -100..100, then centre it");
        Console.WriteLine("caintroller release                       let go of everything");
        Console.WriteLine("caintroller shot FILE.png                 save the OBS window");
        Console.WriteLine("caintroller stop                          stop cAIntroller");
        Console.WriteLine("caintroller update [COM5] [FILE.bin]      update the board (close cAIntroller first)");
        Console.WriteLine("caintroller version                       show which build this is");
        Console.WriteLine("caintroller rumble-test                   test the connected DualSense motors");
        Console.WriteLine("caintroller rumble-on                     turn on rumble in the BlueRetro (once)");
        Console.WriteLine("caintroller --help                        show this command list");
        Console.WriteLine("buttons: up down left right " + string.Join(" ", BridgeCore.Buttons.Keys));
    }

    static int Serve(string name)
    {
        bool enablePads = Environment.GetEnvironmentVariable("CAINTROLLER_DISABLE_PADS") != "1";
        using (var bridge = new BridgeCore(PipeName(), MutexName(), headless: true, enableLocalPads: enablePads))
        {
            if (!bridge.TryAcquireSingleInstance())
            {
                Console.Error.WriteLine("ERROR cAIntroller is already running");
                return 1;
            }
            Console.CancelKeyPress += (s, e) => { e.Cancel = true; bridge.Stop(); };
            bridge.Start(name);
            bridge.WaitForStop();
        }
        return 0;
    }

    static int UpdateBoard(string[] a)
    {
        string name, file;
        BoardUpdater.ParseUpdateArgs(a, out name, out file);
        BoardUpdater.Update(name, file, Console.WriteLine);
        return 0;
    }
}
