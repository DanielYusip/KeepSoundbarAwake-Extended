#if WINDOWS
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
#endif

#if WINDOWS
internal sealed record WindowsSettingsDialogResult(AppOptions Options, bool StartWithWindows);

internal sealed class WindowsSettingsForm : Form
{
    private readonly ComboBox _deviceCombo;
    private readonly NumericUpDown _periodUpDown;
    private readonly CheckBox _startupCheckBox;
    private readonly CheckBox _limitHoursCheckBox;
    private readonly TextBox _betweenTextBox;

    public WindowsSettingsDialogResult? Result { get; private set; }

    public event EventHandler? PlayTestToneRequested;

    public WindowsSettingsForm(AppOptions options, bool startWithWindows, IReadOnlyList<PlaybackDeviceSelection> devices)
    {
        Text = "KeepSoundbarAwake Settings";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(420, 255);

        TableLayoutPanel layout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 6,
            Padding = new Padding(12)
        };

        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        Label deviceLabel = new()
        {
            Text = "output device",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 8, 8, 8)
        };

        _deviceCombo = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Margin = new Padding(0, 4, 0, 4)
        };

        Label periodLabel = new()
        {
            Text = "every x minutes",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 8, 8, 8)
        };

        _periodUpDown = new NumericUpDown
        {
            Dock = DockStyle.Left,
            Minimum = 1,
            Maximum = 1440,
            Value = options.PeriodMinutes,
            Width = 120,
            Margin = new Padding(0, 4, 0, 4)
        };

        _limitHoursCheckBox = new CheckBox
        {
            Text = "only run during these hours",
            AutoSize = true,
            Checked = !string.IsNullOrWhiteSpace(options.BetweenHours),
            Margin = new Padding(0, 8, 0, 4)
        };

        _betweenTextBox = new TextBox
        {
            Dock = DockStyle.Left,
            Width = 180,
            Text = options.BetweenHours ?? string.Empty,
            Margin = new Padding(0, 4, 0, 4)
        };

        Label betweenHintLabel = new()
        {
            Text = "examples: 08:30-17:30 or 22:00-06:00",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(0, 0, 0, 8)
        };

        _startupCheckBox = new CheckBox
        {
            Text = "start with windows",
            AutoSize = true,
            Checked = startWithWindows,
            Margin = new Padding(0, 4, 0, 8)
        };

        FlowLayoutPanel buttonPanel = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Margin = new Padding(0, 8, 0, 0)
        };

        Button saveButton = new()
        {
            Text = "Save",
            AutoSize = true
        };

        Button cancelButton = new()
        {
            Text = "Cancel",
            AutoSize = true,
            DialogResult = DialogResult.Cancel
        };

        Button playTestButton = new()
        {
            Text = "Play Test Tone",
            AutoSize = true
        };

        saveButton.Click += (_, _) => SaveAndClose();
        playTestButton.Click += (_, _) => PlayTestToneRequested?.Invoke(this, EventArgs.Empty);
        _limitHoursCheckBox.CheckedChanged += (_, _) => UpdateBetweenState();

        buttonPanel.Controls.Add(saveButton);
        buttonPanel.Controls.Add(cancelButton);
        buttonPanel.Controls.Add(playTestButton);

        layout.Controls.Add(deviceLabel, 0, 0);
        layout.Controls.Add(_deviceCombo, 1, 0);
        layout.Controls.Add(periodLabel, 0, 1);
        layout.Controls.Add(_periodUpDown, 1, 1);
        layout.Controls.Add(_limitHoursCheckBox, 1, 2);
        layout.Controls.Add(_betweenTextBox, 1, 3);
        layout.Controls.Add(betweenHintLabel, 1, 4);
        layout.Controls.Add(_startupCheckBox, 1, 5);

        Panel rootPanel = new()
        {
            Dock = DockStyle.Fill
        };

        buttonPanel.Dock = DockStyle.Bottom;
        rootPanel.Controls.Add(layout);
        rootPanel.Controls.Add(buttonPanel);
        Controls.Add(rootPanel);

        AcceptButton = saveButton;
        CancelButton = cancelButton;

        PopulateDevices(devices);
        SelectDevice(options.DeviceSelector);
        UpdateBetweenState();
    }

    private void PopulateDevices(IReadOnlyList<PlaybackDeviceSelection> devices)
    {
        _deviceCombo.Items.Clear();
        _deviceCombo.Items.Add(new DeviceComboItem("default", "System default", null));

        foreach (PlaybackDeviceSelection device in devices.Where(device => device.IsEnabled))
        {
            string suffix = device.IsDefault ? " (default)" : string.Empty;
            _deviceCombo.Items.Add(new DeviceComboItem(
                device.DeviceId.ToString(CultureInfo.InvariantCulture),
                $"[{device.DeviceId}] {device.Name}{suffix}",
                device));
        }

        _deviceCombo.SelectedIndex = 0;
    }

    private void SelectDevice(string? selector)
    {
        if (string.IsNullOrWhiteSpace(selector) || string.Equals(selector, "default", StringComparison.OrdinalIgnoreCase))
        {
            _deviceCombo.SelectedIndex = 0;
            return;
        }

        foreach (DeviceComboItem item in _deviceCombo.Items.OfType<DeviceComboItem>())
        {
            if (string.Equals(item.Value, selector, StringComparison.OrdinalIgnoreCase))
            {
                _deviceCombo.SelectedItem = item;
                return;
            }

            if (item.Device is not null &&
                (string.Equals(item.Device.Name, selector, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(item.Device.Driver, selector, StringComparison.OrdinalIgnoreCase) ||
                 item.Device.Name.Contains(selector, StringComparison.OrdinalIgnoreCase) ||
                 (!string.IsNullOrWhiteSpace(item.Device.Driver) &&
                  item.Device.Driver.Contains(selector, StringComparison.OrdinalIgnoreCase))))
            {
                _deviceCombo.SelectedItem = item;
                return;
            }
        }

        _deviceCombo.SelectedIndex = 0;
    }

    private void UpdateBetweenState()
    {
        _betweenTextBox.Enabled = _limitHoursCheckBox.Checked;
    }

    private void SaveAndClose()
    {
        if (_deviceCombo.SelectedItem is not DeviceComboItem selectedDevice)
        {
            MessageBox.Show(this, "pick an output device first", "KeepSoundbarAwake", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string? betweenHours = null;

        if (_limitHoursCheckBox.Checked)
        {
            if (!KeepAwakeService.TryNormalizeWorkingHours(_betweenTextBox.Text, out betweenHours, out string? error))
            {
                MessageBox.Show(this, error, "KeepSoundbarAwake", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }

        Result = new WindowsSettingsDialogResult(
            new AppOptions(
                PeriodMinutes: Decimal.ToInt32(_periodUpDown.Value),
                BetweenHours: betweenHours,
                DeviceSelector: selectedDevice.Value,
                RunInBackground: true),
            _startupCheckBox.Checked);

        DialogResult = DialogResult.OK;
        Close();
    }

    private sealed class DeviceComboItem
    {
        public DeviceComboItem(string value, string text, PlaybackDeviceSelection? device)
        {
            Value = value;
            Text = text;
            Device = device;
        }

        public string Value { get; }

        public string Text { get; }

        public PlaybackDeviceSelection? Device { get; }

        public override string ToString()
        {
            return Text;
        }
    }
}
#endif
