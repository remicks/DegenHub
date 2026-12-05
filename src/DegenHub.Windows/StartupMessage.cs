using System.Runtime.InteropServices;
namespace DegenHub.Windows;

public static class StartupMessage
{
    public static void Show(string message) => MessageBoxW(IntPtr.Zero, message, "DegenHub", 0x00000010);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(IntPtr owner, string message, string caption, uint type);
}
