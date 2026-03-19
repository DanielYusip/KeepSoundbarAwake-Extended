#if WINDOWS
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
#endif

internal static class WindowsTrayHost
{
#if WINDOWS
    private static Mutex? _singleInstanceMutex;

    public static bool IsSupported => true;

    public static int Run(AppOptions options)
    {
        _singleInstanceMutex = new Mutex(true, @"Local\KeepSoundbarAwake.Tray", out bool createdNew);

        if (!createdNew)
        {
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            return 0;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new KeepAwakeTrayApplicationContext(options.ForBackgroundRun()));

        _singleInstanceMutex.Dispose();
        _singleInstanceMutex = null;
        return 0;
    }

    private sealed class KeepAwakeTrayApplicationContext : ApplicationContext
    {
        private readonly SynchronizationContext _uiContext;
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _titleItem;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _settingsItem;
        private readonly ToolStripMenuItem _playToneItem;
        private readonly ToolStripMenuItem _playTestToneItem;
        private readonly ToolStripMenuItem _retryStartItem;
        private readonly ToolStripMenuItem _startupItem;

        private AppOptions _currentOptions;
        private KeepAwakeService _service;

        public KeepAwakeTrayApplicationContext(AppOptions options)
        {
            _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            _currentOptions = options.ApplySavedSettings(AppSettingsStore.Load()).ForBackgroundRun();
            AppSettingsStore.SaveIfMissing(_currentOptions.ToSavedSettings());
            _service = CreateService(_currentOptions);

            _menu = new ContextMenuStrip();
            _titleItem = new ToolStripMenuItem(AppInfo.AppName) { Enabled = false };
            _statusItem = new ToolStripMenuItem("Starting...") { Enabled = false };
            _settingsItem = new ToolStripMenuItem("Settings...", null, (_, _) => OpenSettings());
            _playToneItem = new ToolStripMenuItem("Play Keep-Awake Tone Now", null, (_, _) => PlayNow(useTestTone: false));
            _playTestToneItem = new ToolStripMenuItem("Play Test Tone Now", null, (_, _) => PlayNow(useTestTone: true));
            _retryStartItem = new ToolStripMenuItem("Retry Start", null, (_, _) => TryStartService(showBalloonOnSuccess: true));
            _startupItem = new ToolStripMenuItem("Start With Windows", null, ToggleStartup)
            {
                CheckOnClick = true
            };

            _menu.Items.Add(_titleItem);
            _menu.Items.Add(_statusItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_settingsItem);
            _menu.Items.Add(_playToneItem);
            _menu.Items.Add(_playTestToneItem);
            _menu.Items.Add(_retryStartItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_startupItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitThread()));

            _notifyIcon = new NotifyIcon
            {
                ContextMenuStrip = _menu,
                Icon = SystemIcons.Information,
                Text = BuildNotifyIconText("Starting..."),
                Visible = true
            };

            _notifyIcon.DoubleClick += (_, _) => OpenSettings();

            RefreshStartupState();
            TryStartService(showBalloonOnSuccess: false);
        }

        protected override void ExitThreadCore()
        {
            _service.StatusChanged -= HandleServiceStatusChanged;
            _service.ErrorOccurred -= HandleServiceErrorOccurred;
            _service.Dispose();
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _menu.Dispose();
            base.ExitThreadCore();
        }

        private KeepAwakeService CreateService(AppOptions options)
        {
            KeepAwakeService service = new(options);
            service.StatusChanged += HandleServiceStatusChanged;
            service.ErrorOccurred += HandleServiceErrorOccurred;
            return service;
        }

        private void ReplaceService(AppOptions options)
        {
            _service.StatusChanged -= HandleServiceStatusChanged;
            _service.ErrorOccurred -= HandleServiceErrorOccurred;
            _service.Dispose();

            _currentOptions = options.ForBackgroundRun();
            _service = CreateService(_currentOptions);
        }

        private void HandleServiceStatusChanged(object? sender, EventArgs e)
        {
            RunOnUiThread(UpdateUiState);
        }

        private void HandleServiceErrorOccurred(object? sender, string message)
        {
            RunOnUiThread(() => HandleError(message));
        }

        private void RunOnUiThread(Action action)
        {
            if (SynchronizationContext.Current == _uiContext)
            {
                action();
                return;
            }

            _uiContext.Post(_ => action(), null);
        }

        private void TryStartService(bool showBalloonOnSuccess)
        {
            if (_service.IsStarted)
            {
                UpdateUiState();
                return;
            }

            if (_service.TryStart(out string? error))
            {
                UpdateUiState();

                if (showBalloonOnSuccess)
                {
                    ShowBalloonTip("KeepSoundbarAwake", $"Running on {_service.PlaybackDevice.Name} every {_service.PeriodMinutes} minutes.");
                }

                return;
            }

            HandleError(error ?? "Unable to start KeepSoundbarAwake.");
        }

        private void PlayNow(bool useTestTone)
        {
            if (_service.TryPlayNow(useTestTone, out string? error))
            {
                string toneLabel = useTestTone ? "Played the audible test tone." : "Played the keep-awake tone.";
                ShowBalloonTip("KeepSoundbarAwake", toneLabel);
                UpdateUiState();
                return;
            }

            HandleError(error ?? "Unable to play tone.");
        }

        private void ToggleStartup(object? sender, EventArgs e)
        {
            try
            {
                AppSettingsStore.Save(_currentOptions.ToSavedSettings());

                StartupRegistrationStatus status = _startupItem.Checked
                    ? StartupManager.Enable(StartupManager.BuildLaunchCommand(new[] { "--background" }))
                    : StartupManager.Disable();

                _startupItem.Checked = status.IsEnabled;

                string message = status.IsEnabled
                    ? "KeepSoundbarAwake will now start with Windows."
                    : "KeepSoundbarAwake will no longer start with Windows.";

                ShowBalloonTip("KeepSoundbarAwake", message);
            }
            catch (Exception ex)
            {
                _startupItem.Checked = !_startupItem.Checked;
                HandleError($"Unable to update Windows startup: {ex.Message}");
            }
        }

        private void OpenSettings()
        {
            try
            {
                using WindowsSettingsForm form = new(
                    _currentOptions,
                    StartupManager.GetStatus().IsEnabled,
                    KeepAwakeService.GetPlaybackDevices());

                form.PlayTestToneRequested += (_, _) => PlayNow(useTestTone: true);

                if (form.ShowDialog() == DialogResult.OK && form.Result is not null)
                {
                    ApplySettings(form.Result);
                }
            }
            catch (Exception ex)
            {
                HandleError($"Unable to open settings: {ex.Message}");
            }
        }

        private void ApplySettings(WindowsSettingsDialogResult result)
        {
            try
            {
                AppSettingsStore.Save(result.Options.ToSavedSettings());

                if (result.StartWithWindows)
                {
                    StartupManager.Enable(StartupManager.BuildLaunchCommand(new[] { "--background" }));
                }
                else
                {
                    StartupManager.Disable();
                }

                ReplaceService(result.Options);
                RefreshStartupState();
                TryStartService(showBalloonOnSuccess: true);
            }
            catch (Exception ex)
            {
                HandleError($"Unable to save settings: {ex.Message}");
            }
        }

        private void RefreshStartupState()
        {
            try
            {
                StartupRegistrationStatus status = StartupManager.GetStatus();
                _startupItem.Checked = status.IsEnabled;
            }
            catch
            {
                _startupItem.Checked = false;
            }
        }

        private void UpdateUiState()
        {
            if (_service.IsStarted)
            {
                string status = _service.GetDetailedStatus();
                _statusItem.Text = status;
                _playToneItem.Enabled = true;
                _playTestToneItem.Enabled = true;
                _retryStartItem.Visible = false;
                _notifyIcon.Text = BuildNotifyIconText(_service.GetStatusSummary());
                return;
            }

            _statusItem.Text = "Not running";
            _playToneItem.Enabled = false;
            _playTestToneItem.Enabled = false;
            _retryStartItem.Visible = true;
            _notifyIcon.Text = BuildNotifyIconText("Not running");
        }

        private void HandleError(string message)
        {
            _statusItem.Text = $"Error: {message}";
            _playToneItem.Enabled = false;
            _playTestToneItem.Enabled = false;
            _retryStartItem.Visible = true;
            _notifyIcon.Text = BuildNotifyIconText("Error");
            ShowBalloonTip("KeepSoundbarAwake Error", message);
        }

        private void ShowBalloonTip(string title, string text)
        {
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = text;
            _notifyIcon.ShowBalloonTip(4000);
        }

        private static string BuildNotifyIconText(string detail)
        {
            string text = $"{AppInfo.AppName}: {detail}";
            return text.Length <= 63 ? text : text[..63];
        }
    }
#else
    public static bool IsSupported => false;

    public static int Run(AppOptions options)
    {
        return 1;
    }
#endif
}
