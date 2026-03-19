using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;

internal enum StartupAction
{
    None,
    Enable,
    Disable,
    Status
}

internal sealed record StartupRegistrationStatus(bool IsEnabled, string Location, string? CommandPreview);

internal sealed record LaunchCommand(string FileName, IReadOnlyList<string> Arguments)
{
    public string ToWindowsCommandLine()
    {
        return string.Join(
            " ",
            new[] { QuoteWindowsArgument(FileName) }
                .Concat(Arguments.Select(QuoteWindowsArgument)));
    }

    public string ToDesktopExecLine()
    {
        return string.Join(
            " ",
            new[] { QuoteDesktopExecArgument(FileName) }
                .Concat(Arguments.Select(QuoteDesktopExecArgument)));
    }

    public IReadOnlyList<string> ToArgumentVector()
    {
        return new[] { FileName }.Concat(Arguments).ToArray();
    }

    private static string QuoteWindowsArgument(string argument)
    {
        if (string.IsNullOrEmpty(argument))
        {
            return "\"\"";
        }

        bool needsQuotes = argument.Any(ch => char.IsWhiteSpace(ch) || ch == '"');
        if (!needsQuotes)
        {
            return argument;
        }

        StringBuilder builder = new("\"");
        int backslashCount = 0;

        foreach (char ch in argument)
        {
            if (ch == '\\')
            {
                backslashCount++;
                continue;
            }

            if (ch == '"')
            {
                builder.Append('\\', backslashCount * 2 + 1);
                builder.Append('"');
                backslashCount = 0;
                continue;
            }

            if (backslashCount > 0)
            {
                builder.Append('\\', backslashCount);
                backslashCount = 0;
            }

            builder.Append(ch);
        }

        if (backslashCount > 0)
        {
            builder.Append('\\', backslashCount * 2);
        }

        builder.Append('"');
        return builder.ToString();
    }

    private static string QuoteDesktopExecArgument(string argument)
    {
        if (string.IsNullOrEmpty(argument))
        {
            return "\"\"";
        }

        string escaped = argument
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("$", "\\$", StringComparison.Ordinal)
            .Replace("`", "\\`", StringComparison.Ordinal);

        bool needsQuotes = escaped.Any(ch => char.IsWhiteSpace(ch) || ch is '"' or '\\' or '$' or '`');
        return needsQuotes ? $"\"{escaped}\"" : escaped;
    }
}

internal static class StartupManager
{
    private const string StartupEntryName = "KeepSoundbarAwake";
    private const string WindowsRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string LinuxDesktopFileName = "KeepSoundbarAwake.desktop";
    private const string MacLaunchAgentLabel = "com.robsoft.keepsoundbarawake";

    public static LaunchCommand BuildLaunchCommand(IReadOnlyList<string> runtimeArguments)
    {
        string? processPath = Environment.ProcessPath;
        string? entryAssemblyName = Assembly.GetEntryAssembly()?.GetName().Name;
        string? managedAppPath = null;

        if (!string.IsNullOrWhiteSpace(entryAssemblyName))
        {
            string candidatePath = Path.Combine(AppContext.BaseDirectory, $"{entryAssemblyName}.dll");

            if (File.Exists(candidatePath))
            {
                managedAppPath = candidatePath;
            }
        }

        if (!string.IsNullOrWhiteSpace(processPath) &&
            string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(managedAppPath))
            {
                throw new InvalidOperationException("Unable to determine the managed application path for startup registration.");
            }

            return new LaunchCommand(processPath, new[] { managedAppPath }.Concat(runtimeArguments).ToArray());
        }

        string? executablePath = processPath;
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            executablePath = managedAppPath;
        }

        if (string.IsNullOrWhiteSpace(executablePath) ||
            string.Equals(Path.GetExtension(executablePath), ".dll", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Unable to determine the application path for startup registration.");
        }

        return new LaunchCommand(executablePath!, runtimeArguments.ToArray());
    }

    public static StartupRegistrationStatus Enable(LaunchCommand command)
    {
        if (OperatingSystem.IsWindows())
        {
            return EnableWindows(command);
        }

        if (OperatingSystem.IsLinux())
        {
            return EnableLinux(command);
        }

        if (OperatingSystem.IsMacOS())
        {
            return EnableMac(command);
        }

        throw new PlatformNotSupportedException("Startup registration is not supported on this operating system.");
    }

    public static StartupRegistrationStatus Disable()
    {
        if (OperatingSystem.IsWindows())
        {
            return DisableWindows();
        }

        if (OperatingSystem.IsLinux())
        {
            return DisableLinux();
        }

        if (OperatingSystem.IsMacOS())
        {
            return DisableMac();
        }

        throw new PlatformNotSupportedException("Startup registration is not supported on this operating system.");
    }

    public static StartupRegistrationStatus GetStatus()
    {
        if (OperatingSystem.IsWindows())
        {
            return GetWindowsStatus();
        }

        if (OperatingSystem.IsLinux())
        {
            return GetLinuxStatus();
        }

        if (OperatingSystem.IsMacOS())
        {
            return GetMacStatus();
        }

        throw new PlatformNotSupportedException("Startup registration is not supported on this operating system.");
    }

    [SupportedOSPlatform("windows")]
    private static StartupRegistrationStatus EnableWindows(LaunchCommand command)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(WindowsRunKeyPath);
        key.SetValue(StartupEntryName, command.ToWindowsCommandLine(), RegistryValueKind.String);
        return GetWindowsStatus();
    }

    [SupportedOSPlatform("windows")]
    private static StartupRegistrationStatus DisableWindows()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(WindowsRunKeyPath, writable: true);
        key?.DeleteValue(StartupEntryName, throwOnMissingValue: false);
        return GetWindowsStatus();
    }

    [SupportedOSPlatform("windows")]
    private static StartupRegistrationStatus GetWindowsStatus()
    {
        string location = $@"HKCU\{WindowsRunKeyPath}\{StartupEntryName}";
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(WindowsRunKeyPath, writable: false);
        string? command = key?.GetValue(StartupEntryName) as string;
        return new StartupRegistrationStatus(!string.IsNullOrWhiteSpace(command), location, command);
    }

    private static StartupRegistrationStatus EnableLinux(LaunchCommand command)
    {
        string desktopFilePath = GetLinuxDesktopFilePath();
        Directory.CreateDirectory(Path.GetDirectoryName(desktopFilePath)!);
        File.WriteAllText(desktopFilePath, BuildLinuxDesktopFile(command), new UTF8Encoding(false));
        return GetLinuxStatus();
    }

    private static StartupRegistrationStatus DisableLinux()
    {
        string desktopFilePath = GetLinuxDesktopFilePath();

        if (File.Exists(desktopFilePath))
        {
            File.Delete(desktopFilePath);
        }

        return GetLinuxStatus();
    }

    private static StartupRegistrationStatus GetLinuxStatus()
    {
        string desktopFilePath = GetLinuxDesktopFilePath();
        string? execLine = null;

        if (File.Exists(desktopFilePath))
        {
            execLine = File.ReadLines(desktopFilePath)
                .FirstOrDefault(line => line.StartsWith("Exec=", StringComparison.OrdinalIgnoreCase));

            if (execLine is not null)
            {
                execLine = execLine["Exec=".Length..];
            }
        }

        return new StartupRegistrationStatus(File.Exists(desktopFilePath), desktopFilePath, execLine);
    }

    private static StartupRegistrationStatus EnableMac(LaunchCommand command)
    {
        string plistPath = GetMacLaunchAgentPath();
        Directory.CreateDirectory(Path.GetDirectoryName(plistPath)!);
        File.WriteAllText(plistPath, BuildMacLaunchAgent(command), new UTF8Encoding(false));
        return GetMacStatus();
    }

    private static StartupRegistrationStatus DisableMac()
    {
        string plistPath = GetMacLaunchAgentPath();

        if (File.Exists(plistPath))
        {
            File.Delete(plistPath);
        }

        return GetMacStatus();
    }

    private static StartupRegistrationStatus GetMacStatus()
    {
        string plistPath = GetMacLaunchAgentPath();
        string? commandPreview = null;

        if (File.Exists(plistPath))
        {
            XDocument document = XDocument.Load(plistPath);
            XElement? array = document.Descendants("key")
                .FirstOrDefault(element => element.Value == "ProgramArguments")
                ?.ElementsAfterSelf("array")
                .FirstOrDefault();

            if (array is not null)
            {
                commandPreview = string.Join(
                    " ",
                    array.Elements("string").Select(element => element.Value));
            }
        }

        return new StartupRegistrationStatus(File.Exists(plistPath), plistPath, commandPreview);
    }

    private static string GetLinuxDesktopFilePath()
    {
        string configRoot = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");

        return Path.Combine(configRoot, "autostart", LinuxDesktopFileName);
    }

    private static string GetMacLaunchAgentPath()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library",
            "LaunchAgents",
            $"{MacLaunchAgentLabel}.plist");
    }

    private static string BuildLinuxDesktopFile(LaunchCommand command)
    {
        return string.Join(
            Environment.NewLine,
            new[]
            {
                "[Desktop Entry]",
                "Type=Application",
                "Version=1.0",
                $"Name={StartupEntryName}",
                "Comment=Keep audio devices awake by playing a periodic high-frequency tone",
                $"Exec={command.ToDesktopExecLine()}",
                "Terminal=false",
                "X-GNOME-Autostart-enabled=true",
                string.Empty
            });
    }

    private static string BuildMacLaunchAgent(LaunchCommand command)
    {
        string argumentsXml = string.Join(
            Environment.NewLine,
            command.ToArgumentVector().Select(argument => $"      <string>{EscapeXml(argument)}</string>"));

        return string.Join(
            Environment.NewLine,
            new[]
            {
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>",
                "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">",
                "<plist version=\"1.0\">",
                "  <dict>",
                "    <key>Label</key>",
                $"    <string>{MacLaunchAgentLabel}</string>",
                "    <key>ProgramArguments</key>",
                "    <array>",
                argumentsXml,
                "    </array>",
                "    <key>RunAtLoad</key>",
                "    <true/>",
                "    <key>KeepAlive</key>",
                "    <false/>",
                "  </dict>",
                "</plist>",
                string.Empty
            });
    }

    private static string EscapeXml(string value)
    {
        return value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&apos;", StringComparison.Ordinal);
    }
}
