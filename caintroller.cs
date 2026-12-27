// caintroller: CLI entrypoint for driving the USB-to-Bluetooth gamepad board in bridge/,
// merging in the person's own controller, and capturing the OBS window.
// Build with build.ps1 (uses the C# compiler included with Windows).
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

static class Program
{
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
            if (PipeClient.Send("show", PipeName(), 500, out resp) == 0)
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
        var psi = new ProcessStartInfo(guiExe, string.Join(" ", guiArgs))
        {
            UseShellExecute = false
        };
        Process.Start(psi);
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
        string name = a.FirstOrDefault(x => x.StartsWith("COM", StringComparison.OrdinalIgnoreCase) && !x.EndsWith(".bin"));
        string file = a.FirstOrDefault(x => x.EndsWith(".bin", StringComparison.OrdinalIgnoreCase));
        BoardUpdater.Update(name, file, Console.WriteLine);
        return 0;
    }
}
