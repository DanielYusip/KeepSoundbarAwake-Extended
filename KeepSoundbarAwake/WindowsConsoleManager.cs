#if WINDOWS
using System.Runtime.InteropServices;
#endif
using System.Text;

internal static class WindowsConsoleManager
{
#if WINDOWS
    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetConsoleWindow();
#endif

    public static void EnsureConsole()
    {
#if WINDOWS
        if (GetConsoleWindow() == IntPtr.Zero)
        {
            AttachConsole(AttachParentProcess);
        }
#endif

        try
        {
            Stream stdout = Console.OpenStandardOutput();
            Console.SetOut(new StreamWriter(stdout, new UTF8Encoding(false)) { AutoFlush = true });

            Stream stderr = Console.OpenStandardError();
            Console.SetError(new StreamWriter(stderr, new UTF8Encoding(false)) { AutoFlush = true });
        }
        catch
        {
        }
    }
}
