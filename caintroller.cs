// caintroller: CLI entrypoint for driving the USB-to-Bluetooth gamepad board in bridge/,
// merging in the person's own controller, and capturing the OBS window.
// Build with build.ps1 (uses the C# compiler included with Windows).
using System;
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
            if (cmd == "self-update") return SelfUpdate(args.Skip(1).ToArray());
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
        ProcessLauncher.LaunchDetachedNoInherit(guiExe, guiArgs);
        return 0;
    }

    static int SelfUpdate(string[] a)
    {
        string flag = a.Length == 0 ? "" : a[0].ToLowerInvariant();
        if (a.Length > 1 || (a.Length == 1 && flag != "--check" && flag != "--force"))
        {
            Console.Error.WriteLine("Usage: caintroller self-update [--check|--force]");
            return 1;
        }

        string current = AppMeta.Version();
        var info = AppUpdater.FetchLatestRelease(10000);
        if (!AppUpdater.IsUpdateAvailable(current, info.BuildNumber, flag == "--force"))
        {
            if (AppUpdater.ParseBuildNumber(current) > 0)
                Console.WriteLine("OK up to date (" + current + ")");
            else if (flag == "--check")
                Console.WriteLine("OK running local build (" + current + "), latest release is " + info.Name);
            else
                throw new InvalidOperationException("running local build (" + current + "). Use --force to install " + info.Name);
            return 0;
        }

        if (flag == "--check")
            Console.WriteLine("UPDATE AVAILABLE: " + info.Name + " (current: " + current + ")");
        else
        {
            if (flag != "--force" && !AppUpdater.IsInstalledCopy())
                throw new InvalidOperationException("portable copy. Replace the zip or use --force for a separate installation.");
            string tempExe = AppUpdater.DownloadAndVerifyInstaller(info, Console.WriteLine);
            string mode;
            try
            {
                mode = BridgeCore.QueryRunningMode(PipeName(), MutexName());
                if (mode != "stopped")
                {
                    string stopResp;
                    int stopRc = PipeClient.Send("stop", PipeName(), 3000, out stopResp);
                    if (stopRc != 0 && BridgeCore.IsRunning(MutexName()))
                        throw new InvalidOperationException("could not stop running cAIntroller (" + stopResp + ")");
                    if (!BridgeCore.WaitUntilStopped(MutexName(), 4000))
                        throw new InvalidOperationException("cAIntroller is still running. Finish any board update and quit before updating.");
                }
            }
            catch
            {
                try { if (File.Exists(tempExe)) File.Delete(tempExe); } catch { }
                throw;
            }
            AppUpdater.LaunchInstallerDetached(tempExe, relaunchGui: mode == "gui", startInTray: false);
            Console.WriteLine("OK started installer for " + info.Name);
            if (mode == "headless")
                Console.WriteLine("Restart 'caintroller serve' after installation.");
            else if (mode == "unknown")
                Console.WriteLine("Could not determine whether cAIntroller was running in GUI or console mode. Reopen cAIntroller or restart 'caintroller serve' after installation.");
        }
        if (info.FirmwareChanged)
            Console.WriteLine("Board firmware also changed. Run 'caintroller update' or click Update Board after updating.");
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
        Console.WriteLine("caintroller pads on|off                   let your own controllers play along, or not");
        Console.WriteLine("caintroller shot FILE.png                 save the OBS window");
        Console.WriteLine("caintroller stop                          stop cAIntroller");
        Console.WriteLine("caintroller update [COM5] [FILE.bin]      update the board (close cAIntroller first)");
        Console.WriteLine("caintroller self-update [--check|--force] check for or install the newest app build");
        Console.WriteLine("caintroller version                       show which build this is");
        Console.WriteLine("caintroller rumble-test                   test the connected DualSense motors");
        Console.WriteLine("caintroller rumble-on                     turn on rumble in the BlueRetro (once)");
        Console.WriteLine("caintroller --help                        show this command list");
        Console.WriteLine("buttons: up down left right " + string.Join(" ", BridgeCore.Buttons.Keys));
    }

    static int Serve(string name)
    {
        bool enablePads = Environment.GetEnvironmentVariable("CAINTROLLER_DISABLE_PADS") != "1";
        LocalPads.Settings = AppSettings.Load();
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
