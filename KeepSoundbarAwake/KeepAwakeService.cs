using System.Globalization;
using System.Reflection;
using ManagedBass;

internal sealed class KeepAwakeService : IDisposable
{
    private static readonly TimeSpan EndOfDay = TimeSpan.FromHours(24);

    private readonly object _syncRoot = new();
    private readonly AppOptions _options;
    private readonly Action<string>? _logger;

    private System.Threading.Timer? _timer;
    private byte[] _silentToneBytes = Array.Empty<byte>();
    private byte[] _testToneBytes = Array.Empty<byte>();
    private bool _useWorkingHours;
    private TimeSpan _workingHoursStart = TimeSpan.Zero;
    private TimeSpan _workingHoursEnd = EndOfDay;
    private PlaybackDeviceSelection _playbackDevice = new(-1, "Default audio device", string.Empty, false, true);
    private bool _isStarted;

    public KeepAwakeService(AppOptions options, Action<string>? logger = null)
    {
        _options = options;
        _logger = logger;
    }

    public event EventHandler? StatusChanged;

    public event EventHandler<string>? ErrorOccurred;

    public bool IsStarted => _isStarted;

    public PlaybackDeviceSelection PlaybackDevice => _playbackDevice;

    public int PeriodMinutes => _options.PeriodMinutes;

    public bool UseTestTone => _options.UseTestTone;

    public DateTimeOffset? LastToneAt { get; private set; }

    public DateTimeOffset? NextScheduledToneAt { get; private set; }

    public bool TryStart(out string? error)
    {
        lock (_syncRoot)
        {
            error = null;

            if (_isStarted)
            {
                return true;
            }

            try
            {
                BassNativeLoader.EnsureConfigured();

                if (!TryConfigureWorkingHours(_options.BetweenHours, out error))
                {
                    return false;
                }

                if (!TryLoadEmbeddedTone(AppInfo.EmbeddedSilentResourceName, out _silentToneBytes, out error) ||
                    !TryLoadEmbeddedTone(AppInfo.EmbeddedTestResourceName, out _testToneBytes, out error))
                {
                    return false;
                }

                if (!TryInitializePlaybackDevice(_options.DeviceSelector, out error))
                {
                    return false;
                }

                TimeSpan period = TimeSpan.FromMinutes(_options.PeriodMinutes);
                _timer = new System.Threading.Timer(PlayScheduledTone, null, period, period);
                _isStarted = true;
                NextScheduledToneAt = DateTimeOffset.Now.Add(period);

                Log($"Running on [{_playbackDevice.DeviceId}] {_playbackDevice.Name} every {_options.PeriodMinutes} minutes.");
                RaiseStatusChanged();
                return true;
            }
            catch (Exception ex)
            {
                error = $"Unable to start KeepSoundbarAwake: {ex.Message}";
                NotifyError(error);
                return false;
            }
        }
    }

    public bool TryPlayNow(bool useTestTone, out string? error)
    {
        lock (_syncRoot)
        {
            error = null;

            if (!_isStarted)
            {
                error = "KeepSoundbarAwake is not currently running.";
                return false;
            }

            return TryPlayTone(useTestTone, isScheduledPlayback: false, out error);
        }
    }

    public void Stop()
    {
        lock (_syncRoot)
        {
            StopCore();
        }
    }

    public void Dispose()
    {
        Stop();
        GC.SuppressFinalize(this);
    }

    public string GetStatusSummary()
    {
        if (!_isStarted)
        {
            return "Not running";
        }

        string toneLabel = _options.UseTestTone ? "test tone" : "keep-awake tone";
        string schedule = $"every {_options.PeriodMinutes} min";
        return $"{_playbackDevice.Name} | {toneLabel} | {schedule}";
    }

    public string GetDetailedStatus()
    {
        if (!_isStarted)
        {
            return "KeepSoundbarAwake is not running.";
        }

        string workingHours = _useWorkingHours
            ? $"Active window: {FormatTime(_workingHoursStart)}-{FormatTime(_workingHoursEnd)}"
            : "Active window: always";

        string nextPlayback = NextScheduledToneAt is null
            ? "Next tone: pending"
            : $"Next tone: {NextScheduledToneAt.Value.LocalDateTime:HH:mm:ss}";

        return $"{_playbackDevice.Name} | every {_options.PeriodMinutes} min | {workingHours} | {nextPlayback}";
    }

    public static IReadOnlyList<PlaybackDeviceSelection> GetPlaybackDevices()
    {
        BassNativeLoader.EnsureConfigured();

        List<PlaybackDeviceSelection> devices = new();

        for (int deviceId = 1; deviceId < Bass.DeviceCount; deviceId++)
        {
            DeviceInfo info = Bass.GetDeviceInfo(deviceId);
            devices.Add(new PlaybackDeviceSelection(
                deviceId,
                info.Name ?? $"Device {deviceId}",
                info.Driver ?? string.Empty,
                info.IsDefault,
                info.IsEnabled));
        }

        return devices;
    }

    public static bool TryNormalizeWorkingHours(string? input, out string? normalizedValue, out string? error)
    {
        normalizedValue = null;
        error = null;

        if (string.IsNullOrWhiteSpace(input))
        {
            return true;
        }

        if (!TryParseWorkingHours(input, out TimeSpan start, out TimeSpan end))
        {
            error = $"Invalid time window '{input}'. Use HH:mm-HH:mm, for example 08:30-17:30 or 22:00-06:00.";
            return false;
        }

        normalizedValue = $"{FormatTime(start)}-{FormatTime(end)}";
        return true;
    }

    private void PlayScheduledTone(object? _)
    {
        lock (_syncRoot)
        {
            if (!_isStarted)
            {
                return;
            }

            if (!TryPlayTone(_options.UseTestTone, isScheduledPlayback: true, out string? error))
            {
                Log(error!);
                ScheduleNextTone();
                RaiseStatusChanged();
            }
        }
    }

    private bool TryPlayTone(bool useTestTone, bool isScheduledPlayback, out string? error)
    {
        error = null;

        try
        {
            if (isScheduledPlayback && !IsWithinWorkingHours(DateTime.Now.TimeOfDay))
            {
                Log($"Outside working hours ({FormatTime(_workingHoursStart)}-{FormatTime(_workingHoursEnd)}). Skipping tone.");
                ScheduleNextTone();
                return true;
            }

            if (_playbackDevice.DeviceId > 0)
            {
                Bass.CurrentDevice = _playbackDevice.DeviceId;
            }

            byte[] toneBytes = useTestTone ? _testToneBytes : _silentToneBytes;
            int stream = Bass.CreateStream(toneBytes, 0, toneBytes.Length, BassFlags.AutoFree);
            if (stream == 0)
            {
                error = $"Error creating BASS stream: {Bass.LastError}";
                return false;
            }

            Bass.ChannelSetAttribute(stream, ChannelAttribute.Volume, AppInfo.PlaybackVolume);

            if (!Bass.ChannelPlay(stream))
            {
                error = $"Error playing BASS stream: {Bass.LastError}";
                Bass.StreamFree(stream);
                return false;
            }

            LastToneAt = DateTimeOffset.Now;
            if (isScheduledPlayback)
            {
                ScheduleNextTone();
            }

            string toneLabel = useTestTone ? "audible test tone" : "keep-awake tone";
            Log($"Played {toneLabel} at {DateTime.Now:HH:mm:ss} on {_playbackDevice.Name}.");
            RaiseStatusChanged();
            return true;
        }
        catch (Exception ex)
        {
            error = $"Error playing tone: {ex.Message}";
            return false;
        }
    }

    private void ScheduleNextTone()
    {
        NextScheduledToneAt = DateTimeOffset.Now.AddMinutes(_options.PeriodMinutes);
    }

    private void StopCore()
    {
        if (_timer is not null)
        {
            _timer.Dispose();
            _timer = null;
        }

        if (!_isStarted)
        {
            return;
        }

        try
        {
            if (_playbackDevice.DeviceId > 0)
            {
                Bass.CurrentDevice = _playbackDevice.DeviceId;
            }
        }
        catch
        {
        }

        Bass.Free();
        _isStarted = false;
        NextScheduledToneAt = null;
        RaiseStatusChanged();
    }

    private bool TryInitializePlaybackDevice(string? selector, out string? error)
    {
        error = null;

        if (!TryResolvePlaybackDevice(selector, out int requestedDeviceId, out error))
        {
            return false;
        }

        if (!Bass.Init(requestedDeviceId, AppInfo.PlaybackFrequency))
        {
            string target = string.IsNullOrWhiteSpace(selector) ? "default device" : selector;
            error = $"Error initializing BASS for '{target}': {Bass.LastError}";
            return false;
        }

        int actualDeviceId = requestedDeviceId == -1 ? Bass.CurrentDevice : requestedDeviceId;
        DeviceInfo deviceInfo = Bass.GetDeviceInfo(actualDeviceId);
        _playbackDevice = new PlaybackDeviceSelection(
            actualDeviceId,
            deviceInfo.Name ?? $"Device {actualDeviceId}",
            deviceInfo.Driver ?? string.Empty,
            deviceInfo.IsDefault,
            deviceInfo.IsEnabled);

        return true;
    }

    private static bool TryResolvePlaybackDevice(string? selector, out int deviceId, out string? error)
    {
        deviceId = -1;
        error = null;

        if (string.IsNullOrWhiteSpace(selector) || selector.Equals("default", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        IReadOnlyList<PlaybackDeviceSelection> devices = GetPlaybackDevices();

        if (int.TryParse(selector, NumberStyles.Integer, CultureInfo.InvariantCulture, out int numericDeviceId))
        {
            PlaybackDeviceSelection? numericMatch = devices.FirstOrDefault(device => device.DeviceId == numericDeviceId);

            if (numericMatch is null)
            {
                error = $"Playback device {numericDeviceId} was not found.";
                return false;
            }

            if (!numericMatch.IsEnabled)
            {
                error = $"Playback device {numericDeviceId} ({numericMatch.Name}) is disabled.";
                return false;
            }

            deviceId = numericDeviceId;
            return true;
        }

        List<PlaybackDeviceSelection> enabledDevices = devices
            .Where(device => device.IsEnabled)
            .ToList();

        List<PlaybackDeviceSelection> exactMatches = enabledDevices
            .Where(device =>
                selector.Equals(device.Name, StringComparison.OrdinalIgnoreCase) ||
                selector.Equals(device.Driver, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (exactMatches.Count == 1)
        {
            deviceId = exactMatches[0].DeviceId;
            return true;
        }

        if (exactMatches.Count > 1)
        {
            error = BuildAmbiguousDeviceError(selector, exactMatches);
            return false;
        }

        List<PlaybackDeviceSelection> partialMatches = enabledDevices
            .Where(device =>
                device.Name.Contains(selector, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(device.Driver) &&
                 device.Driver.Contains(selector, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (partialMatches.Count == 1)
        {
            deviceId = partialMatches[0].DeviceId;
            return true;
        }

        if (partialMatches.Count > 1)
        {
            error = BuildAmbiguousDeviceError(selector, partialMatches);
            return false;
        }

        error = $"No enabled playback device matched '{selector}'.";
        return false;
    }

    private static string BuildAmbiguousDeviceError(string selector, IEnumerable<PlaybackDeviceSelection> matches)
    {
        string matchedDevices = string.Join(", ", matches.Select(match => $"{match.DeviceId}:{match.Name}"));
        return $"'{selector}' matched multiple playback devices: {matchedDevices}. Use the numeric device id from --list-devices.";
    }

    private static bool TryLoadEmbeddedTone(string resourceName, out byte[] toneBytes, out string? error)
    {
        toneBytes = Array.Empty<byte>();
        error = null;

        Assembly assembly = Assembly.GetExecutingAssembly();

        using Stream? audioStream = assembly.GetManifestResourceStream(resourceName);
        if (audioStream is null)
        {
            error = $"Error: embedded resource '{resourceName}' was not found.";
            return false;
        }

        using MemoryStream memoryStream = new();
        audioStream.CopyTo(memoryStream);
        toneBytes = memoryStream.ToArray();
        return true;
    }

    private bool TryConfigureWorkingHours(string? betweenHours, out string? error)
    {
        error = null;
        _useWorkingHours = false;
        _workingHoursStart = TimeSpan.Zero;
        _workingHoursEnd = EndOfDay;

        if (string.IsNullOrWhiteSpace(betweenHours))
        {
            return true;
        }

        if (!TryParseWorkingHours(betweenHours, out TimeSpan start, out TimeSpan end))
        {
            error = $"Invalid --between value '{betweenHours}'. Use HH:mm-HH:mm, for example 08:30-17:30 or 22:00-06:00.";
            return false;
        }

        _workingHoursStart = start;
        _workingHoursEnd = end;
        _useWorkingHours = true;
        return true;
    }

    private static bool TryParseWorkingHours(string input, out TimeSpan start, out TimeSpan end)
    {
        start = TimeSpan.Zero;
        end = TimeSpan.Zero;

        string[] parts = input.Split('-', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
        {
            return false;
        }

        if (!TryParseClockTime(parts[0], allowEndOfDay: false, out start))
        {
            return false;
        }

        if (!TryParseClockTime(parts[1], allowEndOfDay: true, out end))
        {
            return false;
        }

        return true;
    }

    private static bool TryParseClockTime(string value, bool allowEndOfDay, out TimeSpan time)
    {
        time = TimeSpan.Zero;

        if (string.Equals(value, "24:00", StringComparison.Ordinal))
        {
            if (!allowEndOfDay)
            {
                return false;
            }

            time = EndOfDay;
            return true;
        }

        if (!TimeSpan.TryParseExact(value, @"hh\:mm", CultureInfo.InvariantCulture, out time) &&
            !TimeSpan.TryParseExact(value, @"h\:mm", CultureInfo.InvariantCulture, out time))
        {
            return false;
        }

        return time >= TimeSpan.Zero && time < EndOfDay;
    }

    private bool IsWithinWorkingHours(TimeSpan now)
    {
        if (!_useWorkingHours)
        {
            return true;
        }

        if (_workingHoursStart <= _workingHoursEnd)
        {
            return now >= _workingHoursStart && now <= _workingHoursEnd;
        }

        return now >= _workingHoursStart || now <= _workingHoursEnd;
    }

    private static string FormatTime(TimeSpan time)
    {
        return time == EndOfDay
            ? "24:00"
            : time.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
    }

    private void Log(string message)
    {
        if (_options.Verbose)
        {
            _logger?.Invoke(message);
        }
    }

    private void RaiseStatusChanged()
    {
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private void NotifyError(string message)
    {
        ErrorOccurred?.Invoke(this, message);
    }
}
