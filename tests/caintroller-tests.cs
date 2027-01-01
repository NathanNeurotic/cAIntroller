using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;

static class TestRunner
{
    static int passed = 0;
    static int failed = 0;

    static void Assert(bool cond, string msg)
    {
        if (!cond) throw new Exception(msg);
    }

    static void AssertEqual<T>(T expected, T actual, string msg)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception(msg + " (expected: " + expected + ", actual: " + actual + ")");
    }

    static void Run(string name, Action test)
    {
        try
        {
            test();
            passed++;
            Console.WriteLine("PASS " + name);
        }
        catch (Exception e)
        {
            failed++;
            Console.WriteLine("FAIL " + name + ": " + e.GetBaseException().Message);
        }
    }

    static void TestSettingsDefaultsWhenMissing()
    {
        string path = Path.Combine(Path.GetTempPath(), "caintroller-missing-" + Guid.NewGuid().ToString("N") + ".ini");
        var s = AppSettings.Load(path);
        AssertEqual(true, s.CloseToTray, "default CloseToTray");
        AssertEqual(true, s.MinimizeToTray, "default MinimizeToTray");
        AssertEqual("Auto", s.ComPort, "default ComPort");
    }

    static void TestSettingsRoundTripAndMalformedInput()
    {
        string dir = Path.Combine(Path.GetTempPath(), "caintroller-settings-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "settings.ini");
        try
        {
            var s = new AppSettings { CloseToTray = false, MinimizeToTray = false, ComPort = "COM7", DisablePads = true, IgnoredPads = new[] { "Xbox pad 1", "DualSense (USB)" } };
            s.Save(path);
            var loaded = AppSettings.Load(path);
            AssertEqual(false, loaded.CloseToTray, "roundtrip CloseToTray");
            AssertEqual(false, loaded.MinimizeToTray, "roundtrip MinimizeToTray");
            AssertEqual("COM7", loaded.ComPort, "roundtrip ComPort");
            AssertEqual(true, loaded.DisablePads, "roundtrip DisablePads");
            AssertEqual("Xbox pad 1|DualSense (USB)", string.Join("|", loaded.IgnoredPads), "roundtrip IgnoredPads");

            File.WriteAllText(path, "\n# comment\ngarbage line\nCloseToTray=notabool\nMinimizeToTray=FALSE\nComPort=   \nUnknownKey=123\n");
            var malformed = AppSettings.Load(path);
            AssertEqual(true, malformed.CloseToTray, "malformed CloseToTray falls back to default");
            AssertEqual(false, malformed.MinimizeToTray, "valid MinimizeToTray still parsed");
            AssertEqual("Auto", malformed.ComPort, "blank ComPort falls back to Auto");
            AssertEqual(false, malformed.DisablePads, "DisablePads is off in an older settings file");
            AssertEqual(0, malformed.IgnoredPads.Length, "an older settings file ignores no controller");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    // Two fake Xbox pads in the slots that the real ones use. The cross button of either would reach the PS2.
    static void TestPadsCanBeTurnedOff()
    {
        string dir = Path.Combine(Path.GetTempPath(), "caintroller-pads-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(dir, "settings.ini"), before = Environment.GetEnvironmentVariable("CAINTROLLER_SETTINGS");
        var slots = (byte[][])typeof(LocalPads).GetField("xbox", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        string pipe = "ci-pads-" + Guid.NewGuid().ToString("N"), resp;
        try
        {
            Environment.SetEnvironmentVariable("CAINTROLLER_SETTINGS", file);
            LocalPads.Settings = new AppSettings();
            slots[0] = new byte[] { 128, 128, 128, 128, 0, 1, 0 };
            slots[2] = new byte[] { 128, 128, 128, 128, 0, 2, 0 };
            AssertEqual(2, LocalPads.Read().Count, "both pads play along at first");

            LocalPads.Use("Xbox pad 1", false);
            AssertEqual(1, LocalPads.Read().Count, "only the other pad is left");
            AssertEqual(2, (int)LocalPads.Read()[0][5], "it is the right one");
            AssertEqual("Xbox pad 1 (off), Xbox pad 3", LocalPads.Names(), "status marks the one that is off");

            using (var bridge = new BridgeCore(pipe, @"Local\" + pipe, headless: true, enableLocalPads: false))
            {
                bridge.Start("COM999");
                AssertEqual(0, PipeClient.Send("pads off", pipe, 2000, out resp), "pads off works without the board");
                AssertEqual(0, LocalPads.Read().Count, "no pad plays along");
                AssertEqual(true, AppSettings.Load(file).DisablePads, "pads off is saved");
                AssertEqual(0, PipeClient.Send("pads on", pipe, 2000, out resp), "pads on");
                AssertEqual(1, LocalPads.Read().Count, "the pad turned off by itself stays off");
                AssertEqual(1, PipeClient.Send("pads maybe", pipe, 2000, out resp), "anything else is an error");
                bridge.Stop();
            }
            LocalPads.Use("Xbox pad 1", true);
            AssertEqual(2, LocalPads.Read().Count, "both pads are back");
        }
        finally
        {
            slots[0] = slots[2] = null;
            LocalPads.Settings = new AppSettings();
            Environment.SetEnvironmentVariable("CAINTROLLER_SETTINGS", before);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    static void TestStartupRegistryRoundTrip()
    {
        string subKey = @"Software\cAIntrollerTest-" + Guid.NewGuid().ToString("N");
        string exe = @"C:\App\cAIntroller-gui.exe";
        try
        {
            AssertEqual(false, StartupRegistry.IsEnabled(subKey, "cAIntroller"), "initially disabled");
            StartupRegistry.SetEnabled(true, exe, subKey, "cAIntroller");
            AssertEqual(true, StartupRegistry.IsEnabled(subKey, "cAIntroller"), "enabled after SetEnabled(true)");
            AssertEqual(true, StartupRegistry.IsEnabled(subKey, "cAIntroller", exe), "matches registered exe path");
            AssertEqual(false, StartupRegistry.IsEnabled(subKey, "cAIntroller", @"C:\Other\cAIntroller-gui.exe"), "does not match different exe path");
            using (var k = Registry.CurrentUser.OpenSubKey(subKey, false))
            {
                Assert(k != null, "test key exists");
                AssertEqual("\"" + exe + "\" --tray", (string)k.GetValue("cAIntroller"), "exact Run value");
            }
            StartupRegistry.SetEnabled(false, exe, subKey, "cAIntroller");
            AssertEqual(false, StartupRegistry.IsEnabled(subKey, "cAIntroller"), "disabled after SetEnabled(false)");
        }
        finally
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(subKey, false); } catch { }
        }
    }

    static void TestBridgeMutexAndAbandonedRecovery()
    {
        string mutexName = @"Local\cAIntroller-Test-" + Guid.NewGuid().ToString("N");
        string pipeName = "caintroller-test-" + Guid.NewGuid().ToString("N");
        using (var first = new BridgeCore(pipeName, mutexName, headless: true, enableLocalPads: false))
        {
            AssertEqual(true, first.TryAcquireSingleInstance(), "first acquires mutex");
            bool secondAcquired = true;
            var other = new Thread(() =>
            {
                using (var second = new BridgeCore(pipeName, mutexName, headless: true, enableLocalPads: false))
                    secondAcquired = second.TryAcquireSingleInstance();
            });
            other.Start();
            other.Join();
            AssertEqual(false, secondAcquired, "second blocked by mutex");
        }

        string abandonedMutex = @"Local\cAIntroller-Abandoned-" + Guid.NewGuid().ToString("N");
        var t = new Thread(() =>
        {
            bool created;
            var m = new Mutex(true, abandonedMutex, out created);
            GC.KeepAlive(m);
            // Exit thread without releasing mutex to simulate killed process.
        });
        t.Start();
        t.Join();

        using (var recovered = new BridgeCore(pipeName, abandonedMutex, headless: true, enableLocalPads: false))
        {
            AssertEqual(true, recovered.TryAcquireSingleInstance(), "recovers abandoned mutex");
        }
    }

    static void TestPipeShowStopAndStatus()
    {
        string pipeName = "caintroller-pipe-" + Guid.NewGuid().ToString("N");
        string mutexName = @"Local\cAIntroller-Pipe-" + Guid.NewGuid().ToString("N");
        bool showFired = false;
        var stopEvent = new ManualResetEventSlim(false);
        using (var guiBridge = new BridgeCore(pipeName, mutexName, headless: false, enableLocalPads: false))
        {
            AssertEqual(true, guiBridge.TryAcquireSingleInstance(), "acquire gui mutex");
            guiBridge.OnShowRequested = () => showFired = true;
            guiBridge.OnStopRequested = () => { stopEvent.Set(); return true; };
            guiBridge.Start("COM999");

            string resp;
            int rc = PipeClient.Send("status", pipeName, 3000, out resp);
            AssertEqual(0, rc, "status rc");
            Assert(resp.StartsWith("NO BOARD"), "status starts with NO BOARD, got: " + resp);
            AssertEqual(0, PipeClient.Send("status mode", pipeName, 3000, out resp), "GUI mode query");
            AssertEqual("gui", resp, "a window can relaunch after self-update");
            Assert(!showFired, "mode query keeps a hidden window in the tray");

            rc = PipeClient.Send("show", pipeName, 3000, out resp);
            AssertEqual(0, rc, "show rc");
            AssertEqual("OK", resp, "gui show reply");
            AssertEqual(true, showFired, "OnShowRequested fired");

            rc = PipeClient.Send("stop", pipeName, 3000, out resp);
            AssertEqual(0, rc, "stop rc");
            AssertEqual("OK", resp, "stop reply");
            AssertEqual(true, stopEvent.Wait(1000), "OnStopRequested fired");
        }

        string pipeName2 = "caintroller-pipe2-" + Guid.NewGuid().ToString("N");
        string mutexName2 = @"Local\cAIntroller-Pipe2-" + Guid.NewGuid().ToString("N");
        using (var headlessBridge = new BridgeCore(pipeName2, mutexName2, headless: true, enableLocalPads: false))
        {
            AssertEqual(true, headlessBridge.TryAcquireSingleInstance(), "acquire headless mutex");
            headlessBridge.Start("COM999");
            string resp;
            int rc = PipeClient.Send("show", pipeName2, 3000, out resp);
            AssertEqual(0, rc, "headless show rc");
            AssertEqual("OK headless", resp, "headless show reply");
            AssertEqual(0, PipeClient.Send("status mode", pipeName2, 3000, out resp), "serve mode query");
            AssertEqual("headless", resp, "serve must not relaunch as a GUI");
            headlessBridge.Stop();
        }
    }

    static void TestPauseBoardPreventsReopen()
    {
        string pipeName = "caintroller-pause-" + Guid.NewGuid().ToString("N");
        string mutexName = @"Local\cAIntroller-Pause-" + Guid.NewGuid().ToString("N");
        using (var bridge = new BridgeCore(pipeName, mutexName, headless: false, enableLocalPads: false))
        {
            AssertEqual(true, bridge.TryAcquireSingleInstance(), "acquire pause mutex");
            bridge.Start("COM999");
            bridge.PauseBoard();
            AssertEqual(true, bridge.IsBoardPaused, "IsBoardPaused after PauseBoard");
            AssertEqual("PAUSED", bridge.Link, "Link is PAUSED while paused");
            bridge.ResumeBoard();
            AssertEqual(false, bridge.IsBoardPaused, "IsBoardPaused after ResumeBoard");
            bridge.Stop();
        }
    }

    static int RunExe(string exePath, string args, Dictionary<string, string> env, out string stdout, out string stderr)
    {
        var psi = new ProcessStartInfo(exePath, args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (env != null)
            foreach (var kv in env) psi.EnvironmentVariables[kv.Key] = kv.Value;
        using (var p = Process.Start(psi))
        {
            stdout = p.StandardOutput.ReadToEnd();
            stderr = p.StandardError.ReadToEnd();
            if (!p.WaitForExit(10000)) { try { p.Kill(); } catch { } throw new Exception("process timed out: " + exePath + " " + args); }
            return p.ExitCode;
        }
    }

    static string TestCliExe()
    {
        string dir = Environment.GetEnvironmentVariable("CAINTROLLER_TEST_BIN");
        Assert(!string.IsNullOrEmpty(dir), "CAINTROLLER_TEST_BIN not set");
        string exe = Path.Combine(dir, "caintroller.exe");
        Assert(File.Exists(exe), "test caintroller.exe missing: " + exe);
        return exe;
    }

    static void TestCliHelpExitZero()
    {
        string exe = TestCliExe();
        foreach (var flag in new[] { "--help", "-h", "help" })
        {
            string so, se;
            int rc = RunExe(exe, flag, null, out so, out se);
            AssertEqual(0, rc, flag + " exit code");
            Assert(so.Contains("caintroller status") && so.Contains("caintroller rumble-on"), flag + " prints usage");
        }
    }

    static void TestCliBareWithoutGuiFallsBackToUsage()
    {
        string dir = Path.Combine(Path.GetTempPath(), "caintroller-nogui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string copy = Path.Combine(dir, "caintroller.exe");
            File.Copy(TestCliExe(), copy);
            var env = new Dictionary<string, string> {
                { "CAINTROLLER_PIPE", "caintroller-nogui-" + Guid.NewGuid().ToString("N") },
                { "CAINTROLLER_MUTEX", @"Local\cAIntroller-NoGui-" + Guid.NewGuid().ToString("N") }
            };
            string so, se;
            int rc = RunExe(copy, "", env, out so, out se);
            AssertEqual(2, rc, "bare without gui exits 2");
            Assert(so.Contains("caintroller status"), "bare without gui prints usage");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    static void TestCliBareWithRunningHeadlessPrintsMessage()
    {
        string pipe = "caintroller-cli-hl-" + Guid.NewGuid().ToString("N");
        string mutex = @"Local\cAIntroller-CliHl-" + Guid.NewGuid().ToString("N");
        using (var bridge = new BridgeCore(pipe, mutex, headless: true, enableLocalPads: false))
        {
            AssertEqual(true, bridge.TryAcquireSingleInstance(), "acquire headless");
            bridge.Start("COM999");
            var env = new Dictionary<string, string> { { "CAINTROLLER_PIPE", pipe }, { "CAINTROLLER_MUTEX", mutex } };
            string so, se;
            int rc = RunExe(TestCliExe(), "", env, out so, out se);
            AssertEqual(0, rc, "bare with headless exits 0");
            Assert(so.Contains("already running in console mode"), "prints console mode message, got: " + so);
            bridge.Stop();
        }
    }

    static void TestCliBareWithRunningGuiSendsShow()
    {
        string pipe = "caintroller-cli-gui-" + Guid.NewGuid().ToString("N");
        string mutex = @"Local\cAIntroller-CliGui-" + Guid.NewGuid().ToString("N");
        var shown = new ManualResetEventSlim(false);
        using (var bridge = new BridgeCore(pipe, mutex, headless: false, enableLocalPads: false))
        {
            AssertEqual(true, bridge.TryAcquireSingleInstance(), "acquire gui");
            bridge.OnShowRequested = () => shown.Set();
            bridge.Start("COM999");
            var env = new Dictionary<string, string> { { "CAINTROLLER_PIPE", pipe }, { "CAINTROLLER_MUTEX", mutex } };
            string so, se;
            int rc = RunExe(TestCliExe(), "", env, out so, out se);
            AssertEqual(0, rc, "bare with gui exits 0");
            AssertEqual(true, shown.Wait(1000), "OnShowRequested fired");
            bridge.Stop();
        }
    }

    static void TestCliServeRejectsSecondInstance()
    {
        string pipe = "caintroller-cli-dup-" + Guid.NewGuid().ToString("N");
        string mutex = @"Local\cAIntroller-CliDup-" + Guid.NewGuid().ToString("N");
        using (var bridge = new BridgeCore(pipe, mutex, headless: true, enableLocalPads: false))
        {
            AssertEqual(true, bridge.TryAcquireSingleInstance(), "acquire first");
            var env = new Dictionary<string, string> { { "CAINTROLLER_PIPE", pipe }, { "CAINTROLLER_MUTEX", mutex } };
            string so, se;
            int rc = RunExe(TestCliExe(), "serve COM999", env, out so, out se);
            AssertEqual(1, rc, "second serve exits 1");
            Assert((so + se).Contains("ERROR cAIntroller is already running"), "prints already running error, got: " + so + se);
        }
    }

    static void TestGuiTrayLifecycleAndSingleInstance()
    {
        string dir = Environment.GetEnvironmentVariable("CAINTROLLER_TEST_BIN");
        Assert(!string.IsNullOrEmpty(dir), "CAINTROLLER_TEST_BIN not set");
        string guiExe = Path.Combine(dir, "cAIntroller-gui.exe");
        Assert(File.Exists(guiExe), "cAIntroller-gui.exe missing: " + guiExe);

        string pipe = "caintroller-gui-e2e-" + Guid.NewGuid().ToString("N");
        string mutex = @"Local\cAIntroller-GuiE2e-" + Guid.NewGuid().ToString("N");
        string settings = Path.Combine(Path.GetTempPath(), "caintroller-gui-settings-" + Guid.NewGuid().ToString("N") + ".ini");

        var psi1 = new ProcessStartInfo(guiExe, "--tray COM999") { UseShellExecute = false };
        psi1.EnvironmentVariables["CAINTROLLER_PIPE"] = pipe;
        psi1.EnvironmentVariables["CAINTROLLER_MUTEX"] = mutex;
        psi1.EnvironmentVariables["CAINTROLLER_SETTINGS"] = settings;
        psi1.EnvironmentVariables["CAINTROLLER_DISABLE_PADS"] = "1";

        Process gui1 = Process.Start(psi1);
        try
        {
            string resp = "";
            int rc = 1;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 5000)
            {
                rc = PipeClient.Send("status", pipe, 500, out resp);
                if (rc == 0) break;
                Thread.Sleep(100);
            }
            AssertEqual(0, rc, "GUI answered status over pipe, got: " + resp);
            Assert(resp.StartsWith("NO BOARD") || resp.StartsWith("WAITING") || resp.StartsWith("CONNECTED"), "valid status prefix: " + resp);

            var psi2 = new ProcessStartInfo(guiExe, "--tray COM999") { UseShellExecute = false };
            psi2.EnvironmentVariables["CAINTROLLER_PIPE"] = pipe;
            psi2.EnvironmentVariables["CAINTROLLER_MUTEX"] = mutex;
            psi2.EnvironmentVariables["CAINTROLLER_SETTINGS"] = settings;
            psi2.EnvironmentVariables["CAINTROLLER_DISABLE_PADS"] = "1";
            using (var gui2 = Process.Start(psi2))
            {
                AssertEqual(true, gui2.WaitForExit(3000), "second GUI instance exited promptly");
                AssertEqual(0, gui2.ExitCode, "second GUI exit code 0");
            }

            string stopResp;
            AssertEqual(0, PipeClient.Send("stop", pipe, 3000, out stopResp), "stop command accepted");
            AssertEqual("OK", stopResp, "stop reply OK");
            AssertEqual(true, gui1.WaitForExit(5000), "first GUI exited cleanly after stop");
            AssertEqual(0, gui1.ExitCode, "first GUI exit code 0");
        }
        finally
        {
            if (!gui1.HasExited) { try { gui1.Kill(); } catch { } }
            gui1.Dispose();
            try { if (File.Exists(settings)) File.Delete(settings); } catch { }
        }
    }

    static void TestStopReleasesMutexOnOwningThreadWithoutAbandonment()
    {
        string pipe = "caintroller-mtx-" + Guid.NewGuid().ToString("N");
        string mutexName = @"Local\cAIntroller-Mtx-" + Guid.NewGuid().ToString("N");
        var started = new ManualResetEventSlim(false);
        Exception threadErr = null;
        var owner = new Thread(() =>
        {
            try
            {
                using (var bridge = new BridgeCore(pipe, mutexName, headless: true, enableLocalPads: false))
                {
                    AssertEqual(true, bridge.TryAcquireSingleInstance(), "owner acquires mutex");
                    bridge.Start("COM999");
                    started.Set();
                    bridge.WaitForStop();
                }
            }
            catch (Exception ex) { threadErr = ex; }
        });
        owner.Start();
        AssertEqual(true, started.Wait(3000), "owner started");

        // Hold an open handle to the mutex on a watcher thread so Windows keeps the kernel object
        // alive across owner exit and would mark it abandoned if owner did not release it properly.
        using (var watcher = new Mutex(false, mutexName))
        {
            string resp;
            AssertEqual(0, PipeClient.Send("stop", pipe, 3000, out resp), "pipe stop succeeded");
            AssertEqual("OK", resp, "pipe stop reply");
            AssertEqual(true, owner.Join(4000), "owner thread exited");
            Assert(threadErr == null, "owner thread had no error: " + threadErr);

            bool acquiredCleanly = false;
            bool wasAbandoned = false;
            var probe = new Thread(() =>
            {
                using (var m = new Mutex(false, mutexName))
                {
                    try { acquiredCleanly = m.WaitOne(0, false); if (acquiredCleanly) m.ReleaseMutex(); }
                    catch (AbandonedMutexException) { wasAbandoned = true; try { m.ReleaseMutex(); } catch { } }
                }
            });
            probe.Start();
            probe.Join();
            AssertEqual(false, wasAbandoned, "mutex must be released cleanly, not abandoned");
            AssertEqual(true, acquiredCleanly, "subsequent thread acquires mutex cleanly");
        }
    }

    static void TestPauseBoardWaitsForBoardLoopIdle()
    {
        string pipe = "caintroller-pause2-" + Guid.NewGuid().ToString("N");
        string mutexName = @"Local\cAIntroller-Pause2-" + Guid.NewGuid().ToString("N");
        using (var bridge = new BridgeCore(pipe, mutexName, headless: false, enableLocalPads: false))
        {
            AssertEqual(true, bridge.TryAcquireSingleInstance(), "acquire pause2 mutex");
            bridge.Start("COM999");
            Thread.Sleep(50);
            bridge.PauseBoard();
            AssertEqual(true, bridge.IsBoardPaused, "IsBoardPaused after PauseBoard");
            AssertEqual("PAUSED", bridge.Link, "Link is PAUSED");
            AssertEqual("", bridge.ActivePort, "ActivePort cleared while paused");
            Thread.Sleep(150);
            AssertEqual("PAUSED", bridge.Link, "Link stays PAUSED without flicker");
            bridge.ResumeBoard();
            AssertEqual(false, bridge.IsBoardPaused, "IsBoardPaused cleared after ResumeBoard");
            bridge.Stop();
        }
    }

    static void TestRapidStartStopDisposeNoObjectDisposed()
    {
        for (int i = 0; i < 5; i++)
        {
            string pipe = "caintroller-rapid-" + i + "-" + Guid.NewGuid().ToString("N");
            string mutexName = @"Local\cAIntroller-Rapid-" + i + "-" + Guid.NewGuid().ToString("N");
            using (var bridge = new BridgeCore(pipe, mutexName, headless: false, enableLocalPads: false))
            {
                AssertEqual(true, bridge.TryAcquireSingleInstance(), "acquire rapid " + i);
                bridge.Start("COM999");
                Thread.Sleep(20);
                bridge.Stop();
            }
        }
    }

    static void TestGuiEarlyShowAndStopNoRace()
    {
        string dir = Environment.GetEnvironmentVariable("CAINTROLLER_TEST_BIN");
        Assert(!string.IsNullOrEmpty(dir), "CAINTROLLER_TEST_BIN not set");
        string guiExe = Path.Combine(dir, "cAIntroller-gui.exe");
        string pipe = "caintroller-early-" + Guid.NewGuid().ToString("N");
        string mutex = @"Local\cAIntroller-Early-" + Guid.NewGuid().ToString("N");
        string settings = Path.Combine(Path.GetTempPath(), "caintroller-early-" + Guid.NewGuid().ToString("N") + ".ini");

        var psi = new ProcessStartInfo(guiExe, "--tray COM999") { UseShellExecute = false };
        psi.EnvironmentVariables["CAINTROLLER_PIPE"] = pipe;
        psi.EnvironmentVariables["CAINTROLLER_MUTEX"] = mutex;
        psi.EnvironmentVariables["CAINTROLLER_SETTINGS"] = settings;
        psi.EnvironmentVariables["CAINTROLLER_DISABLE_PADS"] = "1";

        Process gui = Process.Start(psi);
        try
        {
            string resp = "";
            int rc = 1;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 5000)
            {
                rc = PipeClient.Send("show", pipe, 500, out resp);
                if (rc == 0) break;
                Thread.Sleep(50);
            }
            AssertEqual(0, rc, "early show succeeded");
            AssertEqual("OK", resp, "early show reply");

            string stopResp;
            AssertEqual(0, PipeClient.Send("stop", pipe, 3000, out stopResp), "early stop succeeded");
            AssertEqual("OK", stopResp, "early stop reply");
            AssertEqual(true, gui.WaitForExit(5000), "GUI exited cleanly");
            AssertEqual(0, gui.ExitCode, "GUI exit code 0");
        }
        finally
        {
            if (!gui.HasExited) { try { gui.Kill(); } catch { } }
            gui.Dispose();
            try { if (File.Exists(settings)) File.Delete(settings); } catch { }
        }
    }

    static void TestPipeClientHandlesBrokenServerCleanly()
    {
        string pipeName = "caintroller-broken-" + Guid.NewGuid().ToString("N");
        var ready = new ManualResetEventSlim(false);
        var srv = new Thread(() =>
        {
            using (var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1))
            {
                ready.Set();
                pipe.WaitForConnection();
                // Immediately drop connection without writing a reply.
            }
        });
        srv.Start();
        AssertEqual(true, ready.Wait(2000), "broken server ready");
        string resp;
        int rc = PipeClient.Send("status", pipeName, 2000, out resp);
        srv.Join(2000);
        AssertEqual(1, rc, "broken server returns rc=1");
        Assert(resp != null && resp.StartsWith("ERROR"), "broken server returns ERROR, got: " + resp);
    }

    static void TestGuiDuplicateTrayFlagStaysQuiet()
    {
        string dir = Environment.GetEnvironmentVariable("CAINTROLLER_TEST_BIN");
        string guiExe = Path.Combine(dir, "cAIntroller-gui.exe");
        string pipe = "caintroller-dup-tray-" + Guid.NewGuid().ToString("N");
        string mutex = @"Local\cAIntroller-DupTray-" + Guid.NewGuid().ToString("N");
        string settings = Path.Combine(Path.GetTempPath(), "caintroller-duptray-" + Guid.NewGuid().ToString("N") + ".ini");

        var psi1 = new ProcessStartInfo(guiExe, "--tray COM999") { UseShellExecute = false };
        psi1.EnvironmentVariables["CAINTROLLER_PIPE"] = pipe;
        psi1.EnvironmentVariables["CAINTROLLER_MUTEX"] = mutex;
        psi1.EnvironmentVariables["CAINTROLLER_SETTINGS"] = settings;
        psi1.EnvironmentVariables["CAINTROLLER_DISABLE_PADS"] = "1";

        Process gui1 = Process.Start(psi1);
        try
        {
            string resp = "";
            int rc = 1;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 5000)
            {
                rc = PipeClient.Send("status", pipe, 500, out resp);
                if (rc == 0) break;
                Thread.Sleep(50);
            }
            AssertEqual(0, rc, "first tray gui started");

            var psi2 = new ProcessStartInfo(guiExe, "--tray") { UseShellExecute = false };
            psi2.EnvironmentVariables["CAINTROLLER_PIPE"] = pipe;
            psi2.EnvironmentVariables["CAINTROLLER_MUTEX"] = mutex;
            psi2.EnvironmentVariables["CAINTROLLER_SETTINGS"] = settings;
            psi2.EnvironmentVariables["CAINTROLLER_DISABLE_PADS"] = "1";
            using (var gui2 = Process.Start(psi2))
            {
                AssertEqual(true, gui2.WaitForExit(3000), "duplicate --tray gui exited cleanly");
                AssertEqual(0, gui2.ExitCode, "duplicate --tray gui exit 0");
            }

            string stopResp;
            AssertEqual(0, PipeClient.Send("stop", pipe, 3000, out stopResp), "stop accepted");
            AssertEqual(true, gui1.WaitForExit(5000), "first gui exited");
        }
        finally
        {
            if (!gui1.HasExited) { try { gui1.Kill(); } catch { } }
            gui1.Dispose();
            try { if (File.Exists(settings)) File.Delete(settings); } catch { }
        }
    }

    static void TestCliUpdatePortParsingCaseInsensitive()
    {
        string port, file;
        BoardUpdater.ParseUpdateArgs(new[] { "COMBO.BIN" }, out port, out file);
        AssertEqual(null, port, "COMBO.BIN is not treated as a COM port");
        AssertEqual("COMBO.BIN", file, "COMBO.BIN is parsed as firmware file");

        BoardUpdater.ParseUpdateArgs(new[] { "COM5", "FW.BIN" }, out port, out file);
        AssertEqual("COM5", port, "COM5 parsed as port");
        AssertEqual("FW.BIN", file, "FW.BIN parsed as firmware file");
    }

    static void TestCliBareLaunchDoesNotBlockRedirectedStdout()
    {
        string cliExe = TestCliExe();
        string pipe = "caintroller-noinherit-" + Guid.NewGuid().ToString("N");
        string mutex = @"Local\cAIntroller-NoInherit-" + Guid.NewGuid().ToString("N");
        string settings = Path.Combine(Path.GetTempPath(), "caintroller-noinherit-" + Guid.NewGuid().ToString("N") + ".ini");
        var env = new Dictionary<string, string> {
            { "CAINTROLLER_PIPE", pipe },
            { "CAINTROLLER_MUTEX", mutex },
            { "CAINTROLLER_SETTINGS", settings },
            { "CAINTROLLER_DISABLE_PADS", "1" }
        };

        try
        {
            var psi = new ProcessStartInfo(cliExe, "gui --tray COM999")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            foreach (var kv in env) psi.EnvironmentVariables[kv.Key] = kv.Value;

            using (var p = Process.Start(psi))
            {
                string so = "";
                string se = "";
                var tOut = new Thread(() => { so = p.StandardOutput.ReadToEnd(); }) { IsBackground = true };
                var tErr = new Thread(() => { se = p.StandardError.ReadToEnd(); }) { IsBackground = true };
                tOut.Start();
                tErr.Start();
                AssertEqual(true, p.WaitForExit(3000), "CLI exited promptly");
                AssertEqual(0, p.ExitCode, "CLI exit code 0, err=" + se);
                AssertEqual(true, tOut.Join(2000), "redirected stdout reached EOF while GUI stays running");
                AssertEqual(true, tErr.Join(2000), "redirected stderr reached EOF while GUI stays running");
            }

            string resp = "";
            int rc = 1;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 5000)
            {
                rc = PipeClient.Send("status", pipe, 500, out resp);
                if (rc == 0) break;
                Thread.Sleep(50);
            }
            AssertEqual(0, rc, "launched GUI is still running and serving status, got: " + resp);
        }
        finally
        {
            string stopResp;
            PipeClient.Send("stop", pipe, 3000, out stopResp);
            Thread.Sleep(200);
            try { if (File.Exists(settings)) File.Delete(settings); } catch { }
        }
    }

    static void TestPipeStopCancelsWithoutKillingBridge()
    {
        string pipe = "caintroller-cancelstop-" + Guid.NewGuid().ToString("N");
        string mutex = @"Local\cAIntroller-CancelStop-" + Guid.NewGuid().ToString("N");
        bool allowStop = false;
        using (var bridge = new BridgeCore(pipe, mutex, headless: false, enableLocalPads: false))
        {
            AssertEqual(true, bridge.TryAcquireSingleInstance(), "acquire cancelstop mutex");
            bridge.OnStopRequested = () => allowStop;
            bridge.Start("COM999");

            string resp;
            int rc = PipeClient.Send("stop", pipe, 3000, out resp);
            AssertEqual(1, rc, "cancelled stop returns rc=1");
            Assert(resp.StartsWith("ERROR"), "cancelled stop returns ERROR, got: " + resp);

            rc = PipeClient.Send("status", pipe, 3000, out resp);
            AssertEqual(0, rc, "bridge still alive after cancelled stop, got: " + resp);

            allowStop = true;
            rc = PipeClient.Send("stop", pipe, 3000, out resp);
            AssertEqual(0, rc, "confirmed stop returns rc=0");
            AssertEqual("OK", resp, "confirmed stop returns OK");
        }
    }

    class MockHttpServer : IDisposable
    {
        readonly TcpListener listener;
        readonly Dictionary<string, byte[]> routes;
        volatile bool stopped;
        public readonly int Port;

        public MockHttpServer(Dictionary<string, byte[]> routes)
        {
            this.routes = routes;
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            new Thread(Serve) { IsBackground = true }.Start();
        }

        void Serve()
        {
            while (!stopped)
            {
                try
                {
                    using (var client = listener.AcceptTcpClient())
                    using (var stream = client.GetStream())
                    using (var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true))
                    {
                        string reqLine = reader.ReadLine();
                        if (string.IsNullOrEmpty(reqLine)) continue;
                        string path = reqLine.Split(' ')[1];
                        string h;
                        while (!string.IsNullOrEmpty(h = reader.ReadLine())) { }
                        byte[] body;
                        if (routes.TryGetValue(path, out body))
                        {
                            byte[] hdr = Encoding.ASCII.GetBytes(
                                "HTTP/1.1 200 OK\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
                            stream.Write(hdr, 0, hdr.Length);
                            stream.Write(body, 0, body.Length);
                        }
                        else
                        {
                            byte[] hdr = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                            stream.Write(hdr, 0, hdr.Length);
                        }
                    }
                }
                catch { if (stopped) break; }
            }
        }

        public void Dispose()
        {
            stopped = true;
            try { listener.Stop(); } catch { }
        }
    }

    static void TestParseBuildNumberAndUpdateComparison()
    {
        AssertEqual(31, AppUpdater.ParseBuildNumber("build 31 (abc1234)"), "parse build 31");
        AssertEqual(42, AppUpdater.ParseBuildNumber("cAIntroller rolling, build 42"), "parse rolling build 42");
        AssertEqual(0, AppUpdater.ParseBuildNumber("local build"), "local build is 0");
        AssertEqual(0, AppUpdater.ParseBuildNumber(""), "empty is 0");

        AssertEqual(true, AppUpdater.IsUpdateAvailable("build 31 (abc)", 32, false), "32 > 31");
        AssertEqual(false, AppUpdater.IsUpdateAvailable("build 31 (abc)", 31, false), "31 == 31");
        AssertEqual(false, AppUpdater.IsUpdateAvailable("build 31 (abc)", 30, false), "30 < 31");
        AssertEqual(false, AppUpdater.IsUpdateAvailable("local build", 99, false), "local build skipped without force");
        AssertEqual(true, AppUpdater.IsUpdateAvailable("local build", 99, true), "local build updated with force");
    }

    static void TestParseReleaseJsonAndSha256()
    {
        string json = "{\"name\":\"cAIntroller rolling, build 44\",\"body\":\"The board firmware changed in this build.\",\"html_url\":\"https://github.com/NathanNeurotic/cAIntroller/releases/tag/rolling\",\"assets\":["
            + "{\"name\":\"cAIntroller-setup.exe\",\"browser_download_url\":\"https://github.com/NathanNeurotic/cAIntroller/releases/download/rolling/cAIntroller-setup.exe\"},"
            + "{\"name\":\"cAIntroller-setup.exe.sha256\",\"browser_download_url\":\"https://github.com/NathanNeurotic/cAIntroller/releases/download/rolling/cAIntroller-setup.exe.sha256\"}"
            + "]}";
        var info = AppUpdater.ParseReleaseJson(json);
        AssertEqual(44, info.BuildNumber, "parsed build 44");
        AssertEqual(true, info.FirmwareChanged, "firmware changed flag");
        AssertEqual(null, info.SetupDigest, "an installer without a digest cannot be offered");

        string hex64 = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        AssertEqual(hex64, AppUpdater.ParseExpectedSha256(hex64.ToUpperInvariant() + "  cAIntroller-setup.exe\n", "cAIntroller-setup.exe"), "valid sha256");

        bool threw = false;
        try { AppUpdater.ParseExpectedSha256("notahash  cAIntroller-setup.exe", "cAIntroller-setup.exe"); } catch { threw = true; }
        AssertEqual(true, threw, "rejects malformed sha256");

        threw = false;
        try { AppUpdater.ParseExpectedSha256(hex64 + "  other-file.exe", "cAIntroller-setup.exe"); } catch { threw = true; }
        AssertEqual(true, threw, "rejects mismatched filename");
    }

    static void TestDownloadAndVerifyInstallerEndToEnd()
    {
        byte[] payload = Encoding.UTF8.GetBytes("MZ-mock-installer-bytes-for-sha256-test");
        string goodHash;
        using (var sha = SHA256.Create())
            goodHash = BitConverter.ToString(sha.ComputeHash(payload)).Replace("-", "").ToLowerInvariant();

        var routes = new Dictionary<string, byte[]>();
        using (var srv = new MockHttpServer(routes))
        {
            string baseUrl = "http://127.0.0.1:" + srv.Port;
            string releaseJson = "{\"name\":\"cAIntroller rolling, build 999\",\"body\":\"ok\",\"html_url\":\"" + baseUrl + "/rel\",\"assets\":["
                + "{\"name\":\"cAIntroller-setup.exe\",\"digest\":\"sha256:" + goodHash + "\",\"browser_download_url\":\"" + baseUrl + "/cAIntroller-setup.exe\"},"
                + "{\"name\":\"cAIntroller-setup.exe.sha256\",\"browser_download_url\":\"" + baseUrl + "/cAIntroller-setup.exe.sha256\"}"
                + "]}";
            routes["/release"] = Encoding.UTF8.GetBytes(releaseJson);
            routes["/cAIntroller-setup.exe"] = payload;
            routes["/cAIntroller-setup.exe.sha256"] = Encoding.UTF8.GetBytes(goodHash + "  cAIntroller-setup.exe\n");

            string prev = Environment.GetEnvironmentVariable("CAINTROLLER_UPDATE_URL");
            Environment.SetEnvironmentVariable("CAINTROLLER_UPDATE_URL", baseUrl + "/release");
            try
            {
                var info = AppUpdater.FetchLatestRelease(3000);
                AssertEqual(999, info.BuildNumber, "fetched build 999");
                string downloaded = AppUpdater.DownloadAndVerifyInstaller(info, null);
                try
                {
                    Assert(File.Exists(downloaded), "verified installer exists");
                    AssertEqual(payload.Length, (int)new FileInfo(downloaded).Length, "exact payload size");
                }
                finally { try { File.Delete(downloaded); } catch { } }

                // Mismatched payload must throw and leave no temp file behind.
                routes["/cAIntroller-setup.exe"] = Encoding.UTF8.GetBytes("corrupted mock setup");
                string[] before = Directory.GetFiles(Path.GetTempPath(), "cAIntroller-setup-*.exe");
                bool mismatchThrew = false;
                try { AppUpdater.DownloadAndVerifyInstaller(info, null); }
                catch (Exception ex) { mismatchThrew = ex.Message.Contains("SHA-256 verification failed"); }
                AssertEqual(true, mismatchThrew, "mismatched sha256 throws");
                string[] after = Directory.GetFiles(Path.GetTempPath(), "cAIntroller-setup-*.exe");
                AssertEqual(before.Length, after.Length, "temp file cleaned up after hash mismatch");

                // A new build can replace both rolling URLs while the tray stays open.
                byte[] next = Encoding.UTF8.GetBytes("newer mock setup");
                routes["/cAIntroller-setup.exe"] = next;
                using (var sha = SHA256.Create())
                    routes["/cAIntroller-setup.exe.sha256"] = Encoding.UTF8.GetBytes(
                        BitConverter.ToString(sha.ComputeHash(next)).Replace("-", "") + "  cAIntroller-setup.exe\n");
                bool stale = false;
                try { File.Delete(AppUpdater.DownloadAndVerifyInstaller(info)); }
                catch (Exception ex) { stale = ex.Message.Contains("changed"); }
                Assert(stale, "refuse a different build with a valid matching checksum");
            }
            finally { Environment.SetEnvironmentVariable("CAINTROLLER_UPDATE_URL", prev); }
        }
    }

    static void TestCliSelfUpdateCheckAgainstMockServer()
    {
        var routes = new Dictionary<string, byte[]>();
        using (var srv = new MockHttpServer(routes))
        {
            string baseUrl = "http://127.0.0.1:" + srv.Port;
            routes["/release"] = Encoding.UTF8.GetBytes(
                "{\"name\":\"cAIntroller rolling, build 999\",\"body\":\"no firmware change\",\"html_url\":\"" + baseUrl + "/rel\",\"assets\":[]}");
            var env = new Dictionary<string, string> { { "CAINTROLLER_UPDATE_URL", baseUrl + "/release" } };
            string so, se;
            int rc = RunExe(TestCliExe(), "self-update --check", env, out so, out se);
            AssertEqual(0, rc, "self-update --check exit 0, err=" + se);
            Assert(so.Contains("build 999"), "prints remote build 999, got: " + so);
            foreach (string flags in new[] { "--chek", "--check --force", "--help" })
            {
                rc = RunExe(TestCliExe(), "self-update " + flags, env, out so, out se);
                Assert(rc != 0 && se.Contains("Usage"), "reject invalid self-update options: " + flags + " got: " + so + se);
            }
            routes["/release"] = Encoding.UTF8.GetBytes("{\"name\":\"rolling\"}");
            rc = RunExe(TestCliExe(), "self-update --check", env, out so, out se);
            Assert(rc != 0 && se.Contains("build number"), "missing build number is an error");
        }
    }

    static void TestInstallerArgsAndComPortValidation()
    {
        AssertEqual(true, AppUpdater.IsValidComPort("COM5"), "COM5 valid");
        AssertEqual(true, AppUpdater.IsValidComPort("com12"), "com12 valid");
        AssertEqual(false, AppUpdater.IsValidComPort("COMBO.BIN"), "COMBO.BIN invalid");
        AssertEqual(false, AppUpdater.IsValidComPort("COM5 /evil"), "COM5 with extra args invalid");
        AssertEqual(false, AppUpdater.IsValidComPort("Auto"), "Auto invalid");
        AssertEqual(false, AppUpdater.IsValidComPort(""), "empty invalid");

        string headless = string.Join(" ", AppUpdater.BuildInstallerArgs(false, false, "COM5"));
        Assert(!headless.Contains("/RELAUNCH") && !headless.Contains("/PORT="), "headless omits relaunch and port: " + headless);

        string guiPort = string.Join(" ", AppUpdater.BuildInstallerArgs(true, false, "com5"));
        Assert(guiPort.Contains("/RELAUNCH") && !guiPort.Contains("/TRAY") && guiPort.Contains("/PORT=COM5"), "gui normal with port: " + guiPort);

        string trayPort = string.Join(" ", AppUpdater.BuildInstallerArgs(true, true, "COM12"));
        Assert(trayPort.Contains("/RELAUNCH") && trayPort.Contains("/TRAY") && trayPort.Contains("/PORT=COM12"), "gui tray with port: " + trayPort);

        string guiBadPort = string.Join(" ", AppUpdater.BuildInstallerArgs(true, false, "COM5 /evil"));
        Assert(guiBadPort.Contains("/RELAUNCH") && !guiBadPort.Contains("/PORT="), "invalid port omitted: " + guiBadPort);
    }

    static void TestCleanupStaleInstallers()
    {
        string dir = Path.Combine(Path.GetTempPath(), "caintroller-cleanup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string oldSetup = Path.Combine(dir, "cAIntroller-setup-old.exe");
            string freshSetup = Path.Combine(dir, "cAIntroller-setup-fresh.exe");
            string otherExe = Path.Combine(dir, "other.exe");
            File.WriteAllText(oldSetup, "old");
            File.WriteAllText(freshSetup, "fresh");
            File.WriteAllText(otherExe, "other");
            File.SetLastWriteTimeUtc(oldSetup, DateTime.UtcNow.AddHours(-1));
            File.SetLastWriteTimeUtc(otherExe, DateTime.UtcNow.AddHours(-1));

            AppUpdater.CleanupStaleInstallers(dir, TimeSpan.FromMinutes(10));
            AssertEqual(false, File.Exists(oldSetup), "stale setup deleted");
            AssertEqual(true, File.Exists(freshSetup), "fresh setup kept");
            AssertEqual(true, File.Exists(otherExe), "unrelated exe kept");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    static void TestQueryRunningModeAndBusyRetry()
    {
        string stoppedPipe = "caintroller-stopped-" + Guid.NewGuid().ToString("N");
        string stoppedMutex = @"Local\cAIntroller-Stopped-" + Guid.NewGuid().ToString("N");
        AssertEqual("stopped", BridgeCore.QueryRunningMode(stoppedPipe, stoppedMutex), "no mutex returns stopped");

        string guiPipe = "caintroller-qgui-" + Guid.NewGuid().ToString("N");
        string guiMutex = @"Local\cAIntroller-QGui-" + Guid.NewGuid().ToString("N");
        using (var bridge = new BridgeCore(guiPipe, guiMutex, headless: false, enableLocalPads: false))
        {
            AssertEqual(true, bridge.TryAcquireSingleInstance(), "acquire gui mutex");
            bridge.Start("COM999");
            AssertEqual("gui", BridgeCore.QueryRunningMode(guiPipe, guiMutex), "gui mode detected");
            bridge.Stop();
        }

        string hlPipe = "caintroller-qhl-" + Guid.NewGuid().ToString("N");
        string hlMutex = @"Local\cAIntroller-QHl-" + Guid.NewGuid().ToString("N");
        using (var bridge = new BridgeCore(hlPipe, hlMutex, headless: true, enableLocalPads: false))
        {
            AssertEqual(true, bridge.TryAcquireSingleInstance(), "acquire headless mutex");
            bridge.Start("COM999");
            AssertEqual("headless", BridgeCore.QueryRunningMode(hlPipe, hlMutex), "headless mode detected");
            bridge.Stop();
        }

        // Legacy bridge returning ordinary status text for "status mode" must yield "unknown".
        string oldPipe = "caintroller-qold-" + Guid.NewGuid().ToString("N");
        string oldMutexName = @"Local\cAIntroller-QOld-" + Guid.NewGuid().ToString("N");
        var oldReady = new ManualResetEventSlim(false);
        using (var held = new Mutex(true, oldMutexName))
        {
            var srv = new Thread(() =>
            {
                using (var pipe = new NamedPipeServerStream(oldPipe, PipeDirection.InOut, 1))
                {
                    oldReady.Set();
                    pipe.WaitForConnection();
                    var rd = new StreamReader(pipe);
                    var wr = new StreamWriter(pipe);
                    rd.ReadLine();
                    wr.WriteLine("NO BOARD, your controllers: none");
                    wr.Flush();
                    pipe.WaitForPipeDrain();
                }
            });
            srv.Start();
            AssertEqual(true, oldReady.Wait(2000), "legacy mock pipe ready");
            AssertEqual("unknown", BridgeCore.QueryRunningMode(oldPipe, oldMutexName, attempts: 2, timeoutMs: 500, retryDelayMs: 50), "legacy status reply returns unknown");
            srv.Join(2000);
            held.ReleaseMutex();
        }

        // Busy pipe dropping first connection should retry and succeed on second attempt.
        string busyPipe = "caintroller-qbusy-" + Guid.NewGuid().ToString("N");
        string busyMutexName = @"Local\cAIntroller-QBusy-" + Guid.NewGuid().ToString("N");
        var busyReady = new ManualResetEventSlim(false);
        using (var held = new Mutex(true, busyMutexName))
        {
            var srv = new Thread(() =>
            {
                using (var pipe1 = new NamedPipeServerStream(busyPipe, PipeDirection.InOut, 1))
                {
                    busyReady.Set();
                    pipe1.WaitForConnection();
                    // Drop first connection without writing a reply to simulate transient error/busy.
                }
                using (var pipe2 = new NamedPipeServerStream(busyPipe, PipeDirection.InOut, 1))
                {
                    pipe2.WaitForConnection();
                    var rd = new StreamReader(pipe2);
                    var wr = new StreamWriter(pipe2);
                    rd.ReadLine();
                    wr.WriteLine("gui");
                    wr.Flush();
                    pipe2.WaitForPipeDrain();
                }
            });
            srv.Start();
            AssertEqual(true, busyReady.Wait(2000), "busy mock pipe ready");
            AssertEqual("gui", BridgeCore.QueryRunningMode(busyPipe, busyMutexName, attempts: 3, timeoutMs: 500, retryDelayMs: 50), "retry succeeds on second attempt");
            srv.Join(2000);
            held.ReleaseMutex();
        }
    }

    static void TestCliSelfUpdateCancelledStopAbortsAndCleansTemp()
    {
        byte[] payload = Encoding.UTF8.GetBytes("MZ-mock-installer-for-cancel-stop");
        string goodHash;
        using (var sha = SHA256.Create())
            goodHash = BitConverter.ToString(sha.ComputeHash(payload)).Replace("-", "").ToLowerInvariant();

        string pipe = "caintroller-su-cancel-" + Guid.NewGuid().ToString("N");
        string mutex = @"Local\cAIntroller-SuCancel-" + Guid.NewGuid().ToString("N");

        var routes = new Dictionary<string, byte[]>();
        using (var srv = new MockHttpServer(routes))
        using (var bridge = new BridgeCore(pipe, mutex, headless: false, enableLocalPads: false))
        {
            AssertEqual(true, bridge.TryAcquireSingleInstance(), "acquire bridge mutex");
            bridge.OnStopRequested = () => false;
            bridge.Start("COM999");

            string baseUrl = "http://127.0.0.1:" + srv.Port;
            routes["/release"] = Encoding.UTF8.GetBytes(
                "{\"name\":\"cAIntroller rolling, build 999\",\"body\":\"ok\",\"html_url\":\"" + baseUrl + "/rel\",\"assets\":["
                + "{\"name\":\"cAIntroller-setup.exe\",\"digest\":\"sha256:" + goodHash + "\"},"
                + "{\"name\":\"cAIntroller-setup.exe.sha256\"}"
                + "]}");
            routes["/cAIntroller-setup.exe"] = payload;
            routes["/cAIntroller-setup.exe.sha256"] = Encoding.UTF8.GetBytes(goodHash + "  cAIntroller-setup.exe\n");

            string[] before = Directory.GetFiles(Path.GetTempPath(), "cAIntroller-setup-*.exe");
            var env = new Dictionary<string, string> {
                { "CAINTROLLER_UPDATE_URL", baseUrl + "/release" },
                { "CAINTROLLER_PIPE", pipe },
                { "CAINTROLLER_MUTEX", mutex }
            };
            string so, se;
            int rc = RunExe(TestCliExe(), "self-update --force", env, out so, out se);
            Assert(rc != 0, "cancelled stop must abort self-update");
            Assert(se.Contains("could not stop") && se.Contains("stop cancelled"), "error reports cancelled stop, got: " + se);

            string[] after = Directory.GetFiles(Path.GetTempPath(), "cAIntroller-setup-*.exe");
            AssertEqual(before.Length, after.Length, "downloaded temp installer cleaned up on cancelled stop");

            string statusResp;
            AssertEqual(0, PipeClient.Send("status", pipe, 2000, out statusResp), "bridge still running after cancelled stop");
            bridge.OnStopRequested = () => true;
            bridge.Stop();
        }
    }

    static int Main(string[] args)
    {
        Run("TestSettingsDefaultsWhenMissing", TestSettingsDefaultsWhenMissing);
        Run("TestSettingsRoundTripAndMalformedInput", TestSettingsRoundTripAndMalformedInput);
        Run("TestPadsCanBeTurnedOff", TestPadsCanBeTurnedOff);
        Run("TestStartupRegistryRoundTrip", TestStartupRegistryRoundTrip);
        Run("TestBridgeMutexAndAbandonedRecovery", TestBridgeMutexAndAbandonedRecovery);
        Run("TestPipeShowStopAndStatus", TestPipeShowStopAndStatus);
        Run("TestPauseBoardPreventsReopen", TestPauseBoardPreventsReopen);
        Run("TestCliHelpExitZero", TestCliHelpExitZero);
        Run("TestCliBareWithoutGuiFallsBackToUsage", TestCliBareWithoutGuiFallsBackToUsage);
        Run("TestCliBareWithRunningHeadlessPrintsMessage", TestCliBareWithRunningHeadlessPrintsMessage);
        Run("TestCliBareWithRunningGuiSendsShow", TestCliBareWithRunningGuiSendsShow);
        Run("TestCliServeRejectsSecondInstance", TestCliServeRejectsSecondInstance);
        Run("TestGuiTrayLifecycleAndSingleInstance", TestGuiTrayLifecycleAndSingleInstance);
        Run("TestStopReleasesMutexOnOwningThreadWithoutAbandonment", TestStopReleasesMutexOnOwningThreadWithoutAbandonment);
        Run("TestPauseBoardWaitsForBoardLoopIdle", TestPauseBoardWaitsForBoardLoopIdle);
        Run("TestRapidStartStopDisposeNoObjectDisposed", TestRapidStartStopDisposeNoObjectDisposed);
        Run("TestGuiEarlyShowAndStopNoRace", TestGuiEarlyShowAndStopNoRace);
        Run("TestPipeClientHandlesBrokenServerCleanly", TestPipeClientHandlesBrokenServerCleanly);
        Run("TestGuiDuplicateTrayFlagStaysQuiet", TestGuiDuplicateTrayFlagStaysQuiet);
        Run("TestCliUpdatePortParsingCaseInsensitive", TestCliUpdatePortParsingCaseInsensitive);
        Run("TestCliBareLaunchDoesNotBlockRedirectedStdout", TestCliBareLaunchDoesNotBlockRedirectedStdout);
        Run("TestPipeStopCancelsWithoutKillingBridge", TestPipeStopCancelsWithoutKillingBridge);
        Run("TestParseBuildNumberAndUpdateComparison", TestParseBuildNumberAndUpdateComparison);
        Run("TestParseReleaseJsonAndSha256", TestParseReleaseJsonAndSha256);
        Run("TestDownloadAndVerifyInstallerEndToEnd", TestDownloadAndVerifyInstallerEndToEnd);
        Run("TestCliSelfUpdateCheckAgainstMockServer", TestCliSelfUpdateCheckAgainstMockServer);
        Run("TestInstallerArgsAndComPortValidation", TestInstallerArgsAndComPortValidation);
        Run("TestCleanupStaleInstallers", TestCleanupStaleInstallers);
        Run("TestQueryRunningModeAndBusyRetry", TestQueryRunningModeAndBusyRetry);
        Run("TestCliSelfUpdateCancelledStopAbortsAndCleansTemp", TestCliSelfUpdateCancelledStopAbortsAndCleansTemp);
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
