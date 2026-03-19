using System.Runtime.InteropServices;
using System.Reflection;
using ManagedBass;

internal static class BassNativeLoader
{
    private static readonly object SyncRoot = new();
    private static bool _configured;

    public static void EnsureConfigured()
    {
        lock (SyncRoot)
        {
            if (_configured)
            {
                return;
            }

            NativeLibrary.SetDllImportResolver(typeof(Bass).Assembly, ResolveBassLibrary);
            Bass.Configure(Configuration.UnicodeDeviceInformation, true);
            _configured = true;
        }
    }

    private static IntPtr ResolveBassLibrary(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (libraryName != "bass")
        {
            return IntPtr.Zero;
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.X86)
            {
                return NativeLibrary.Load("bass_x86.dll", assembly, searchPath);
            }

            if (RuntimeInformation.ProcessArchitecture == Architecture.X64)
            {
                return NativeLibrary.Load("bass_x64.dll", assembly, searchPath);
            }
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return NativeLibrary.Load("libbass.dylib", assembly, searchPath);
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            {
                return NativeLibrary.Load("libbass_aarch64.so", assembly, searchPath);
            }

            if (RuntimeInformation.ProcessArchitecture == Architecture.X64)
            {
                return NativeLibrary.Load("libbass_x86_64.so", assembly, searchPath);
            }
        }

        return IntPtr.Zero;
    }
}
