// caintroller: CLI entrypoint for driving the USB-to-Bluetooth gamepad board in bridge/,
// merging in the person's own controller, and capturing the OBS window.
// Build with build.ps1 (uses the C# compiler included with Windows).
using System;
using System.Linq;

static class Program
{
    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0) { Usage(); return 2; }
            if (args[0] == "serve") return Serve(args.Length > 1 ? args[1] : null);
            if (args[0] == "version") { Console.WriteLine("cAIntroller " + AppMeta.Version()); return 0; }
            if (args[0] == "update") return UpdateBoard(args.Skip(1).ToArray());
            if (args[0] == "shot") return ScreenShot.CaptureObs(args.Length > 1 ? args[1] : "ps2.png");
            string resp;
            int rc = PipeClient.Send(string.Join(" ", args), BridgeCore.DefaultPipeName, 3000, out resp);
            Console.WriteLine(resp);
            return rc;
        }
        catch (Exception e) { Console.Error.WriteLine("ERROR " + e.GetBaseException().Message); return 1; }
    }

    static void Usage()
    {
        Console.WriteLine("caintroller serve [COM5]                  run the controller (keep it running)");
        Console.WriteLine("caintroller status                        is the BlueRetro connected?");
        Console.WriteLine("caintroller press BUTTON[+BUTTON] [MS]    press and release (default 100 ms)");
        Console.WriteLine("caintroller seq BUTTON BUTTON ...         press several in order");
        Console.WriteLine("caintroller stick l|r X Y MS              tilt a stick, -100..100, then centre it");
        Console.WriteLine("caintroller release                       let go of everything");
        Console.WriteLine("caintroller shot FILE.png                 save the OBS window");
        Console.WriteLine("caintroller stop                          end serve");
        Console.WriteLine("caintroller update [COM5] [FILE.bin]      update the board (close serve first)");
        Console.WriteLine("caintroller version                       show which build this is");
        Console.WriteLine("caintroller rumble-test                   test the connected DualSense motors");
        Console.WriteLine("caintroller rumble-on                     turn on rumble in the BlueRetro (once)");
        Console.WriteLine("buttons: up down left right " + string.Join(" ", BridgeCore.Buttons.Keys));
    }

    static int Serve(string name)
    {
        using (var bridge = new BridgeCore(BridgeCore.DefaultPipeName, BridgeCore.DefaultMutexName, headless: true, enableLocalPads: true))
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
