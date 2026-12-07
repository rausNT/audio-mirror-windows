namespace AudioMirrorApp;

using System.Diagnostics;

internal sealed class MainForm : Form
{
    private const int DeviceRefreshRetryTicks = 45;
    private readonly ComboBox sourceBox = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox firstTargetBox = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox secondTargetBox = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox thirdTargetBox = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly LevelMeter sourceMeter = new();
    private readonly LevelMeter firstMeter = new();
    private readonly LevelMeter secondMeter = new();
    private readonly LevelMeter thirdMeter = new();
    private readonly Label sourceLabel = new() { AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0) };
    private readonly Label firstTargetLabel = new() { AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0) };
    private readonly Label secondTargetLabel = new() { AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0) };
    private readonly CheckBox thirdTargetEnabledBox = new() { AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 3, 0, 0) };
    private readonly Label gainLabel = new() { AutoSize = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label delayLabel = new() { AutoSize = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label hintLabel = new() { AutoSize = true, Padding = new Padding(0, 0, 0, 8) };
    private readonly NumericUpDown firstGainBox = new() { DecimalPlaces = 2, Increment = 0.25M, Minimum = 0.01M, Maximum = 8M, Width = 90 };
    private readonly NumericUpDown secondGainBox = new() { DecimalPlaces = 2, Increment = 0.25M, Minimum = 0.01M, Maximum = 8M, Width = 90 };
    private readonly NumericUpDown thirdGainBox = new() { DecimalPlaces = 2, Increment = 0.25M, Minimum = 0.01M, Maximum = 8M, Width = 90 };
    private readonly NumericUpDown firstDelayBox = new() { Minimum = 0, Maximum = 2000, DecimalPlaces = 1, Increment = 0.1M, Width = 90 };
    private readonly NumericUpDown secondDelayBox = new() { Minimum = 0, Maximum = 2000, DecimalPlaces = 1, Increment = 0.1M, Width = 90 };
    private readonly NumericUpDown thirdDelayBox = new() { Minimum = 0, Maximum = 2000, DecimalPlaces = 1, Increment = 0.1M, Width = 90 };
    private readonly Button refreshButton = new() { Text = "Refresh" };
    private readonly Button startButton = new() { Text = "Start" };
    private readonly Button stopButton = new() { Text = "Stop", Enabled = false };
    private readonly Button saveButton = new() { Text = "Save" };
    private readonly Button startupButton = new() { Text = "Autostart" };
    private readonly Button soundSettingsButton = new() { Text = "Sound settings" };
    private readonly Button fixVolumeButton = new() { Text = "Unmute / 100%" };
    private readonly Button syncButton = new() { Text = "Sync" };
    private readonly Button testButton = new() { Text = "Test" };
    private readonly CheckBox splitLeftRightBox = new() { Text = "Split L/R", AutoSize = true };
    private readonly CheckBox autoRestartBox = new() { Text = "Auto restart", AutoSize = true, Checked = true };
    private readonly Label pageTitleLabel = new() { AutoSize = true };
    private readonly Label pageDescriptionLabel = new() { AutoSize = true };
    private readonly Label routingTitleLabel = new() { AutoSize = true };
    private readonly Label routingDescriptionLabel = new() { AutoSize = true };
    private readonly Label actionsTitleLabel = new() { AutoSize = true };
    private readonly Label formatTitleLabel = new() { AutoSize = true };
    private readonly Label statusTitleLabel = new() { AutoSize = true };
    private readonly Label formatLabel = new() { AutoSize = false, Height = 42, Dock = DockStyle.Fill };
    private readonly StatusLabel statusLabel = new() { Height = 200, Dock = DockStyle.Fill };
    private readonly Label syncChartTitle = new() { AutoSize = true };
    private readonly Button syncTestButton = new() { AutoSize = true, Enabled = false };
    private readonly SyncChart syncChart = new() { Height = 170, Dock = DockStyle.Top, Margin = new Padding(0) };
    private readonly Panel navigationPanel = new() { Dock = DockStyle.Fill };
    private readonly Button navOverviewButton = new() { Text = "Overview" };
    private readonly Button navSoundButton = new() { Text = "Sound settings" };
    private readonly Button navTestButton = new() { Text = "Test speakers" };
    private readonly Button navWizardButton = new() { Text = "Setup wizard" };
    private readonly Button navHelpButton = new() { Text = "Help" };
    private readonly System.Windows.Forms.Timer statsTimer = new() { Interval = 500 };
    private readonly System.Windows.Forms.Timer meterTimer = new() { Interval = 60 };
    private readonly System.Windows.Forms.Timer watchdogTimer = new() { Interval = 2000 };
    private readonly System.Windows.Forms.Timer deviceRefreshTimer = new() { Interval = 2000 };
    private readonly MenuStrip menuStrip = new();
    private readonly ToolStripMenuItem fileMenu = new("&File");
    private readonly ToolStripMenuItem actionsMenu = new("&Actions");
    private readonly ToolStripMenuItem helpMenu = new("&Help");
    private readonly ToolStripMenuItem languageMenu = new("&Language");
    private readonly ToolStripMenuItem menuStartItem = new("&Start");
    private readonly ToolStripMenuItem menuStopItem = new("S&top");
    private readonly ToolStripMenuItem menuSaveItem = new("&Save settings");
    private readonly ToolStripMenuItem menuAutostartItem = new("&Autostart");
    private readonly ToolStripMenuItem menuExitItem = new("E&xit");
    private readonly ToolStripMenuItem menuRefreshItem = new("&Refresh devices");
    private readonly ToolStripMenuItem menuSoundItem = new("&Sound settings");
    private readonly ToolStripMenuItem menuSyncItem = new("S&ync");
    private readonly ToolStripMenuItem menuTestItem = new("&Test speakers");
    private readonly ToolStripMenuItem menuSplitItem = new("Split &L/R") { CheckOnClick = true };
    private readonly ToolStripMenuItem menuWizardItem = new("&Setup wizard");
    private readonly ToolStripMenuItem menuHelpItem = new("&User help");
    private readonly ToolStripMenuItem menuAboutItem = new("&About AudioMirror");
    private readonly NotifyIcon notifyIcon = new();
    private readonly ContextMenuStrip trayMenu = new();
    private readonly ToolStripMenuItem trayOpenItem = new("&Open AudioMirror");
    private readonly ToolStripMenuItem trayStartItem = new("&Start");
    private readonly ToolStripMenuItem trayStopItem = new("S&top");
    private readonly ToolStripMenuItem trayTestItem = new("&Test speakers");
    private readonly ToolStripMenuItem traySoundItem = new("&Sound settings");
    private readonly ToolStripMenuItem trayHelpItem = new("&Help");
    private readonly ToolStripMenuItem trayExitItem = new("E&xit");
    private readonly List<ToolStripMenuItem> languageItems = [];
    private AppSettings settings;
    private readonly bool startAfterShown;
    private bool allowExit;
    private bool restarting;
    private bool desiredMirroring;
    private bool restartAfterDeviceRefresh;
    private int pendingDeviceRefreshTicks;
    private string deviceRefreshReasonKey = "DeviceChange";
    private IReadOnlyList<AudioDeviceInfo> devices = [];
    private WasapiMirrorEngine? engine;
    private CancellationTokenSource? syncTestCancellation;

    public MainForm(bool startAfterShown)
    {
        this.startAfterShown = startAfterShown;
        Text = $"AudioMirror {AppVersion.Display}";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1090, 720);
        MinimumSize = new Size(960, 640);

        settings = SettingsStore.Load();
        AppText.SetLanguage(settings.LanguageCode);
        BuildLayout();
        BuildTrayMenu();
        WireEvents();
        ApplyLocalization();
        RefreshDevices();
        ApplySettingsToControls();
        Shown += (_, _) =>
        {
            if (!settings.OnboardingCompleted && !this.startAfterShown)
            {
                ShowSetupWizard(markCompleted: true);
                return;
            }

            FocusDefaultButton();

            if (this.startAfterShown)
            {
                desiredMirroring = true;
                if (!StartMirror(showErrors: false))
                {
                    ScheduleDeviceRefresh("SystemResume", restartWhenReady: true);
                }
            }
        };
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!allowExit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        notifyIcon.Visible = false;
        syncTestCancellation?.Cancel();
        notifyIcon.Dispose();
        engine?.Dispose();
        DisposeDevices(devices);
        Microsoft.Win32.SystemEvents.PowerModeChanged -= SystemEventsPowerModeChanged;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= SystemEventsDisplaySettingsChanged;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= SystemEventsUserPreferenceChanged;
        base.OnFormClosing(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateTextWidths();
    }

    protected override void WndProc(ref Message m)
    {
        const int wmDeviceChange = 0x0219;
        base.WndProc(ref m);

        if (m.Msg == wmDeviceChange)
        {
            ScheduleDeviceRefresh("DeviceChange", engine is not null || desiredMirroring);
        }
    }

    private void BuildLayout()
    {
        BuildMenu();

        var shell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(0),
            AutoSize = false
        };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var navStack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 7,
            Padding = new Padding(8, 16, 8, 0)
        };
        navStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        navStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        navStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        navStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        navStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        navStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        navStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var navTitle = new Label
        {
            Text = "AudioMirror",
            AutoSize = true,
            Font = FluentTheme.Font(10.5f, FontStyle.Bold),
            Margin = new Padding(10, 0, 0, 14)
        };
        ConfigureNavButton(navOverviewButton);
        ConfigureNavButton(navSoundButton);
        ConfigureNavButton(navTestButton);
        ConfigureNavButton(navWizardButton);
        ConfigureNavButton(navHelpButton);
        navStack.Controls.Add(navTitle, 0, 0);
        navStack.Controls.Add(navOverviewButton, 0, 1);
        navStack.Controls.Add(navSoundButton, 0, 2);
        navStack.Controls.Add(navTestButton, 0, 3);
        navStack.Controls.Add(navWizardButton, 0, 4);
        navStack.Controls.Add(navHelpButton, 0, 5);
        navigationPanel.Controls.Add(navStack);

        var scrollHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(30, 20, 30, 20)
        };

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 6
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        pageTitleLabel.Font = FluentTheme.Font(20f, FontStyle.Bold);
        pageTitleLabel.Margin = new Padding(0, 0, 0, 4);
        pageDescriptionLabel.Font = FluentTheme.Font(9.5f);
        pageDescriptionLabel.Margin = new Padding(0, 0, 0, 14);

        var routingCard = new CardPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(22, 14, 22, 14),
            Margin = new Padding(0, 0, 0, 12)
        };
        var routingContent = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3
        };
        routingTitleLabel.Font = FluentTheme.Font(11.5f, FontStyle.Bold);
        routingTitleLabel.Margin = new Padding(0, 0, 0, 2);
        routingDescriptionLabel.Font = FluentTheme.Font(9f);
        routingDescriptionLabel.Margin = new Padding(0, 0, 0, 8);

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 5,
            RowCount = 5,
            AutoSize = true
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));

        AddRow(grid, 0, sourceMeter, sourceLabel, sourceBox, null, null);
        AddRow(grid, 1, firstMeter, firstTargetLabel, firstTargetBox, firstGainBox, firstDelayBox);
        AddRow(grid, 2, secondMeter, secondTargetLabel, secondTargetBox, secondGainBox, secondDelayBox);
        AddRow(grid, 3, thirdMeter, thirdTargetEnabledBox, thirdTargetBox, thirdGainBox, thirdDelayBox);

        grid.Controls.Add(new Label { Text = "", AutoSize = true }, 0, 4);
        grid.Controls.Add(new Label { Text = "", AutoSize = true }, 1, 4);
        grid.Controls.Add(new Label { Text = "", AutoSize = true }, 2, 4);
        grid.Controls.Add(gainLabel, 3, 4);
        grid.Controls.Add(delayLabel, 4, 4);
        routingContent.Controls.Add(routingTitleLabel, 0, 0);
        routingContent.Controls.Add(routingDescriptionLabel, 0, 1);
        routingContent.Controls.Add(grid, 0, 2);
        routingCard.Controls.Add(routingContent);

        var controlCard = new CardPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(22, 14, 22, 14),
            Margin = new Padding(0, 0, 0, 12)
        };
        var controlContent = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 4
        };
        actionsTitleLabel.Font = FluentTheme.Font(11.5f, FontStyle.Bold);
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(0, 8, 0, 0),
            Margin = new Padding(0)
        };
        buttons.Controls.AddRange([refreshButton, startButton, stopButton, saveButton, startupButton, soundSettingsButton, fixVolumeButton, syncButton, testButton]);

        var options = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(0, 4, 0, 0),
            Margin = new Padding(0)
        };
        options.Controls.AddRange([splitLeftRightBox, autoRestartBox]);

        hintLabel.Margin = new Padding(0, 6, 0, 0);
        controlContent.Controls.Add(actionsTitleLabel, 0, 0);
        controlContent.Controls.Add(buttons, 0, 1);
        controlContent.Controls.Add(options, 0, 2);
        controlContent.Controls.Add(hintLabel, 0, 3);
        controlCard.Controls.Add(controlContent);

        var formatCard = new CardPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(22, 14, 22, 14),
            Margin = new Padding(0, 0, 6, 0)
        };
        var formatContent = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2
        };
        formatTitleLabel.Font = FluentTheme.Font(11.5f, FontStyle.Bold);
        formatLabel.BorderStyle = BorderStyle.None;
        formatLabel.Height = 36;
        formatLabel.Padding = new Padding(0, 6, 0, 0);
        formatContent.Controls.Add(formatTitleLabel, 0, 0);
        formatContent.Controls.Add(formatLabel, 0, 1);
        formatCard.Controls.Add(formatContent);

        var statusCard = new CardPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(22, 14, 22, 14),
            Margin = new Padding(6, 0, 0, 0)
        };
        var statusContent = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2
        };
        statusTitleLabel.Font = FluentTheme.Font(11.5f, FontStyle.Bold);
        statusLabel.Padding = new Padding(0, 6, 0, 0);
        statusContent.Controls.Add(statusTitleLabel, 0, 0);
        statusContent.Controls.Add(statusLabel, 0, 1);
        statusCard.Controls.Add(statusContent);

        var bottomGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        bottomGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        bottomGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        bottomGrid.Controls.Add(formatCard, 0, 0);
        bottomGrid.Controls.Add(statusCard, 1, 0);

        var chartCard = new CardPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(22, 14, 22, 14),
            Margin = new Padding(0, 0, 0, 12)
        };
        var chartContent = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0)
        };
        syncChartTitle.Font = FluentTheme.Font(11.5f, FontStyle.Bold);
        var chartHeader = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0) };
        chartHeader.Controls.Add(syncChartTitle);
        chartHeader.Controls.Add(syncTestButton);
        chartContent.Controls.Add(chartHeader, 0, 0);
        chartContent.Controls.Add(syncChart, 0, 1);
        chartCard.Controls.Add(chartContent);

        content.Controls.Add(pageTitleLabel, 0, 0);
        content.Controls.Add(pageDescriptionLabel, 0, 1);
        content.Controls.Add(routingCard, 0, 2);
        content.Controls.Add(controlCard, 0, 3);
        content.Controls.Add(chartCard, 0, 4);
        content.Controls.Add(bottomGrid, 0, 5);
        scrollHost.Controls.Add(content);

        shell.Controls.Add(navigationPanel, 0, 0);
        shell.Controls.Add(scrollHost, 1, 0);
        Controls.Add(shell);
        Controls.Add(menuStrip);
        MainMenuStrip = menuStrip;
        UpdateTextWidths();
        ApplyVisualTheme();
    }

    private void BuildMenu()
    {
        fileMenu.DropDownItems.AddRange([
            menuStartItem,
            menuStopItem,
            new ToolStripSeparator(),
            menuSaveItem,
            menuAutostartItem,
            new ToolStripSeparator(),
            menuExitItem
        ]);

        actionsMenu.DropDownItems.AddRange([
            menuRefreshItem,
            menuSoundItem,
            menuSyncItem,
            menuTestItem,
            new ToolStripSeparator(),
            menuSplitItem
        ]);

        BuildLanguageMenu();

        helpMenu.DropDownItems.AddRange([
            menuWizardItem,
            menuHelpItem,
            menuAboutItem
        ]);

        menuStrip.Items.AddRange([fileMenu, actionsMenu, languageMenu, helpMenu]);
    }

    private void BuildLanguageMenu()
    {
        foreach (var language in AppText.Options)
        {
            var item = new ToolStripMenuItem(language.Name)
            {
                Tag = language.Code,
                CheckOnClick = false
            };
            item.Click += (_, _) => SetLanguage(language.Code);
            languageItems.Add(item);
            languageMenu.DropDownItems.Add(item);
        }
    }

    private void BuildTrayMenu()
    {
        trayMenu.Items.AddRange([
            trayOpenItem,
            new ToolStripSeparator(),
            trayStartItem,
            trayStopItem,
            trayTestItem,
            traySoundItem,
            trayHelpItem,
            new ToolStripSeparator(),
            trayExitItem
        ]);

        notifyIcon.Icon = Icon ?? SystemIcons.Application;
        notifyIcon.Text = "AudioMirror";
        notifyIcon.ContextMenuStrip = trayMenu;
        notifyIcon.Visible = true;
    }

    private static void AddRow(TableLayoutPanel grid, int row, LevelMeter meter, Control label, Control deviceControl, Control? gainControl, Control? delayControl)
    {
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        meter.Margin = new Padding(0, 5, 6, 0);
        grid.Controls.Add(meter, 0, row);
        grid.Controls.Add(label, 1, row);
        deviceControl.Dock = DockStyle.Fill;
        grid.Controls.Add(deviceControl, 2, row);

        if (gainControl is not null)
        {
            grid.Controls.Add(gainControl, 3, row);
        }

        if (delayControl is not null)
        {
            grid.Controls.Add(delayControl, 4, row);
        }
    }

    private static void ConfigureNavButton(Button button)
    {
        button.Dock = DockStyle.Top;
        button.Height = 36;
        button.Margin = new Padding(0, 0, 0, 4);
        button.Padding = new Padding(12, 0, 0, 0);
        button.TextAlign = ContentAlignment.MiddleLeft;
        button.FlatStyle = FlatStyle.Flat;
        button.TabStop = false;
        button.UseVisualStyleBackColor = false;
    }

    private void WireEvents()
    {
        refreshButton.Click += (_, _) => RefreshDevices();
        startButton.Click += (_, _) => StartMirror();
        stopButton.Click += (_, _) => StopMirror();
        saveButton.Click += (_, _) => SaveSettingsFromControls();
        startupButton.Click += (_, _) => RegisterStartup();
        soundSettingsButton.Click += (_, _) => OpenSoundSettings();
        fixVolumeButton.Click += (_, _) => FixSelectedDeviceVolumes();
        syncButton.Click += (_, _) => SyncAppSettings();
        testButton.Click += (_, _) => OpenTestWindow();
        navOverviewButton.Click += (_, _) => FocusDefaultButton();
        navSoundButton.Click += (_, _) => OpenSoundSettings();
        navTestButton.Click += (_, _) => OpenTestWindow();
        navWizardButton.Click += (_, _) => ShowSetupWizard(markCompleted: true);
        navHelpButton.Click += (_, _) => ShowHelp();
        menuStartItem.Click += (_, _) => StartMirror();
        menuStopItem.Click += (_, _) => StopMirror();
        menuSaveItem.Click += (_, _) => SaveSettingsFromControls();
        menuAutostartItem.Click += (_, _) => RegisterStartup();
        menuExitItem.Click += (_, _) => ExitApplication();
        menuRefreshItem.Click += (_, _) => RefreshDevices();
        menuSoundItem.Click += (_, _) => OpenSoundSettings();
        menuSyncItem.Click += (_, _) => SyncAppSettings();
        menuTestItem.Click += (_, _) => OpenTestWindow();
        menuSplitItem.CheckedChanged += (_, _) =>
        {
            if (splitLeftRightBox.Checked != menuSplitItem.Checked)
            {
                splitLeftRightBox.Checked = menuSplitItem.Checked;
            }
        };
        menuWizardItem.Click += (_, _) => ShowSetupWizard(markCompleted: true);
        menuHelpItem.Click += (_, _) => ShowHelp();
        menuAboutItem.Click += (_, _) => ShowAbout();
        trayOpenItem.Click += (_, _) => ShowMainWindow();
        trayStartItem.Click += (_, _) => StartMirror();
        trayStopItem.Click += (_, _) => StopMirror();
        trayTestItem.Click += (_, _) => OpenTestWindow();
        traySoundItem.Click += (_, _) => OpenSoundSettings();
        trayHelpItem.Click += (_, _) => ShowHelp();
        trayExitItem.Click += (_, _) => ExitApplication();
        notifyIcon.DoubleClick += (_, _) => ShowMainWindow();
        sourceMeter.Click += (_, _) => OpenSoundSettings();
        firstMeter.Click += (_, _) => OpenSoundSettings();
        secondMeter.Click += (_, _) => OpenSoundSettings();
        thirdMeter.Click += (_, _) => OpenSoundSettings();
        sourceBox.SelectedIndexChanged += (_, _) => UpdateFormatWarning();
        firstTargetBox.SelectedIndexChanged += (_, _) => UpdateFormatWarning();
        secondTargetBox.SelectedIndexChanged += (_, _) => UpdateFormatWarning();
        thirdTargetBox.SelectedIndexChanged += (_, _) => UpdateFormatWarning();
        firstGainBox.ValueChanged += (_, _) => PushLiveSettings();
        secondGainBox.ValueChanged += (_, _) => PushLiveSettings();
        thirdGainBox.ValueChanged += (_, _) => PushLiveSettings();
        firstDelayBox.ValueChanged += (_, _) => PushLiveSettings();
        secondDelayBox.ValueChanged += (_, _) => PushLiveSettings();
        thirdDelayBox.ValueChanged += (_, _) => PushLiveSettings();
        thirdTargetEnabledBox.CheckedChanged += (_, _) =>
        {
            UpdateThirdTargetState();
            PushLiveSettings();
            UpdateFormatWarning();
        };
        splitLeftRightBox.CheckedChanged += (_, _) =>
        {
            if (menuSplitItem.Checked != splitLeftRightBox.Checked)
            {
                menuSplitItem.Checked = splitLeftRightBox.Checked;
            }
            if (!splitLeftRightBox.Checked)
            {
                syncTestCancellation?.Cancel();
            }
            PushLiveSettings();
            UpdateSyncTestButton();
        };
        statsTimer.Tick += (_, _) => UpdateStatus();
        syncTestButton.Click += async (_, _) => await ToggleSyncTestAsync();
        meterTimer.Tick += (_, _) => UpdateMeters();
        watchdogTimer.Tick += (_, _) => WatchdogTick();
        deviceRefreshTimer.Tick += (_, _) => DeviceRefreshTick();
        Microsoft.Win32.SystemEvents.PowerModeChanged += SystemEventsPowerModeChanged;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += SystemEventsDisplaySettingsChanged;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += SystemEventsUserPreferenceChanged;
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized)
            {
                HideToTray();
            }
        };
    }

    private void SetLanguage(string code)
    {
        AppText.SetLanguage(code);
        settings.LanguageCode = AppText.CurrentCode;
        try
        {
            settings = ReadSettingsFromControls();
            settings.LanguageCode = AppText.CurrentCode;
        }
        catch
        {
            // Language can still be changed while devices are temporarily unavailable.
        }

        SettingsStore.Save(settings);
        ApplyLocalization();
        RefreshDevices(preserveCurrentSelection: true, updateStatus: false);
        UpdateStatus();
    }

    private void ApplyLocalization()
    {
        fileMenu.Text = AppText.T("File");
        actionsMenu.Text = AppText.T("Actions");
        languageMenu.Text = AppText.T("Language");
        helpMenu.Text = AppText.T("Help");
        menuStartItem.Text = AppText.T("Start");
        menuStopItem.Text = AppText.T("Stop");
        menuSaveItem.Text = AppText.T("SaveSettings");
        menuAutostartItem.Text = AppText.T("Autostart");
        menuExitItem.Text = AppText.T("Exit");
        menuRefreshItem.Text = AppText.T("RefreshDevices");
        menuSoundItem.Text = AppText.T("SoundSettings");
        menuSyncItem.Text = AppText.T("Sync");
        menuTestItem.Text = AppText.T("TestSpeakers");
        menuSplitItem.Text = AppText.T("SplitLR");
        menuWizardItem.Text = AppText.T("SetupWizard");
        menuHelpItem.Text = AppText.T("UserHelp");
        menuAboutItem.Text = AppText.T("AboutAudioMirror");

        navOverviewButton.Text = AppText.T("Overview");
        navSoundButton.Text = AppText.T("SoundSettings");
        navTestButton.Text = AppText.T("TestSpeakers");
        navWizardButton.Text = AppText.T("SetupWizard");
        navHelpButton.Text = AppText.T("UserHelp");

        trayOpenItem.Text = AppText.T("OpenAudioMirror");
        trayStartItem.Text = AppText.T("Start");
        trayStopItem.Text = AppText.T("Stop");
        trayTestItem.Text = AppText.T("TestSpeakers");
        traySoundItem.Text = AppText.T("SoundSettings");
        trayHelpItem.Text = AppText.T("Help");
        trayExitItem.Text = AppText.T("Exit");

        refreshButton.Text = AppText.T("Refresh");
        startButton.Text = AppText.T("Start");
        stopButton.Text = AppText.T("Stop");
        saveButton.Text = AppText.T("Save");
        startupButton.Text = AppText.T("Autostart");
        soundSettingsButton.Text = AppText.T("Sound");
        fixVolumeButton.Text = AppText.T("FixVolume");
        syncButton.Text = AppText.T("Sync");
        testButton.Text = AppText.T("Test");
        splitLeftRightBox.Text = AppText.T("SplitLR");
        autoRestartBox.Text = AppText.T("AutoRestart");

        sourceLabel.Text = AppText.T("Source");
        firstTargetLabel.Text = AppText.T("Target1");
        secondTargetLabel.Text = AppText.T("Target2");
        thirdTargetEnabledBox.Text = AppText.T("Target3");
        gainLabel.Text = AppText.T("Gain");
        delayLabel.Text = AppText.T("DelayMs");
        hintLabel.Text = AppText.T("Hint");
        pageTitleLabel.Text = AppText.T("MainTitle");
        pageDescriptionLabel.Text = AppText.T("MainDescription");
        routingTitleLabel.Text = AppText.T("RoutingTitle");
        routingDescriptionLabel.Text = AppText.T("RoutingDescription");
        actionsTitleLabel.Text = AppText.T("ActionsTitle");
        formatTitleLabel.Text = AppText.T("FormatTitle");
        statusTitleLabel.Text = AppText.T("StatusTitle");
        ApplyTooltips();

        foreach (var item in languageItems)
        {
            item.Checked = string.Equals(item.Tag as string, AppText.CurrentCode, StringComparison.OrdinalIgnoreCase);
        }

        FitCommandButton(refreshButton);
        FitCommandButton(startButton);
        FitCommandButton(stopButton);
        FitCommandButton(saveButton);
        FitCommandButton(startupButton);
        FitCommandButton(soundSettingsButton);
        FitCommandButton(fixVolumeButton);
        FitCommandButton(syncButton);
        FitCommandButton(testButton);
        ApplyVisualTheme();
        UpdateCommandState();
    }

    private void ApplyVisualTheme()
    {
        var colors = FluentTheme.Current;
        FluentTheme.ApplyWindow(this);
        navigationPanel.BackColor = colors.SurfaceAlt;
        pageDescriptionLabel.ForeColor = colors.SecondaryText;
        routingDescriptionLabel.ForeColor = colors.SecondaryText;
        hintLabel.ForeColor = colors.SecondaryText;
        statusTitleLabel.ForeColor = colors.Text;
        syncChartTitle.Text = AppText.T("SyncChartTitle");
        syncChartTitle.ForeColor = colors.Text;
        UpdateSyncTestButton();
        SetTooltip(AppText.T("SyncTestHint"), syncTestButton);
        statusLabel.BackColor = colors.Surface;
        statusLabel.ForeColor = colors.SecondaryText;
        formatLabel.ForeColor = colors.SecondaryText;
        StyleNavButton(navOverviewButton, colors, selected: true);
        StyleNavButton(navSoundButton, colors);
        StyleNavButton(navTestButton, colors);
        StyleNavButton(navWizardButton, colors);
        StyleNavButton(navHelpButton, colors);

        FluentTheme.StyleButton(startButton, colors, primary: true);
        FluentTheme.StyleButton(stopButton, colors, destructive: true);
        foreach (var button in new[] { refreshButton, saveButton, startupButton, soundSettingsButton, fixVolumeButton, syncButton, testButton, syncTestButton })
        {
            FluentTheme.StyleButton(button, colors);
        }
    }

    private static void StyleNavButton(Button button, FluentColors colors, bool selected = false)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.UseVisualStyleBackColor = false;
        button.BackColor = selected
            ? FluentTheme.Blend(colors.Accent, colors.SurfaceAlt, colors.Dark ? 0.20f : 0.10f)
            : Color.Transparent;
        button.ForeColor = colors.Text;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = FluentTheme.Blend(colors.Accent, colors.SurfaceAlt, colors.Dark ? 0.16f : 0.08f);
        button.FlatAppearance.MouseDownBackColor = FluentTheme.Blend(colors.Accent, colors.SurfaceAlt, colors.Dark ? 0.24f : 0.14f);
    }

    private void UpdateTextWidths()
    {
        var sidebarWidth = navigationPanel.Width > 0 ? navigationPanel.Width : 220;
        var contentWidth = Math.Max(320, ClientSize.Width - sidebarWidth - 96);
        pageDescriptionLabel.MaximumSize = new Size(contentWidth, 0);
        routingDescriptionLabel.MaximumSize = new Size(contentWidth, 0);
        hintLabel.MaximumSize = new Size(contentWidth, 0);
    }

    private void FocusDefaultButton()
    {
        ActiveControl = startButton.Enabled ? startButton : refreshButton;
    }

    private void ApplyTooltips()
    {
        SetTooltip(AppText.T("TooltipSource"), sourceLabel, sourceBox, sourceMeter);
        SetTooltip(AppText.T("TooltipTarget"), firstTargetLabel, firstTargetBox, firstMeter);
        SetTooltip(AppText.T("TooltipTarget"), secondTargetLabel, secondTargetBox, secondMeter);
        SetTooltip(AppText.T("TooltipTarget"), thirdTargetEnabledBox, thirdTargetBox, thirdMeter);
        SetTooltip(AppText.T("TooltipGain"), gainLabel, firstGainBox, secondGainBox, thirdGainBox);
        SetTooltip(AppText.T("TooltipDelay"), delayLabel, firstDelayBox, secondDelayBox, thirdDelayBox);
        SetTooltip(AppText.T("TooltipSplit"), splitLeftRightBox, menuSplitItem);
        SetTooltip(AppText.T("TooltipAutoRestart"), autoRestartBox);
        SetTooltip(AppText.T("TooltipFixVolume"), fixVolumeButton);
        SetTooltip(AppText.T("TooltipSafeLevels"), syncButton, menuSyncItem);
        SetTooltip(AppText.T("TooltipTest"), testButton, menuTestItem, trayTestItem);
    }

    private static void SetTooltip(string text, params object[] targets)
    {
        foreach (var target in targets)
        {
            switch (target)
            {
                case Control control:
                    ToolTipProvider.SetToolTip(control, text);
                    break;
                case ToolStripItem item:
                    item.ToolTipText = text;
                    break;
            }
        }
    }

    private static void FitCommandButton(Button button)
    {
        button.AutoSize = true;
        button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        button.MinimumSize = new Size(72, 28);
        button.MaximumSize = new Size(180, 0);
    }

    private void RefreshDevices()
    {
        RefreshDevices(preserveCurrentSelection: true, updateStatus: true);
    }

    private void RefreshDevices(bool preserveCurrentSelection, bool updateStatus)
    {
        var currentSourceId = preserveCurrentSelection ? SelectedDeviceId(sourceBox) : null;
        var currentFirstId = preserveCurrentSelection ? SelectedDeviceId(firstTargetBox) : null;
        var currentSecondId = preserveCurrentSelection ? SelectedDeviceId(secondTargetBox) : null;
        var currentThirdId = preserveCurrentSelection ? SelectedDeviceId(thirdTargetBox) : null;
        if (!DistinctDeviceIds(currentSourceId, currentFirstId, currentSecondId, thirdTargetEnabledBox.Checked ? currentThirdId : null))
        {
            currentSourceId = null;
            currentFirstId = null;
            currentSecondId = null;
            currentThirdId = null;
        }

        var previousDevices = devices;
        devices = CoreAudio.GetRenderDevices(PinnedDeviceIds(currentSourceId, currentFirstId, currentSecondId, currentThirdId));
        FillDeviceBox(sourceBox);
        FillDeviceBox(firstTargetBox);
        FillDeviceBox(secondTargetBox);
        FillDeviceBox(thirdTargetBox);
        ApplySettingsToControls(currentSourceId, currentFirstId, currentSecondId, currentThirdId);
        DisposeDevices(previousDevices);
        UpdateFormatWarning();
        if (updateStatus)
        {
            statusLabel.Text = AppText.F("DevicesRefreshed", devices.Count);
        }
    }

    private void FillDeviceBox(ComboBox box)
    {
        box.Items.Clear();
        foreach (var device in devices)
        {
            box.Items.Add(device);
        }
    }

    private static void DisposeDevices(IEnumerable<AudioDeviceInfo> deviceInfos)
    {
        foreach (var device in deviceInfos)
        {
            device.Dispose();
        }
    }

    private IEnumerable<string?> PinnedDeviceIds(string? preferredSourceId, string? preferredFirstId, string? preferredSecondId, string? preferredThirdId)
    {
        yield return preferredSourceId;
        yield return preferredFirstId;
        yield return preferredSecondId;
        yield return preferredThirdId;
        yield return settings.SourceDeviceId;
        yield return settings.FirstTargetDeviceId;
        yield return settings.SecondTargetDeviceId;
        yield return settings.ThirdTargetDeviceId;
    }

    private void ApplySettingsToControls(string? preferredSourceId = null, string? preferredFirstId = null, string? preferredSecondId = null, string? preferredThirdId = null)
    {
        SelectDevice(sourceBox, preferredSourceId, settings.SourceDeviceId, settings.SourceDeviceName, settings.SourceIndex);
        SelectDevice(firstTargetBox, preferredFirstId, settings.FirstTargetDeviceId, settings.FirstTargetDeviceName, settings.FirstTargetIndex);
        SelectDevice(secondTargetBox, preferredSecondId, settings.SecondTargetDeviceId, settings.SecondTargetDeviceName, settings.SecondTargetIndex);
        SelectDevice(thirdTargetBox, preferredThirdId, settings.ThirdTargetDeviceId, settings.ThirdTargetDeviceName, settings.ThirdTargetIndex);
        firstGainBox.Value = ClampDecimal((decimal)settings.FirstGain, firstGainBox.Minimum, firstGainBox.Maximum);
        secondGainBox.Value = ClampDecimal((decimal)settings.SecondGain, secondGainBox.Minimum, secondGainBox.Maximum);
        thirdGainBox.Value = ClampDecimal((decimal)settings.ThirdGain, thirdGainBox.Minimum, thirdGainBox.Maximum);
        firstDelayBox.Value = ClampDecimal(settings.FirstDelayMs, firstDelayBox.Minimum, firstDelayBox.Maximum);
        secondDelayBox.Value = ClampDecimal(settings.SecondDelayMs, secondDelayBox.Minimum, secondDelayBox.Maximum);
        thirdDelayBox.Value = ClampDecimal(settings.ThirdDelayMs, thirdDelayBox.Minimum, thirdDelayBox.Maximum);
        thirdTargetEnabledBox.Checked = settings.ThirdTargetEnabled;
        splitLeftRightBox.Checked = settings.SplitLeftRight;
        autoRestartBox.Checked = settings.AutoRestart;
        menuSplitItem.Checked = settings.SplitLeftRight;
        UpdateThirdTargetState();
        UpdateCommandState();
    }

    private static decimal ClampDecimal(decimal value, decimal minimum, decimal maximum)
    {
        return Math.Min(Math.Max(value, minimum), maximum);
    }

    private static void SelectDevice(ComboBox box, string? preferredId, string? savedId, string? savedName, int savedIndex)
    {
        if (TrySelectById(box, preferredId) ||
            TrySelectById(box, savedId) ||
            TrySelectByName(box, savedName) ||
            TrySelectByIndex(box, savedIndex))
        {
            return;
        }

        if (box.Items.Count > 0)
        {
            box.SelectedIndex = 0;
        }
        else
        {
            box.SelectedIndex = -1;
        }
    }

    private static bool TrySelectById(ComboBox box, string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return false;
        }

        for (var i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is AudioDeviceInfo device && string.Equals(device.Id, deviceId, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedIndex = i;
                return true;
            }
        }

        return false;
    }

    private static bool TrySelectByName(ComboBox box, string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            return false;
        }

        for (var i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is AudioDeviceInfo device && string.Equals(device.Name, deviceName, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedIndex = i;
                return true;
            }
        }

        return false;
    }

    private static bool TrySelectByIndex(ComboBox box, int deviceIndex)
    {
        for (var i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is AudioDeviceInfo device && device.Index == deviceIndex)
            {
                box.SelectedIndex = i;
                return true;
            }
        }

        return false;
    }

    private static string? SelectedDeviceId(ComboBox box)
    {
        return box.SelectedItem is AudioDeviceInfo device ? device.Id : null;
    }

    private static bool DistinctDeviceIds(params string?[] ids)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            if (!seen.Add(id))
            {
                return false;
            }
        }

        return seen.Count >= 3;
    }

    private void UpdateThirdTargetState()
    {
        var enabled = thirdTargetEnabledBox.Checked;
        thirdTargetBox.Enabled = enabled && engine is null;
        thirdGainBox.Enabled = enabled;
        thirdDelayBox.Enabled = enabled;
        thirdMeter.Enabled = enabled;
        if (!enabled)
        {
            thirdMeter.Level = 0;
        }
    }

    private bool StartMirror(bool showErrors = true)
    {
        if (showErrors)
        {
            desiredMirroring = true;
        }

        try
        {
            StopMirror(userRequested: false);
            var source = SelectedDevice(sourceBox);
            var firstTarget = SelectedDevice(firstTargetBox);
            var secondTarget = SelectedDevice(secondTargetBox);
            var thirdTarget = thirdTargetEnabledBox.Checked ? SelectedDevice(thirdTargetBox) : null;
            EnsureActive(source, AppText.T("Source"));
            EnsureActive(firstTarget, AppText.T("Target1"));
            EnsureActive(secondTarget, AppText.T("Target2"));
            if (thirdTarget is not null)
            {
                EnsureActive(thirdTarget, AppText.T("Target3"));
            }
            EnsureTargetAudible(firstTarget);
            EnsureTargetAudible(secondTarget);
            if (thirdTarget is not null)
            {
                EnsureTargetAudible(thirdTarget);
            }
            settings = ReadSettingsFromControls();
            engine = new WasapiMirrorEngine(
                source,
                firstTarget,
                secondTarget,
                thirdTarget,
                (double)firstGainBox.Value,
                (double)secondGainBox.Value,
                (double)thirdGainBox.Value,
                (double)firstDelayBox.Value,
                (double)secondDelayBox.Value,
                (double)thirdDelayBox.Value,
                splitLeftRightBox.Checked);

            startButton.Enabled = false;
            stopButton.Enabled = true;
            statsTimer.Start();
            meterTimer.Start();
            watchdogTimer.Start();
            UpdateFormatWarning();
            UpdateStatus();
            UpdateCommandState();
            desiredMirroring = true;
            return true;
        }
        catch (Exception ex)
        {
            StopMirror(userRequested: false);
            if (showErrors)
            {
                desiredMirroring = false;
                MessageBox.Show(this, ex.Message, AppText.T("StartFailed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            else
            {
                statusLabel.Text = ex.Message;
            }

            return false;
        }
    }

    private void StopMirror(bool userRequested = true)
    {
        syncTestCancellation?.Cancel();
        if (userRequested)
        {
            desiredMirroring = false;
            restartAfterDeviceRefresh = false;
            deviceRefreshTimer.Stop();
        }

        statsTimer.Stop();
        meterTimer.Stop();
        watchdogTimer.Stop();
        engine?.Dispose();
        engine = null;
        UpdateMeters();
        startButton.Enabled = true;
        stopButton.Enabled = false;
        UpdateStatus();
        UpdateCommandState();
    }

    private void PushLiveSettings()
    {
        engine?.UpdateSettings(
            (double)firstGainBox.Value,
            (double)secondGainBox.Value,
            (double)thirdGainBox.Value,
            (double)firstDelayBox.Value,
            (double)secondDelayBox.Value,
            (double)thirdDelayBox.Value,
            splitLeftRightBox.Checked);
    }

    private void SaveSettingsFromControls()
    {
        var snapshot = ReadSettingsFromControls();
        settings = snapshot;
        SettingsStore.Save(snapshot);
        statusLabel.Text = AppText.F("Saved", SettingsStore.SettingsPath);
    }

    private AppSettings ReadSettingsFromControls()
    {
        return new AppSettings
        {
            SourceIndex = SelectedDevice(sourceBox).Index,
            FirstTargetIndex = SelectedDevice(firstTargetBox).Index,
            SecondTargetIndex = SelectedDevice(secondTargetBox).Index,
            ThirdTargetIndex = SelectedDevice(thirdTargetBox).Index,
            SourceDeviceId = SelectedDevice(sourceBox).Id,
            FirstTargetDeviceId = SelectedDevice(firstTargetBox).Id,
            SecondTargetDeviceId = SelectedDevice(secondTargetBox).Id,
            ThirdTargetDeviceId = SelectedDevice(thirdTargetBox).Id,
            SourceDeviceName = SelectedDevice(sourceBox).Name,
            FirstTargetDeviceName = SelectedDevice(firstTargetBox).Name,
            SecondTargetDeviceName = SelectedDevice(secondTargetBox).Name,
            ThirdTargetDeviceName = SelectedDevice(thirdTargetBox).Name,
            FirstGain = (double)firstGainBox.Value,
            SecondGain = (double)secondGainBox.Value,
            ThirdGain = (double)thirdGainBox.Value,
            FirstDelayMs = firstDelayBox.Value,
            SecondDelayMs = secondDelayBox.Value,
            ThirdDelayMs = thirdDelayBox.Value,
            ThirdTargetEnabled = thirdTargetEnabledBox.Checked,
            SplitLeftRight = splitLeftRightBox.Checked,
            AutoRestart = autoRestartBox.Checked,
            LanguageCode = settings.LanguageCode,
            OnboardingCompleted = settings.OnboardingCompleted,
            TrayHintShown = settings.TrayHintShown
        };
    }

    private AudioDeviceInfo SelectedDevice(ComboBox box)
    {
        if (box.SelectedItem is AudioDeviceInfo device)
        {
            return device;
        }

        throw new InvalidOperationException(AppText.T("SelectAllDevices"));
    }

    private static void EnsureActive(AudioDeviceInfo device, string role)
    {
        if (!device.IsActive)
        {
            throw new InvalidOperationException(AppText.F("EnsureActive", role, device.Name));
        }
    }

    private static void EnsureTargetAudible(AudioDeviceInfo device)
    {
        var volume = CoreAudio.GetEndpointVolumeInfo(device.Device);
        if (volume.IsSilent)
        {
            CoreAudio.SetEndpointVolume(device.Device, muted: false, volume: 1.0f);
        }
    }

    private void UpdateStatus()
    {
        var snapshot = engine?.Sync;
        syncChart.Observe(engine, snapshot);
        UpdateSyncTestButton();
        if (engine is null)
        {
            statusTitleLabel.ForeColor = FluentTheme.Current.Text;
            statusLabel.Text = AppText.T("StatusStopped");
            statusLabel.ForeColor = FluentTheme.Current.SecondaryText;
            UpdateMeters();
            return;
        }

        var error = engine.LastError is null ? "" : $"{Environment.NewLine}{AppText.F("ErrorLine", engine.LastError.Message)}";
        var thirdStats = engine.ThirdTargetName is null
            ? ""
            : $", T3 written {engine.ThirdWrittenFrames}, dropped {engine.ThirdDroppedFrames}";
        var hasDroppedFrames = engine.FirstDroppedFrames > 0 ||
            engine.SecondDroppedFrames > 0 ||
            engine.ThirdDroppedFrames > 0;
        var noSourceAudio = snapshot?.SourceActive != true;
        var summary = noSourceAudio
            ? AppText.T("StatusNoSourceAudio")
            : hasDroppedFrames
                ? AppText.T("StatusDroppingFrames")
                : AppText.T("StatusRunningNormally");
        var statusKind = engine.LastError is not null
            ? StatusKind.Error
            : noSourceAudio || hasDroppedFrames
                ? StatusKind.Warning
                : StatusKind.Success;
        var colors = FluentTheme.Current;
        statusTitleLabel.ForeColor = FluentTheme.StatusColor(statusKind, colors);
        statusLabel.ForeColor = colors.SecondaryText;
        statusLabel.Text =
            summary + Environment.NewLine +
            AppText.F("RunningTargetsLine", engine.SourceName, engine.TargetNames) + Environment.NewLine +
            AppText.F("FormatLine", engine.Format.SampleRate, engine.Format.Channels, engine.Format.Bits, splitLeftRightBox.Checked ? AppText.T("ModeSplit") : AppText.T("ModeStereo")) + Environment.NewLine +
            AppText.F("PacketsLine", engine.Packets, engine.CapturedFrames, engine.FirstWrittenFrames, engine.FirstDroppedFrames, engine.SecondWrittenFrames, engine.SecondDroppedFrames) +
            thirdStats + Environment.NewLine +
            SyncStatus(engine, snapshot) +
            error +
            (noSourceAudio ? $"{Environment.NewLine}{AppText.T("NoAudioReachingSource")}" : "");
        UpdateMeters();
    }

    private void UpdateSyncTestButton()
    {
        syncTestButton.Text = AppText.T(syncTestCancellation is null ? "SyncTestPlay" : "SyncTestStop");
        syncTestButton.Enabled = syncTestCancellation is not null ||
            (engine is { LastError: null } && splitLeftRightBox.Checked);
    }

    private async Task ToggleSyncTestAsync()
    {
        if (syncTestCancellation is { } playing)
        {
            playing.Cancel();
            return;
        }

        if (engine is not { LastError: null } || !splitLeftRightBox.Checked)
        {
            return;
        }

        using var cancellation = new CancellationTokenSource();
        syncTestCancellation = cancellation;
        UpdateSyncTestButton();
        try
        {
            await TestTonePlayer.PlaySyncTestAsync(SelectedDevice(sourceBox), cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, AppText.T("SyncTestPlay"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            syncTestCancellation = null;
            if (!IsDisposed)
            {
                UpdateSyncTestButton();
            }
        }
    }

    private sealed class StatusLabel : Control
    {
        public StatusLabel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque |
                ControlStyles.ResizeRedraw, true);
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            var textBounds = Rectangle.FromLTRB(Padding.Left, Padding.Top,
                ClientSize.Width - Padding.Right, ClientSize.Height - Padding.Bottom);
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, ForeColor,
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);
        }
    }

    private static string SyncStatus(WasapiMirrorEngine engine, WasapiMirrorEngine.SyncSnapshot? sync)
    {
        if (sync is null)
        {
            return AppText.T("AutoSyncAcquiring");
        }

        string state;
        if (!sync.SourceActive)
        {
            state = AppText.T("AutoSyncIdle");
        }
        else if (sync.EstimatedTiming)
        {
            state = AppText.T("AutoSyncEstimated");
        }
        else if (!sync.SourceClockReliable || !sync.OutputClocksReliable)
        {
            state = AppText.T("AutoSyncAcquiring");
        }
        else if (sync.PairOffsetMs is not { } pair ||
            sync.FirstErrorMs is not { } first || sync.SecondErrorMs is not { } second ||
            Math.Abs(pair) > 3 || Math.Abs(first) > 3 || Math.Abs(second) > 3)
        {
            state = AppText.T("AutoSyncAligning");
        }
        else
        {
            state = AppText.T("AutoSyncTracking");
        }

        static string Number(double? value) => value?.ToString("+0.0;-0.0;0.0") ?? "—";
        return state + Environment.NewLine +
            AppText.F("AutoSyncPhase", Number(sync.PairOffsetMs), Number(sync.FirstErrorMs),
                Number(sync.SecondErrorMs), Number(sync.FirstPpm), Number(sync.SecondPpm)) +
            Environment.NewLine +
            AppText.F("AutoSyncHealth", sync.CaptureGaps, sync.DiscontinuityFlags, sync.BadTimestamps,
                sync.Underruns,
                engine.FirstJackLatency?.ToString() ?? "—", engine.SecondJackLatency?.ToString() ?? "—");
    }

    private void UpdateMeters()
    {
        if (engine is null)
        {
            sourceMeter.Level = 0;
            firstMeter.Level = 0;
            secondMeter.Level = 0;
            thirdMeter.Level = 0;
            return;
        }

        sourceMeter.Level = engine.SourceLevel;
        firstMeter.Level = engine.FirstLevel;
        secondMeter.Level = engine.SecondLevel;
        thirdMeter.Level = engine.ThirdLevel;
    }

    private void RegisterStartup()
    {
        try
        {
            SaveSettingsFromControls();
            var appPath = Application.ExecutablePath;
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true)
                ?? Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            key.SetValue("AudioMirror", $"\"{appPath}\" --start");
            statusLabel.Text = AppText.T("AutostartRegistered");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, AppText.T("AutostartFailed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void UpdateCommandState()
    {
        var running = engine is not null;
        var waiting = desiredMirroring && !running && deviceRefreshTimer.Enabled;
        startButton.Enabled = !running && !waiting;
        stopButton.Enabled = running || waiting;
        menuStartItem.Enabled = !running && !waiting;
        menuStopItem.Enabled = running || waiting;
        trayStartItem.Enabled = !running && !waiting;
        trayStopItem.Enabled = running || waiting;
        thirdTargetBox.Enabled = thirdTargetEnabledBox.Checked && !running;
        thirdTargetEnabledBox.Enabled = !running;
        notifyIcon.Text = running
            ? AppText.T("NotifyRunning")
            : waiting
                ? AppText.T("NotifyWaiting")
                : AppText.T("NotifyStopped");
    }

    private void WatchdogTick()
    {
        if (engine is null || !autoRestartBox.Checked || restarting)
        {
            return;
        }

        if (engine.LastError is not null)
        {
            RestartMirror("StreamError");
            return;
        }

        if (engine.IsStalled)
        {
            RestartMirror("StreamStalled");
        }
    }

    private void SystemEventsPowerModeChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.Suspend)
        {
            if (engine is not null || desiredMirroring)
            {
                desiredMirroring = true;
                restartAfterDeviceRefresh = true;
                StopMirror(userRequested: false);
                statusLabel.Text = AppText.T("PausedSleep");
            }

            return;
        }

        if (e.Mode == Microsoft.Win32.PowerModes.Resume)
        {
            ScheduleDeviceRefresh("SystemResume", restartAfterDeviceRefresh || engine is not null || desiredMirroring);
        }
    }

    private void SystemEventsDisplaySettingsChanged(object? sender, EventArgs e)
    {
        ScheduleDeviceRefresh("DisplayChange", engine is not null || desiredMirroring);
    }

    private void SystemEventsUserPreferenceChanged(object? sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category is Microsoft.Win32.UserPreferenceCategory.General or Microsoft.Win32.UserPreferenceCategory.Color)
        {
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke((Action)ApplyVisualTheme);
            }

            UpdateFormatWarning();
            UpdateStatus();
        }
    }

    private void ScheduleDeviceRefresh(string reasonKey, bool restartWhenReady)
    {
        deviceRefreshReasonKey = reasonKey;
        pendingDeviceRefreshTicks = DeviceRefreshRetryTicks;
        restartAfterDeviceRefresh |= restartWhenReady || desiredMirroring;
        deviceRefreshTimer.Stop();
        deviceRefreshTimer.Start();

        if (restartWhenReady || desiredMirroring)
        {
            statusLabel.Text = AppText.T("StatusWaitingDevices") + Environment.NewLine +
                AppText.F("WaitingDevices", AppText.T(reasonKey));
        }

        UpdateCommandState();
    }

    private void DeviceRefreshTick()
    {
        if (pendingDeviceRefreshTicks <= 0)
        {
            if (desiredMirroring && engine is null)
            {
                pendingDeviceRefreshTicks = DeviceRefreshRetryTicks;
                restartAfterDeviceRefresh = true;
                statusLabel.Text = WaitingSelectedStatus();
                return;
            }

            deviceRefreshTimer.Stop();
            restartAfterDeviceRefresh = false;
            UpdateCommandState();
            return;
        }

        pendingDeviceRefreshTicks--;
        try
        {
            RefreshDevices(preserveCurrentSelection: !restartAfterDeviceRefresh, updateStatus: false);

            if (!restartAfterDeviceRefresh)
            {
                statusLabel.Text = AppText.F("DevicesRefreshedAfter", AppText.T(deviceRefreshReasonKey), devices.Count);
                return;
            }

            if (!SelectedDevicesReady())
            {
                statusLabel.Text = WaitingSelectedStatus();
                return;
            }

            if (engine is not null)
            {
                StopMirror(userRequested: false);
            }

            if (!StartMirror(showErrors: false))
            {
                statusLabel.Text = WaitingSelectedStatus();
                return;
            }

            restartAfterDeviceRefresh = false;
            deviceRefreshTimer.Stop();
            statusLabel.Text = AppText.F("RestartedAfter", AppText.T(deviceRefreshReasonKey));
            UpdateCommandState();
        }
        catch (Exception ex)
        {
            statusLabel.Text = AppText.F("DeviceRefreshFailed", AppText.T(deviceRefreshReasonKey), ex.Message);
        }
    }

    private string WaitingSelectedStatus()
    {
        return AppText.T("StatusWaitingDevices") + Environment.NewLine +
            AppText.F("WaitingSelectedAfter", AppText.T(deviceRefreshReasonKey), devices.Count);
    }

    private bool SelectedDevicesReady()
    {
        if (sourceBox.SelectedItem is not AudioDeviceInfo source ||
            firstTargetBox.SelectedItem is not AudioDeviceInfo firstTarget ||
            secondTargetBox.SelectedItem is not AudioDeviceInfo secondTarget ||
            thirdTargetEnabledBox.Checked && thirdTargetBox.SelectedItem is not AudioDeviceInfo)
        {
            return false;
        }

        var thirdTarget = thirdTargetEnabledBox.Checked ? (AudioDeviceInfo?)thirdTargetBox.SelectedItem : null;
        return source.IsActive &&
            firstTarget.IsActive &&
            secondTarget.IsActive &&
            (thirdTarget?.IsActive ?? true) &&
            DistinctDeviceIds(source.Id, firstTarget.Id, secondTarget.Id, thirdTarget?.Id);
    }

    private async void RestartMirror(string reasonKey)
    {
        if (restarting)
        {
            return;
        }

        restarting = true;
        syncTestCancellation?.Cancel();
        desiredMirroring = true;
        statusLabel.Text = AppText.F("Restarting", AppText.T(reasonKey));
        try
        {
            statsTimer.Stop();
            meterTimer.Stop();
            watchdogTimer.Stop();
            engine?.Dispose();
            engine = null;
            UpdateMeters();
            await Task.Delay(1200);

            RefreshDevices();
            if (StartMirror(showErrors: false))
            {
                statusLabel.Text = AppText.F("Restarted", AppText.T(reasonKey));
            }
            else
            {
                ScheduleDeviceRefresh(reasonKey, restartWhenReady: true);
            }
        }
        catch (Exception ex)
        {
            statusLabel.Text = AppText.F("AutoRestartFailed", ex.Message);
            startButton.Enabled = true;
            stopButton.Enabled = false;
            UpdateCommandState();
        }
        finally
        {
            restarting = false;
        }
    }

    private void UpdateFormatWarning()
    {
        try
        {
            if (sourceBox.SelectedItem is not AudioDeviceInfo source ||
                firstTargetBox.SelectedItem is not AudioDeviceInfo firstTarget ||
                secondTargetBox.SelectedItem is not AudioDeviceInfo secondTarget ||
                thirdTargetEnabledBox.Checked && thirdTargetBox.SelectedItem is not AudioDeviceInfo)
            {
                formatLabel.Text = AppText.T("SelectDevices");
                formatLabel.BackColor = Color.Transparent;
                formatLabel.ForeColor = FluentTheme.StatusColor(StatusKind.Info, FluentTheme.Current);
                return;
            }

            var thirdTarget = thirdTargetEnabledBox.Checked ? (AudioDeviceInfo?)thirdTargetBox.SelectedItem : null;
            if (!source.IsActive || !firstTarget.IsActive || !secondTarget.IsActive || thirdTarget is { IsActive: false })
            {
                SetFormatMeter(sourceMeter, source.IsActive, AppText.F("FormatTooltip", AppText.T("Source"), DeviceStateText(source)));
                SetFormatMeter(firstMeter, firstTarget.IsActive, AppText.F("FormatTooltip", AppText.T("Target1"), DeviceStateText(firstTarget)));
                SetFormatMeter(secondMeter, secondTarget.IsActive, AppText.F("FormatTooltip", AppText.T("Target2"), DeviceStateText(secondTarget)));
                SetFormatMeter(thirdMeter, thirdTarget?.IsActive ?? true, AppText.F("FormatTooltip", AppText.T("Target3"), thirdTarget is null ? AppText.T("Stopped") : DeviceStateText(thirdTarget)));
                formatLabel.Text = AppText.T("NotActiveSelected");
                formatLabel.BackColor = Color.Transparent;
                formatLabel.ForeColor = FluentTheme.StatusColor(StatusKind.Warning, FluentTheme.Current);
                return;
            }

            var sourceFormat = CoreAudio.GetMixFormat(source.Device);
            var firstFormat = CoreAudio.GetMixFormat(firstTarget.Device);
            var secondFormat = CoreAudio.GetMixFormat(secondTarget.Device);
            var thirdFormat = thirdTarget is null ? null : CoreAudio.GetMixFormat(thirdTarget.Device);
            var volumeWarnings = GetVolumeWarnings(source, firstTarget, secondTarget, thirdTarget);
            var targetsMatch = firstFormat.Matches(secondFormat) && (thirdFormat is null || firstFormat.Matches(thirdFormat));
            var allMatch = sourceFormat.Matches(firstFormat) && sourceFormat.Matches(secondFormat) && (thirdFormat is null || sourceFormat.Matches(thirdFormat));
            var sourceMatchesTargets = sourceFormat.Matches(firstFormat) || sourceFormat.Matches(secondFormat) || (thirdFormat is not null && sourceFormat.Matches(thirdFormat));

            SetFormatMeter(sourceMeter, (sourceMatchesTargets || allMatch) && !volumeWarnings.SourceSilent, AppText.F("FormatTooltip", AppText.T("Source"), sourceFormat.DisplayName), volumeWarnings.Source);
            SetFormatMeter(firstMeter, firstFormat.Matches(sourceFormat) && targetsMatch && !volumeWarnings.FirstSilent, AppText.F("FormatTooltip", AppText.T("Target1"), firstFormat.DisplayName), volumeWarnings.First);
            SetFormatMeter(secondMeter, secondFormat.Matches(sourceFormat) && targetsMatch && !volumeWarnings.SecondSilent, AppText.F("FormatTooltip", AppText.T("Target2"), secondFormat.DisplayName), volumeWarnings.Second);
            SetFormatMeter(thirdMeter, thirdFormat is null || thirdFormat.Matches(sourceFormat) && targetsMatch && !volumeWarnings.ThirdSilent, AppText.F("FormatTooltip", AppText.T("Target3"), thirdFormat?.DisplayName ?? AppText.T("Stopped")), volumeWarnings.Third);

            formatLabel.Text =
                (volumeWarnings.Text is not null
                    ? AppText.F("EndpointVolumeWarning", volumeWarnings.Text)
                    : allMatch
                    ? AppText.F("FormatMatch", sourceFormat.DisplayName)
                    : targetsMatch
                        ? AppText.F("TargetsMatch", firstFormat.DisplayName, sourceFormat.DisplayName)
                        : AppText.F("TargetFormatsDiffer", firstFormat.DisplayName, secondFormat.DisplayName));

            formatLabel.BackColor = Color.Transparent;
            formatLabel.ForeColor = FluentTheme.StatusColor(
                volumeWarnings.Text is null && (allMatch || targetsMatch) ? StatusKind.Success : StatusKind.Warning,
                FluentTheme.Current);
        }
        catch (Exception ex)
        {
            SetFormatMeter(sourceMeter, false, AppText.T("CouldNotReadFormatShort"));
            SetFormatMeter(firstMeter, false, AppText.T("CouldNotReadFormatShort"));
            SetFormatMeter(secondMeter, false, AppText.T("CouldNotReadFormatShort"));
            SetFormatMeter(thirdMeter, false, AppText.T("CouldNotReadFormatShort"));
            formatLabel.Text = AppText.F("CouldNotReadFormat", ex.Message);
            formatLabel.BackColor = Color.Transparent;
            formatLabel.ForeColor = FluentTheme.StatusColor(StatusKind.Error, FluentTheme.Current);
        }
    }

    private static void SetFormatMeter(LevelMeter meter, bool ok, string tooltipText, string? volumeWarning = null)
    {
        meter.StatusColor = ok
            ? FluentTheme.Current.Success
            : FluentTheme.Current.Warning;
        var warning = string.IsNullOrWhiteSpace(volumeWarning) ? "" : $" {volumeWarning}.";
        ToolTipProvider.SetToolTip(meter, $"{tooltipText}.{warning} {AppText.T("OpenSoundTooltip")}");
    }

    private (string? Text, string? Source, string? First, string? Second, string? Third, bool SourceSilent, bool FirstSilent, bool SecondSilent, bool ThirdSilent) GetVolumeWarnings(
        AudioDeviceInfo source,
        AudioDeviceInfo firstTarget,
        AudioDeviceInfo secondTarget,
        AudioDeviceInfo? thirdTarget)
    {
        var sourceWarning = GetVolumeWarning(AppText.T("Source"), source);
        var firstWarning = GetVolumeWarning(AppText.T("Target1"), firstTarget);
        var secondWarning = GetVolumeWarning(AppText.T("Target2"), secondTarget);
        (string? Text, bool Silent)? thirdWarning = thirdTarget is null ? null : GetVolumeWarning(AppText.T("Target3"), thirdTarget);
        var text = new[] { sourceWarning.Text, firstWarning.Text, secondWarning.Text, thirdWarning?.Text }
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        return (
            text,
            sourceWarning.Text,
            firstWarning.Text,
            secondWarning.Text,
            thirdWarning?.Text,
            sourceWarning.Silent,
            firstWarning.Silent,
            secondWarning.Silent,
            thirdWarning?.Silent ?? false);
    }

    private static (string? Text, bool Silent) GetVolumeWarning(string role, AudioDeviceInfo device)
    {
        var volume = CoreAudio.GetEndpointVolumeInfo(device.Device);
        if (volume.Muted)
        {
            return (AppText.F("EndpointMuted", role), true);
        }

        if (volume.Volume <= 0.001f)
        {
            return (AppText.F("EndpointVolumeZero", role), true);
        }

        if (volume.Volume < 0.05f)
        {
            return (AppText.F("EndpointVolumeLow", role, (int)Math.Round(volume.Volume * 100)), false);
        }

        return (null, false);
    }

    private static string DeviceStateText(AudioDeviceInfo device)
    {
        if (device.IsActive)
        {
            return AppText.F("DeviceActive", device.Name);
        }

        if ((device.State & CoreAudio.DeviceStateUnplugged) != 0)
        {
            return AppText.F("DeviceUnplugged", device.Name);
        }

        if ((device.State & CoreAudio.DeviceStateNotPresent) != 0)
        {
            return AppText.F("DeviceNotPresent", device.Name);
        }

        return AppText.F("DeviceNotActive", device.Name);
    }

    private void SyncAppSettings()
    {
        firstGainBox.Value = Math.Min(firstGainBox.Value, 1.0M);
        secondGainBox.Value = Math.Min(secondGainBox.Value, 1.0M);
        PushLiveSettings();
        UpdateFormatWarning();
        statusLabel.Text = AppText.T("SyncApplied");
    }

    private void FixSelectedDeviceVolumes()
    {
        try
        {
            if (sourceBox.SelectedItem is AudioDeviceInfo source)
            {
                CoreAudio.SetEndpointVolume(source.Device, muted: false, volume: 1.0f);
            }

            if (firstTargetBox.SelectedItem is AudioDeviceInfo firstTarget)
            {
                CoreAudio.SetEndpointVolume(firstTarget.Device, muted: false, volume: 1.0f);
            }

            if (secondTargetBox.SelectedItem is AudioDeviceInfo secondTarget)
            {
                CoreAudio.SetEndpointVolume(secondTarget.Device, muted: false, volume: 1.0f);
            }

            if (thirdTargetEnabledBox.Checked && thirdTargetBox.SelectedItem is AudioDeviceInfo thirdTarget)
            {
                CoreAudio.SetEndpointVolume(thirdTarget.Device, muted: false, volume: 1.0f);
            }

            UpdateFormatWarning();
            statusLabel.Text = AppText.T("FixVolumeApplied");
        }
        catch (Exception ex)
        {
            statusLabel.Text = AppText.F("FixVolumeFailed", ex.Message);
        }
    }

    internal static void OpenSoundSettings()
    {
        Process.Start(new ProcessStartInfo("ms-settings:sound")
        {
            UseShellExecute = true
        });
    }

    private void OpenTestWindow()
    {
        try
        {
            using var form = new TestForm(
                SelectedDevice(firstTargetBox),
                SelectedDevice(secondTargetBox),
                thirdTargetEnabledBox.Checked ? SelectedDevice(thirdTargetBox) : null);
            if (Visible)
            {
                form.ShowDialog(this);
            }
            else
            {
                form.ShowDialog();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, AppText.T("TestFailed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ShowHelp()
    {
        using var form = new InfoForm(
            AppText.T("HelpTitle"),
            AppText.T("HelpHeading"),
            AppText.T("HelpBody"));
        if (Visible)
        {
            form.ShowDialog(this);
        }
        else
        {
            form.ShowDialog();
        }
    }

    private void ShowAbout()
    {
        using var form = new InfoForm(
            AppText.T("AboutTitle"),
            $"{AppText.T("AboutHeading")} {AppVersion.Display}",
            $"{AppText.T("Version")}: {AppVersion.Display}{Environment.NewLine}{Environment.NewLine}{AppText.T("AboutBody")}");
        if (Visible)
        {
            form.ShowDialog(this);
        }
        else
        {
            form.ShowDialog();
        }
    }

    private void ShowSetupWizard(bool markCompleted)
    {
        using var form = new SetupWizardForm(
            devices,
            SelectedDeviceId(sourceBox),
            SelectedDeviceId(firstTargetBox),
            SelectedDeviceId(secondTargetBox),
            SelectedDeviceId(thirdTargetBox),
            thirdTargetEnabledBox.Checked);
        var result = Visible ? form.ShowDialog(this) : form.ShowDialog();
        if (result != DialogResult.OK)
        {
            if (markCompleted)
            {
                settings.OnboardingCompleted = true;
                SettingsStore.Save(settings);
            }

            return;
        }

        ApplyWizardSelection(form);
        settings = ReadSettingsFromControls();
        settings.OnboardingCompleted = true;
        SettingsStore.Save(settings);
        statusLabel.Text = AppText.T("WizardApplied");
        if (form.StartAfterClose)
        {
            StartMirror();
        }
    }

    private void ApplyWizardSelection(SetupWizardForm form)
    {
        SelectDevice(sourceBox, form.SourceDeviceId, null, null, 0);
        SelectDevice(firstTargetBox, form.FirstTargetDeviceId, null, null, 0);
        SelectDevice(secondTargetBox, form.SecondTargetDeviceId, null, null, 0);
        thirdTargetEnabledBox.Checked = form.ThirdTargetEnabled;
        if (form.ThirdTargetEnabled)
        {
            SelectDevice(thirdTargetBox, form.ThirdTargetDeviceId, null, null, 0);
        }

        UpdateThirdTargetState();
        UpdateFormatWarning();
    }

    private void HideToTray()
    {
        Hide();
        ShowInTaskbar = false;
        notifyIcon.Visible = true;
        if (!settings.TrayHintShown)
        {
            settings.TrayHintShown = true;
            SettingsStore.Save(settings);
            notifyIcon.ShowBalloonTip(
                3500,
                AppText.T("TrayHintTitle"),
                AppText.T("TrayHintBody"),
                ToolTipIcon.Info);
        }
    }

    private void ShowMainWindow()
    {
        ShowInTaskbar = true;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void ExitApplication()
    {
        allowExit = true;
        Close();
    }

    private static readonly ToolTip ToolTipProvider = new();
}
