using System.Globalization;

internal sealed record AppOptions(
    bool ShowHelp = false,
    bool Verbose = false,
    bool UseTestTone = false,
    int PeriodMinutes = AppInfo.DefaultIntervalMinutes,
    string? BetweenHours = null,
    string? DeviceSelector = null,
    bool ListDevices = false,
    StartupAction StartupAction = StartupAction.None,
    bool RunInConsole = false,
    bool RunInBackground = false,
    bool PeriodWasSpecified = false,
    bool BetweenWasSpecified = false,
    bool DeviceWasSpecified = false)
{
    public bool RequiresConsoleHost =>
        ShowHelp ||
        ListDevices ||
        StartupAction != StartupAction.None ||
        RunInConsole ||
        Verbose ||
        UseTestTone;

    public AppOptions ForBackgroundRun()
    {
        return this with
        {
            ShowHelp = false,
            ListDevices = false,
            StartupAction = StartupAction.None,
            RunInConsole = false,
            RunInBackground = true
        };
    }

    public AppOptions ForStartupRegistration()
    {
        return this with
        {
            ShowHelp = false,
            Verbose = false,
            UseTestTone = false,
            ListDevices = false,
            StartupAction = StartupAction.None,
            RunInConsole = false,
            RunInBackground = true
        };
    }

    public IReadOnlyList<string> BuildRuntimeArguments()
    {
        List<string> arguments = new();

        if (RunInBackground)
        {
            arguments.Add("--background");
        }

        if (PeriodMinutes != AppInfo.DefaultIntervalMinutes)
        {
            arguments.Add("--period");
            arguments.Add(PeriodMinutes.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(BetweenHours))
        {
            arguments.Add("--between");
            arguments.Add(BetweenHours);
        }

        if (!string.IsNullOrWhiteSpace(DeviceSelector))
        {
            arguments.Add("--device");
            arguments.Add(DeviceSelector);
        }

        return arguments;
    }

    public AppOptions ApplySavedSettings(SavedAppSettings? settings)
    {
        if (settings is null)
        {
            return this;
        }

        return this with
        {
            PeriodMinutes = PeriodWasSpecified ? PeriodMinutes : settings.PeriodMinutes,
            BetweenHours = BetweenWasSpecified ? BetweenHours : settings.BetweenHours,
            DeviceSelector = DeviceWasSpecified ? DeviceSelector : settings.DeviceSelector
        };
    }

    public SavedAppSettings ToSavedSettings()
    {
        string? savedDeviceSelector = string.IsNullOrWhiteSpace(DeviceSelector) ||
                                      string.Equals(DeviceSelector, "default", StringComparison.OrdinalIgnoreCase)
            ? null
            : DeviceSelector;

        return new SavedAppSettings(
            PeriodMinutes,
            string.IsNullOrWhiteSpace(BetweenHours) ? null : BetweenHours,
            savedDeviceSelector);
    }
}

internal sealed record PlaybackDeviceSelection(
    int DeviceId,
    string Name,
    string Driver,
    bool IsDefault,
    bool IsEnabled);

internal static class AppOptionsParser
{
    public static bool TryParse(string[] args, out AppOptions options, out string? error)
    {
        options = new AppOptions();
        error = null;

        for (int i = 0; i < args.Length; i++)
        {
            string argument = args[i].ToLowerInvariant();

            switch (argument)
            {
                case "--help":
                case "--info":
                case "-h":
                case "-?":
                    options = options with { ShowHelp = true };
                    break;

                case "--verbose":
                case "-v":
                    options = options with { Verbose = true };
                    break;

                case "--test":
                case "-t":
                    options = options with { UseTestTone = true };
                    break;

                case "--period":
                case "-p":
                    if (!TryGetNextValue(args, ref i, out string? periodValue))
                    {
                        error = "Error: --period requires an integer value in minutes.";
                        return false;
                    }

                    if (!int.TryParse(periodValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out int periodMinutes) ||
                        periodMinutes < 1)
                    {
                        error = "Error: --period must be a whole number of minutes greater than zero.";
                        return false;
                    }

                    options = options with { PeriodMinutes = periodMinutes, PeriodWasSpecified = true };
                    break;

                case "--between":
                case "-b":
                    if (!TryGetNextValue(args, ref i, out string? betweenValue))
                    {
                        error = "Error: --between requires a value in HH:mm-HH:mm format.";
                        return false;
                    }

                    options = options with { BetweenHours = betweenValue, BetweenWasSpecified = true };
                    break;

                case "--device":
                case "-d":
                    if (!TryGetNextValue(args, ref i, out string? deviceValue))
                    {
                        error = "Error: --device requires a device id, device name, or 'default'.";
                        return false;
                    }

                    options = options with { DeviceSelector = deviceValue, DeviceWasSpecified = true };
                    break;

                case "--list-devices":
                    options = options with { ListDevices = true };
                    break;

                case "--startup":
                case "--autostart":
                    if (!TryGetNextValue(args, ref i, out string? startupValue))
                    {
                        error = "Error: --startup requires one of on, off, or status.";
                        return false;
                    }

                    string startupActionValue = startupValue!;
                    StartupAction startupAction = startupActionValue.ToLowerInvariant() switch
                    {
                        "on" or "enable" => StartupAction.Enable,
                        "off" or "disable" => StartupAction.Disable,
                        "status" => StartupAction.Status,
                        _ => StartupAction.None
                    };

                    if (startupAction == StartupAction.None)
                    {
                        error = $"Error: unsupported startup action '{startupActionValue}'. Use on, off, or status.";
                        return false;
                    }

                    options = options with { StartupAction = startupAction };
                    break;

                case "--console":
                    options = options with { RunInConsole = true };
                    break;

                case "--background":
                case "--tray":
                    options = options with { RunInBackground = true };
                    break;

                default:
                    error = $"Warning: unknown argument '{args[i]}'.";
                    return false;
            }
        }

        if (options.RunInConsole && options.RunInBackground)
        {
            error = "Error: --console and --background cannot be used together.";
            return false;
        }

        return true;
    }

    private static bool TryGetNextValue(string[] args, ref int index, out string? value)
    {
        value = null;

        if (index + 1 >= args.Length)
        {
            return false;
        }

        value = args[index + 1];
        index++;
        return true;
    }
}
