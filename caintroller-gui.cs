// cAIntroller-gui: native Windows Forms GUI and system tray host for BridgeCore.
// Build with build.ps1 (uses the C# compiler included with Windows).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class GuiProgram
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static string EnvOrDefault(string name, string fallback)
    {
        string v = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(v) ? fallback : v;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try { SetProcessDPIAware(); } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        bool startInTray = args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        string portOverride = args.FirstOrDefault(a => AppUpdater.IsValidComPort(a));

        string pipeName = EnvOrDefault("CAINTROLLER_PIPE", BridgeCore.DefaultPipeName);
        string mutexName = EnvOrDefault("CAINTROLLER_MUTEX", BridgeCore.DefaultMutexName);
        bool enablePads = Environment.GetEnvironmentVariable("CAINTROLLER_DISABLE_PADS") != "1";

        using (var bridge = new BridgeCore(pipeName, mutexName, headless: false, enableLocalPads: enablePads))
        {
            if (!bridge.TryAcquireSingleInstance())
            {
                if (!startInTray)
                {
                    string resp;
                    PipeClient.Send("show", pipeName, 500, out resp);
                }
                return 0;
            }

            var settings = LocalPads.Settings = AppSettings.Load();
            string effectivePort = !string.IsNullOrWhiteSpace(portOverride) ? portOverride : settings.ComPort;
            using (var form = new MainForm(bridge, settings, effectivePort, startInTray, portOverride))
            {
                Application.Run(form);
            }
        }
        return 0;
    }
}

sealed class MainForm : Form
{
    const int MaxLogLines = 500;
    const string DisablePadsText = "Disable my controllers (only the agent plays)";

    readonly BridgeCore bridge;
    readonly AppSettings settings;
    readonly ConcurrentQueue<string> logQueue = new ConcurrentQueue<string>();
    readonly LinkedList<string> logLines = new LinkedList<string>();

    Label linkBadge;
    Label portStatusLabel;
    FlowLayoutPanel padsPanel;
    CheckBox disablePadsChk;
    ComboBox portCombo;
    Button refreshPortsBtn;
    Button rumbleTestBtn;
    Button rumbleOnBtn;
    Button updateBoardBtn;
    Button checkUpdateBtn;
    Button openFolderBtn;
    CheckBox closeToTrayChk;
    CheckBox minimizeToTrayChk;
    CheckBox startWithWinChk;
    TextBox logBox;
    Button copyLogBtn;
    Button clearLogBtn;
    Button quitBtn;

    NotifyIcon trayIcon;
    ToolStripMenuItem trayStatusItem;
    ToolStripMenuItem trayPadsItem;
    ToolStripMenuItem trayUpdateItem;
    System.Windows.Forms.Timer uiTimer;

    ReleaseInfo availableUpdate;
    string sessionPortOverride;
    bool trayAvailable;
    bool allowVisible;
    bool allowClose;
    bool updatingControls;
    bool busyAction;
    bool checkingUpdates;
    volatile bool flashingFirmware;
    volatile bool stateDirty = true;

    public MainForm(BridgeCore bridge, AppSettings settings, string initialPort, bool startInTray, string portOverride = null)
    {
        this.bridge = bridge;
        this.settings = settings;
        this.allowVisible = !startInTray;
        this.sessionPortOverride = AppUpdater.IsValidComPort(portOverride) ? portOverride.Trim().ToUpperInvariant() : null;

        Icon appIcon = LoadAppIcon();
        Text = "cAIntroller";
        Icon = appIcon;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(560, 520);
        Size = new Size(600, 680);
        Font = SystemFonts.MessageBoxFont;
        ShowInTaskbar = !startInTray;

        BuildLayout();
        InitTray(appIcon);
        ApplyInitialSettings(initialPort);

        bridge.OnLog = line => logQueue.Enqueue(line);
        bridge.OnStateChanged = () => { stateDirty = true; };
        bridge.OnShowRequested = () => InvokeSafe(ShowFromTray);
        bridge.OnStopRequested = ConfirmAndScheduleStopFromPipe;

        uiTimer = new System.Windows.Forms.Timer { Interval = 100 };
        uiTimer.Tick += (s, e) => OnUiTick();
        uiTimer.Start();

        // Ensure the WinForms handle exists on the STA UI thread before the pipe server can
        // dispatch show/stop callbacks via BeginInvoke.
        if (!IsHandleCreated) CreateHandle();
        bridge.Start(initialPort);
        RefreshStatusUi();
        new Thread(() =>
        {
            Thread.Sleep(5000);
            AppUpdater.CleanupStaleInstallers(minAge: TimeSpan.FromSeconds(5));
        }) { IsBackground = true }.Start();
        if (AppUpdater.ParseBuildNumber(AppMeta.Version()) > 0)
            CheckForUpdatesAsync(userInitiated: false);
    }

    static Icon LoadAppIcon()
    {
        try
        {
            var icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            if (icon != null) return icon;
        }
        catch { }
        return SystemIcons.Application;
    }

    void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(12)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // 1. Status group
        var statusGroup = new GroupBox { Text = "Status", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
        var statusGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
        statusGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        statusGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        statusGrid.Controls.Add(new Label { Text = "BlueRetro:", AutoSize = true, Margin = new Padding(0, 4, 8, 4) }, 0, 0);
        linkBadge = new Label { Text = "NO BOARD", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, 4, 0, 4) };
        statusGrid.Controls.Add(linkBadge, 1, 0);

        statusGrid.Controls.Add(new Label { Text = "Board port:", AutoSize = true, Margin = new Padding(0, 4, 8, 4) }, 0, 1);
        var portRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0), WrapContents = false };
        portCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110, Margin = new Padding(0, 0, 6, 0) };
        portCombo.SelectedIndexChanged += (s, e) => OnPortSelectionChanged();
        refreshPortsBtn = new Button { Text = "Refresh", AutoSize = true, Margin = new Padding(0, 0, 10, 0) };
        refreshPortsBtn.Click += (s, e) => PopulatePorts(portCombo.SelectedItem as string);
        portStatusLabel = new Label { Text = "", AutoSize = true, Margin = new Padding(0, 4, 0, 0), ForeColor = SystemColors.GrayText };
        portRow.Controls.Add(portCombo);
        portRow.Controls.Add(refreshPortsBtn);
        portRow.Controls.Add(portStatusLabel);
        statusGrid.Controls.Add(portRow, 1, 1);

        statusGrid.Controls.Add(new Label { Text = "Controllers:", AutoSize = true, Margin = new Padding(0, 4, 8, 4) }, 0, 2);
        padsPanel = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
        statusGrid.Controls.Add(padsPanel, 1, 2);
        disablePadsChk = new CheckBox { Text = DisablePadsText, AutoSize = true, Margin = new Padding(0, 2, 0, 2) };
        disablePadsChk.CheckedChanged += (s, e) => { if (!updatingControls) LocalPads.Use(null, !disablePadsChk.Checked); };
        statusGrid.Controls.Add(disablePadsChk, 1, 3);

        statusGroup.Controls.Add(statusGrid);
        root.Controls.Add(statusGroup, 0, 0);

        // 2. Quick actions
        var actionsRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 8, 0, 4) };
        rumbleTestBtn = new Button { Text = "Rumble Test", AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
        rumbleTestBtn.Click += (s, e) => RunAsyncAction("Rumble Test", () => bridge.RunRumbleTest());

        rumbleOnBtn = new Button { Text = "Enable BlueRetro Rumble", AutoSize = true, Padding = new Padding(6, 2, 6, 2), Enabled = false };
        rumbleOnBtn.Click += (s, e) => RunAsyncAction("Enable BlueRetro Rumble", () => bridge.RunRumbleOn());

        updateBoardBtn = new Button { Text = "Update Board...", AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
        updateBoardBtn.Click += (s, e) => StartBoardUpdate();

        checkUpdateBtn = new Button { Text = "Check for Updates", AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
        checkUpdateBtn.Click += (s, e) => OnUpdateButtonClick();

        openFolderBtn = new Button { Text = "Open Folder", AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
        openFolderBtn.Click += (s, e) =>
        {
            try { Process.Start("explorer.exe", AppMeta.InstallDir()); }
            catch (Exception ex) { EnqueueLocalLog("Open folder failed: " + ex.Message); }
        };

        actionsRow.Controls.Add(rumbleTestBtn);
        actionsRow.Controls.Add(rumbleOnBtn);
        actionsRow.Controls.Add(updateBoardBtn);
        actionsRow.Controls.Add(checkUpdateBtn);
        actionsRow.Controls.Add(openFolderBtn);
        root.Controls.Add(actionsRow, 0, 1);

        // 3. Options row
        var optionsGroup = new GroupBox { Text = "Options", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        var optionsRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        closeToTrayChk = new CheckBox { Text = "Close to tray", AutoSize = true, Margin = new Padding(0, 2, 16, 2) };
        minimizeToTrayChk = new CheckBox { Text = "Minimize to tray", AutoSize = true, Margin = new Padding(0, 2, 16, 2) };
        startWithWinChk = new CheckBox { Text = "Start with Windows", AutoSize = true, Margin = new Padding(0, 2, 0, 2) };

        closeToTrayChk.CheckedChanged += (s, e) => SaveTrayOptions();
        minimizeToTrayChk.CheckedChanged += (s, e) => SaveTrayOptions();
        startWithWinChk.CheckedChanged += (s, e) => OnStartWithWindowsChanged();

        optionsRow.Controls.Add(closeToTrayChk);
        optionsRow.Controls.Add(minimizeToTrayChk);
        optionsRow.Controls.Add(startWithWinChk);
        optionsGroup.Controls.Add(optionsRow);
        root.Controls.Add(optionsGroup, 0, 2);

        // 4. Live log
        var logGroup = new GroupBox { Text = "Log", Dock = DockStyle.Fill, Padding = new Padding(8) };
        var logLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        logLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        logLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        logBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = false,
            Font = new Font("Consolas", 9f),
            BackColor = SystemColors.Window
        };
        logLayout.Controls.Add(logBox, 0, 0);

        var logButtons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        copyLogBtn = new Button { Text = "Copy Log", AutoSize = true };
        copyLogBtn.Click += (s, e) => { try { if (logBox.TextLength > 0) Clipboard.SetText(logBox.Text); } catch { } };
        clearLogBtn = new Button { Text = "Clear", AutoSize = true };
        clearLogBtn.Click += (s, e) => { logLines.Clear(); logBox.Clear(); };
        logButtons.Controls.Add(copyLogBtn);
        logButtons.Controls.Add(clearLogBtn);
        logLayout.Controls.Add(logButtons, 0, 1);

        logGroup.Controls.Add(logLayout);
        root.Controls.Add(logGroup, 0, 3);

        // 5. Footer
        var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 2, AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var verLabel = new Label
        {
            Text = "cAIntroller " + AppMeta.Version(),
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Anchor = AnchorStyles.Left | AnchorStyles.Bottom,
            Margin = new Padding(0, 6, 0, 0)
        };
        quitBtn = new Button { Text = "Quit", AutoSize = true, Padding = new Padding(10, 2, 10, 2) };
        quitBtn.Click += (s, e) => QuitCleanly();
        footer.Controls.Add(verLabel, 0, 0);
        footer.Controls.Add(quitBtn, 1, 0);
        root.Controls.Add(footer, 0, 4);

        Controls.Add(root);
    }

    void InitTray(Icon appIcon)
    {
        try
        {
            var menu = new ContextMenuStrip();
            trayStatusItem = new ToolStripMenuItem("Status: NO BOARD") { Enabled = false };
            var openItem = new ToolStripMenuItem("Open cAIntroller", null, (s, e) => ShowFromTray())
            {
                Font = new Font(menu.Font, FontStyle.Bold)
            };
            var rumbleItem = new ToolStripMenuItem("Rumble Test", null, (s, e) => RunAsyncAction("Rumble Test", () => bridge.RunRumbleTest()));
            trayPadsItem = new ToolStripMenuItem(DisablePadsText, null, (s, e) => LocalPads.Use(null, settings.DisablePads));
            trayUpdateItem = new ToolStripMenuItem("Check for Updates", null, (s, e) => OnUpdateButtonClick());
            var quitItem = new ToolStripMenuItem("Quit", null, (s, e) => QuitCleanly());

            menu.Items.Add(trayStatusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(openItem);
            menu.Items.Add(trayPadsItem);
            menu.Items.Add(rumbleItem);
            menu.Items.Add(trayUpdateItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(quitItem);

            trayIcon = new NotifyIcon
            {
                Icon = appIcon,
                Text = "cAIntroller - NO BOARD",
                ContextMenuStrip = menu,
                Visible = true
            };
            trayIcon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowFromTray(); };
            trayIcon.DoubleClick += (s, e) => ShowFromTray();
            trayAvailable = true;
        }
        catch (Exception ex)
        {
            trayAvailable = false;
            allowVisible = true;
            ShowInTaskbar = true;
            EnqueueLocalLog("tray icon unavailable: " + ex.Message);
        }
    }

    void ApplyInitialSettings(string initialPort)
    {
        updatingControls = true;
        try
        {
            PopulatePorts(initialPort);
            closeToTrayChk.Checked = trayAvailable && settings.CloseToTray;
            minimizeToTrayChk.Checked = trayAvailable && settings.MinimizeToTray;
            closeToTrayChk.Enabled = trayAvailable;
            minimizeToTrayChk.Enabled = trayAvailable;
            startWithWinChk.Checked = StartupRegistry.IsEnabled(expectedExePath: Assembly.GetExecutingAssembly().Location);
        }
        finally { updatingControls = false; }
    }

    void PopulatePorts(string selectPort)
    {
        bool prev = updatingControls;
        updatingControls = true;
        try
        {
            var ports = SerialPort.GetPortNames().Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p).ToList();
            portCombo.Items.Clear();
            portCombo.Items.Add("Auto");
            foreach (var p in ports) portCombo.Items.Add(p);

            string target = string.IsNullOrWhiteSpace(selectPort) ? "Auto" : selectPort.Trim();
            int idx = -1;
            for (int i = 0; i < portCombo.Items.Count; i++)
            {
                if (string.Equals(portCombo.Items[i].ToString(), target, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            if (idx < 0 && !target.Equals("Auto", StringComparison.OrdinalIgnoreCase))
            {
                portCombo.Items.Add(target);
                idx = portCombo.Items.Count - 1;
            }
            portCombo.SelectedIndex = idx >= 0 ? idx : 0;
        }
        finally { updatingControls = prev; }
    }

    void OnPortSelectionChanged()
    {
        if (updatingControls || portCombo.SelectedItem == null) return;
        sessionPortOverride = null;
        string chosen = portCombo.SelectedItem.ToString();
        settings.ComPort = chosen;
        try { settings.Save(); } catch { }
        bridge.Reconnect(chosen);
    }

    void SaveTrayOptions()
    {
        if (updatingControls || !trayAvailable) return;
        settings.CloseToTray = closeToTrayChk.Checked;
        settings.MinimizeToTray = minimizeToTrayChk.Checked;
        try { settings.Save(); } catch { }
    }

    void OnStartWithWindowsChanged()
    {
        if (updatingControls) return;
        try
        {
            string exePath = Assembly.GetExecutingAssembly().Location;
            StartupRegistry.SetEnabled(startWithWinChk.Checked, exePath);
        }
        catch (Exception ex)
        {
            EnqueueLocalLog("startup setting failed: " + ex.Message);
            updatingControls = true;
            startWithWinChk.Checked = StartupRegistry.IsEnabled(expectedExePath: Assembly.GetExecutingAssembly().Location);
            updatingControls = false;
        }
    }

    void EnqueueLocalLog(string msg)
    {
        logQueue.Enqueue(DateTime.Now.ToString("HH:mm:ss.fff ") + msg);
    }

    void RunAsyncAction(string label, Func<string> action, bool alreadyBusy = false)
    {
        if (!alreadyBusy)
        {
            if (busyAction) return;
            busyAction = true;
            SetActionButtonsEnabled();
        }
        EnqueueLocalLog(label + "...");
        new Thread(() =>
        {
            string result;
            try { result = action(); }
            catch (Exception ex) { result = "ERROR " + ex.GetBaseException().Message; }
            EnqueueLocalLog(label + " -> " + result);
            InvokeSafe(() =>
            {
                busyAction = false;
                SetActionButtonsEnabled();
            });
        }) { IsBackground = true }.Start();
    }

    void StartBoardUpdate()
    {
        if (busyAction) return;
        busyAction = true;
        SetActionButtonsEnabled();
        bool started = false;
        try
        {
            string defaultFw = AppMeta.DefaultFirmwarePath();
            string chosenFile = null;
            if (File.Exists(defaultFw))
            {
                var r = MessageBox.Show(
                    this,
                    "Update the ESP32 board using the bundled firmware?\n\n" + defaultFw + "\n\nClick Yes to use this file, No to pick another .bin file, or Cancel to abort.",
                    "Update Board",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) return;
                if (r == DialogResult.Yes) chosenFile = defaultFw;
            }

            if (chosenFile == null)
            {
                using (var dlg = new OpenFileDialog
                {
                    Title = "Select ESP32 firmware (.bin)",
                    Filter = "Firmware files (*.bin)|*.bin|All files (*.*)|*.*",
                    InitialDirectory = Directory.Exists(Path.GetDirectoryName(defaultFw)) ? Path.GetDirectoryName(defaultFw) : AppMeta.InstallDir()
                })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    chosenFile = dlg.FileName;
                }
            }

            string selectedPort = portCombo.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(selectedPort) || selectedPort.Equals("Auto", StringComparison.OrdinalIgnoreCase))
                selectedPort = bridge.ActivePort;

            EnqueueLocalLog("Starting board firmware update...");

            new Thread(() =>
            {
                flashingFirmware = true;
                bridge.PauseBoard();
                try
                {
                    BoardUpdater.Update(selectedPort, chosenFile, msg => EnqueueLocalLog("update: " + msg));
                    EnqueueLocalLog("Board firmware update finished.");
                }
                catch (Exception ex)
                {
                    EnqueueLocalLog("update ERROR: " + ex.GetBaseException().Message);
                }
                finally
                {
                    flashingFirmware = false;
                    bridge.ResumeBoard();
                    InvokeSafe(() =>
                    {
                        busyAction = false;
                        stateDirty = true;
                        SetActionButtonsEnabled();
                    });
                }
            }) { IsBackground = true }.Start();
            started = true;
        }
        finally
        {
            if (!started)
            {
                busyAction = false;
                SetActionButtonsEnabled();
            }
        }
    }

    void OnUpdateButtonClick()
    {
        if (busyAction || checkingUpdates) return;
        if (availableUpdate == null) CheckForUpdatesAsync(userInitiated: true);
        else ApplyUpdate(availableUpdate, confirm: false);
    }

    void SetUpdateOffer(ReleaseInfo info)
    {
        availableUpdate = info;
        checkUpdateBtn.Text = info == null ? "Check for Updates" : "Update to build " + info.BuildNumber;
        if (trayUpdateItem != null) trayUpdateItem.Text = checkUpdateBtn.Text;
    }

    void CheckForUpdatesAsync(bool userInitiated)
    {
        checkingUpdates = true;
        SetActionButtonsEnabled();
        if (userInitiated) EnqueueLocalLog("Checking for updates...");

        new Thread(() =>
        {
            ReleaseInfo info = null;
            string error = null;
            try { info = AppUpdater.FetchLatestRelease(); }
            catch (Exception ex) { error = ex.GetBaseException().Message; }

            InvokeSafe(() =>
            {
                checkingUpdates = false;
                SetActionButtonsEnabled();
                if (error != null)
                {
                    if (userInitiated) EnqueueLocalLog("Update check failed: " + error);
                    return;
                }

                string current = AppMeta.Version();
                if (!AppUpdater.IsUpdateAvailable(current, info.BuildNumber))
                {
                    if (userInitiated)
                        EnqueueLocalLog(AppUpdater.ParseBuildNumber(current) == 0
                            ? "Running local build (" + current + "). Latest release is " + info.Name + "."
                            : "cAIntroller is up to date (" + current + ").");
                    return;
                }

                SetUpdateOffer(info);
                EnqueueLocalLog("Update available: " + info.Name + " (current: " + current + ")");
                if (info.FirmwareChanged)
                    EnqueueLocalLog("Board firmware also changed. Click Update Board after updating.");

                if (userInitiated && !busyAction) ApplyUpdate(info, confirm: true);
                else if (!Visible && trayIcon != null)
                {
                    try { trayIcon.ShowBalloonTip(4000, "cAIntroller update available",
                        info.Name + " is ready. Open cAIntroller to update.", ToolTipIcon.Info); }
                    catch { }
                }
            });
        }) { IsBackground = true }.Start();
    }

    void ApplyUpdate(ReleaseInfo info, bool confirm)
    {
        if (busyAction) return;
        if (String.IsNullOrEmpty(info.SetupDigest))
        {
            SetUpdateOffer(null);
            EnqueueLocalLog("Installer or checksum unavailable. Opening the release page.");
            try { Process.Start(AppUpdater.ReleasePage); } catch { }
            return;
        }

        busyAction = true;
        SetActionButtonsEnabled();
        bool started = false;
        try
        {
            if (!AppUpdater.IsInstalledCopy())
            {
                var choice = MessageBox.Show(this,
                    "Install " + info.Name + " separately? Your portable copy will be unchanged.\n\nChoose No to open the release page for the portable zip.",
                    "Update cAIntroller", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (choice == DialogResult.No)
                {
                    try { Process.Start(AppUpdater.ReleasePage); } catch { }
                }
                if (choice != DialogResult.Yes) return;
            }
            else if (confirm && MessageBox.Show(this, "Download and install " + info.Name + " now?",
                         "Update Available", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            bool wasHidden = !Visible;
            string portToRelaunch = sessionPortOverride;
            SetUpdateOffer(null); // A failed download must allow a fresh check of the rolling release.
            RunAsyncAction("Updating to " + info.Name, () =>
            {
                string exe = AppUpdater.DownloadAndVerifyInstaller(info, EnqueueLocalLog);
                AppUpdater.LaunchInstallerDetached(exe, relaunchGui: true, startInTray: wasHidden, comPort: portToRelaunch);
                // On first install there may be no installed CLI to stop the portable bridge.
                InvokeSafe(FinishQuitAfterStop);
                return "installer started";
            }, alreadyBusy: true);
            started = true;
        }
        finally
        {
            if (!started)
            {
                busyAction = false;
                SetActionButtonsEnabled();
            }
        }
    }

    void SetActionButtonsEnabled()
    {
        rumbleTestBtn.Enabled = !busyAction;
        rumbleOnBtn.Enabled = !busyAction && bridge.Link == "CONNECTED";
        updateBoardBtn.Enabled = !busyAction;
        checkUpdateBtn.Enabled = !busyAction && !checkingUpdates;
        if (trayUpdateItem != null) trayUpdateItem.Enabled = checkUpdateBtn.Enabled;
        portCombo.Enabled = !busyAction;
        refreshPortsBtn.Enabled = !busyAction;
    }

    void OnUiTick()
    {
        var batch = new List<string>();
        bool trimmed = false;
        string line;
        while (logQueue.TryDequeue(out line))
        {
            batch.Add(line);
            logLines.AddLast(line);
            while (logLines.Count > MaxLogLines) { logLines.RemoveFirst(); trimmed = true; }
        }
        if (batch.Count > 0)
        {
            bool autoScroll = logBox.SelectionLength == 0 && logBox.SelectionStart >= Math.Max(0, logBox.TextLength - 2);
            if (!trimmed)
            {
                string chunk = string.Join(Environment.NewLine, batch.ToArray()) + Environment.NewLine;
                if (autoScroll)
                {
                    logBox.AppendText(chunk);
                }
                else
                {
                    int selStart = logBox.SelectionStart;
                    int selLen = logBox.SelectionLength;
                    logBox.AppendText(chunk);
                    logBox.SelectionStart = Math.Min(selStart, logBox.TextLength);
                    logBox.SelectionLength = Math.Min(selLen, logBox.TextLength - logBox.SelectionStart);
                }
            }
            else
            {
                int selStart = logBox.SelectionStart;
                int selLen = logBox.SelectionLength;
                logBox.Text = string.Join(Environment.NewLine, logLines.ToArray()) + Environment.NewLine;
                if (autoScroll)
                {
                    logBox.SelectionStart = logBox.TextLength;
                    logBox.ScrollToCaret();
                }
                else
                {
                    logBox.SelectionStart = Math.Min(selStart, logBox.TextLength);
                    logBox.SelectionLength = Math.Min(selLen, logBox.TextLength - logBox.SelectionStart);
                }
            }
        }
        if (stateDirty)
        {
            stateDirty = false;
            RefreshStatusUi();
        }
    }

    void RefreshStatusUi()
    {
        string link = bridge.Link;
        linkBadge.Text = link;
        if (link == "CONNECTED") linkBadge.ForeColor = Color.FromArgb(20, 130, 60);
        else if (link == "WAITING" || link == "PAIRING") linkBadge.ForeColor = Color.FromArgb(180, 110, 0);
        else linkBadge.ForeColor = Color.FromArgb(160, 40, 40);

        string active = bridge.ActivePort;
        portStatusLabel.Text = string.IsNullOrEmpty(active) ? "" : ("active: " + active);
        RefreshPads();

        SetActionButtonsEnabled();

        if (trayIcon != null)
        {
            string tip = "cAIntroller - " + link;
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            trayIcon.Text = tip;
        }
        if (trayStatusItem != null)
            trayStatusItem.Text = "Status: " + link;
    }

    // One box per connected controller: ticked means that the PS2 gets its input.
    void RefreshPads()
    {
        updatingControls = true;
        var names = LocalPads.Connected();
        if (!names.SequenceEqual(padsPanel.Controls.OfType<CheckBox>().Select(c => c.Text)) || padsPanel.Controls.Count == 0)
        {
            foreach (var old in padsPanel.Controls.Cast<Control>().ToArray()) old.Dispose();
            foreach (var name in names)
            {
                var box = new CheckBox { Text = name, AutoSize = true, Margin = new Padding(0, 2, 16, 2) };
                box.CheckedChanged += (s, e) => { if (!updatingControls) LocalPads.Use(box.Text, box.Checked); };
                padsPanel.Controls.Add(box);
            }
            if (names.Count == 0) padsPanel.Controls.Add(new Label { Text = "none", AutoSize = true, Margin = new Padding(0, 4, 0, 4) });
        }
        foreach (var box in padsPanel.Controls.OfType<CheckBox>())
        {
            box.Checked = !settings.IgnoredPads.Contains(box.Text);
            box.Enabled = !settings.DisablePads;
        }
        disablePadsChk.Checked = settings.DisablePads;
        if (trayPadsItem != null) trayPadsItem.Checked = settings.DisablePads;
        updatingControls = false;
    }

    protected override void SetVisibleCore(bool value)
    {
        if (!allowVisible)
        {
            if (!IsHandleCreated) CreateHandle();
            base.SetVisibleCore(false);
            return;
        }
        base.SetVisibleCore(value);
    }

    void ShowFromTray()
    {
        allowVisible = true;
        ShowInTaskbar = true;
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    void HideToTray()
    {
        Hide();
        ShowInTaskbar = false;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized && trayAvailable && settings.MinimizeToTray && !allowClose)
        {
            HideToTray();
        }
    }

    bool ConfirmQuitDuringUpdate()
    {
        if (!flashingFirmware) return true;
        return MessageBox.Show(
            this,
            "A board firmware update is in progress. Quitting now will abort the update (the board keeps its old firmware). Quit anyway?",
            "Update in Progress",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning) == DialogResult.Yes;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!allowClose && e.CloseReason == CloseReason.UserClosing && trayAvailable && settings.CloseToTray)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }
        if (!allowClose && e.CloseReason == CloseReason.UserClosing && !ConfirmQuitDuringUpdate())
        {
            e.Cancel = true;
            return;
        }
        Cleanup();
        base.OnFormClosing(e);
    }

    bool ConfirmAndScheduleStopFromPipe()
    {
        try
        {
            if (IsDisposed || !IsHandleCreated) return true;
            bool allow = (bool)Invoke(new Func<bool>(() =>
            {
                if (!ConfirmQuitDuringUpdate()) return false;
                allowClose = true;
                BeginInvoke(new Action(FinishQuitAfterStop));
                return true;
            }));
            return allow;
        }
        catch { return true; }
    }

    void FinishQuitAfterStop()
    {
        allowClose = true;
        Cleanup();
        Close();
        Application.Exit();
    }

    void QuitCleanly()
    {
        if (!ConfirmQuitDuringUpdate()) return;
        FinishQuitAfterStop();
    }

    void Cleanup()
    {
        if (uiTimer != null) { try { uiTimer.Stop(); uiTimer.Dispose(); } catch { } uiTimer = null; }
        if (trayIcon != null)
        {
            try { trayIcon.Visible = false; trayIcon.Dispose(); } catch { }
            trayIcon = null;
        }
        bridge.Stop();
    }

    void InvokeSafe(Action action)
    {
        try
        {
            if (IsDisposed) return;
            if (!InvokeRequired) action();
            else if (IsHandleCreated) BeginInvoke(action);
        }
        catch { }
    }
}
