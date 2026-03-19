internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (!AppOptionsParser.TryParse(args, out AppOptions options, out string? parseError))
        {
            return RunConsoleCommand(() =>
            {
                Console.WriteLine(parseError);
                Console.WriteLine();
                ShowHelp();
                return 1;
            });
        }

        if (options.ShowHelp)
        {
            return RunConsoleCommand(() =>
            {
                ShowHelp();
                return 0;
            });
        }

        if (options.StartupAction != StartupAction.None)
        {
            return RunConsoleCommand(() => HandleStartupAction(options));
        }

        if (options.ListDevices)
        {
            return RunConsoleCommand(ListPlaybackDevices);
        }

        options = options.ApplySavedSettings(AppSettingsStore.Load());

        if (options.RequiresConsoleHost && !options.RunInBackground)
        {
            return RunConsoleMode(options with { RunInConsole = true });
        }

        if (WindowsTrayHost.IsSupported)
        {
            return WindowsTrayHost.Run(options.ForBackgroundRun());
        }

        return RunConsoleMode(options with { RunInConsole = true });
    }

    private static int RunConsoleMode(AppOptions options)
    {
        WindowsConsoleManager.EnsureConsole();

        using KeepAwakeService service = new(options, message => Console.WriteLine(message));

        if (!service.TryStart(out string? error))
        {
            Console.WriteLine(error);
            Console.WriteLine("Run with --list-devices to see the available playback devices.");
            return 1;
        }

        Console.WriteLine(AppInfo.AppNameLong);
        Console.WriteLine(AppInfo.Version);
        Console.WriteLine($"Using output device [{service.PlaybackDevice.DeviceId}] {service.PlaybackDevice.Name}.");
        Console.WriteLine(options.UseTestTone
            ? "Using audible 1kHz test tone."
            : "Using inaudible 19kHz keep-awake tone.");
        Console.WriteLine($"Playing every {options.PeriodMinutes} minutes.");
        Console.WriteLine("Press Ctrl+C to stop.");

        using ManualResetEventSlim shutdown = new(false);

        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            shutdown.Set();
        };

        shutdown.Wait();
        service.Stop();
        Console.WriteLine("Stopped.");
        return 0;
    }

    private static int HandleStartupAction(AppOptions options)
    {
        try
        {
            AppOptions effectiveOptions = options.StartupAction == StartupAction.Enable
                ? options.ApplySavedSettings(AppSettingsStore.Load())
                : options;

            StartupRegistrationStatus status = options.StartupAction switch
            {
                StartupAction.Enable => EnableStartup(effectiveOptions),
                StartupAction.Disable => StartupManager.Disable(),
                StartupAction.Status => StartupManager.GetStatus(),
                _ => throw new InvalidOperationException("Unsupported startup action.")
            };

            string actionLabel = options.StartupAction switch
            {
                StartupAction.Enable => "enabled",
                StartupAction.Disable => "disabled",
                StartupAction.Status => "status checked",
                _ => "updated"
            };

            Console.WriteLine($"Startup {actionLabel}.");
            Console.WriteLine(status.IsEnabled
                ? $"Startup registration is enabled at {status.Location}."
                : $"Startup registration is not enabled. Expected location: {status.Location}");

            if (!string.IsNullOrWhiteSpace(status.CommandPreview))
            {
                Console.WriteLine($"Command: {status.CommandPreview}");
            }

            if (options.StartupAction == StartupAction.Enable)
            {
                Console.WriteLine("This Windows build will now start quietly in the background on sign-in.");
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error managing startup registration: {ex.Message}");
            return 1;
        }
    }

    private static StartupRegistrationStatus EnableStartup(AppOptions options)
    {
        AppOptions startupOptions = options.ForStartupRegistration();

        if (OperatingSystem.IsWindows())
        {
            AppSettingsStore.Save(startupOptions.ToSavedSettings());
            return StartupManager.Enable(StartupManager.BuildLaunchCommand(new[] { "--background" }));
        }

        return StartupManager.Enable(StartupManager.BuildLaunchCommand(startupOptions.BuildRuntimeArguments()));
    }

    private static int ListPlaybackDevices()
    {
        try
        {
            IReadOnlyList<PlaybackDeviceSelection> devices = KeepAwakeService.GetPlaybackDevices();

            Console.WriteLine("Available playback devices:");
            Console.WriteLine("  default = use the system default output device");

            foreach (PlaybackDeviceSelection device in devices)
            {
                List<string> badges = new();

                if (device.IsDefault)
                {
                    badges.Add("default");
                }

                if (!device.IsEnabled)
                {
                    badges.Add("disabled");
                }

                string badgeText = badges.Count == 0
                    ? string.Empty
                    : $" ({string.Join(", ", badges)})";

                Console.WriteLine($"  {device.DeviceId} = {device.Name}{badgeText}");

                if (!string.IsNullOrWhiteSpace(device.Driver))
                {
                    Console.WriteLine($"      driver: {device.Driver}");
                }
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error listing playback devices: {ex.Message}");
            return 1;
        }
    }

    private static int RunConsoleCommand(Func<int> command)
    {
        WindowsConsoleManager.EnsureConsole();
        int exitCode = command();

        try
        {
            Console.Out.Flush();
            Console.Error.Flush();

            if (OperatingSystem.IsWindows())
            {
                Thread.Sleep(100);
            }
        }
        catch
        {
        }

        return exitCode;
    }

    private static void ShowHelp()
    {
        Console.WriteLine(AppInfo.AppNameLong);
        Console.WriteLine(AppInfo.Version);
        Console.WriteLine("Play a 19kHz tone on a schedule to stop your soundbar or speakers going to sleep.");
        Console.WriteLine();
        Console.WriteLine("Normal Windows behavior:");
        Console.WriteLine("  Launching the app starts it in the background tray with no console window.");
        Console.WriteLine("  Use --startup on to make that happen automatically on sign-in.");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  --verbose, -v         Verbose output for console/test mode.");
        Console.WriteLine("  --test, -t            Play the audible 1kHz tone instead of the 19kHz keep-awake tone.");
        Console.WriteLine("  --period, -p <mins>   Minutes between tones. Default: 5.");
        Console.WriteLine("  --between, -b <time>  Active window, for example 08:30-17:30 or 22:00-06:00.");
        Console.WriteLine("  --device, -d <id>     Output device id, exact name, partial name, or 'default'.");
        Console.WriteLine("  --list-devices        List available playback devices and exit.");
        Console.WriteLine("  --startup <action>    Manage login startup. Actions: on, off, status.");
        Console.WriteLine("  --console             Run in the terminal for testing/debugging.");
        Console.WriteLine("  --background          Force background tray mode.");
        Console.WriteLine("  For Windows terminal testing, prefer the net9.0 console build.");
        Console.WriteLine();
        Console.WriteLine("Examples:");
        Console.WriteLine("  KeepSoundbarAwake --startup on --device \"Speakers (Realtek(R) Audio)\" --period 3");
        Console.WriteLine("  KeepSoundbarAwake --list-devices");
        Console.WriteLine("  dotnet KeepSoundbarAwake.dll --device 5 --period 1 --test --verbose");
        Console.WriteLine();
    }
}
