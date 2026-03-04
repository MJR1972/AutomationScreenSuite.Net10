using System.Runtime.InteropServices;

namespace AutomationScreenCapture.Core.Interop;

internal static class VirtualScreen
{
    public static IntPtr HwndTopmost => new(-1);

    public const uint SwpNoActivate = 0x0010;
    public const uint SwpShowWindow = 0x0040;
    public const uint SwpNoSendChanging = 0x0400;

    public static int LeftPx => NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);

    public static int TopPx => NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);

    public static int WidthPx => NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);

    public static int HeightPx => NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);

    public static bool PositionTopmostWindow(IntPtr hwnd) =>
        User32.SetWindowPos(
            hwnd,
            HwndTopmost,
            LeftPx,
            TopPx,
            Math.Max(1, WidthPx),
            Math.Max(1, HeightPx),
            SwpNoActivate | SwpShowWindow | SwpNoSendChanging);

    private static class NativeMethods
    {
        internal const int SM_XVIRTUALSCREEN = 76;
        internal const int SM_YVIRTUALSCREEN = 77;
        internal const int SM_CXVIRTUALSCREEN = 78;
        internal const int SM_CYVIRTUALSCREEN = 79;

        internal static int GetSystemMetrics(int nIndex) => User32.GetSystemMetrics(nIndex);
    }
}
