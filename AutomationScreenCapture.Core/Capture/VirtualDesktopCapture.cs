using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using AutomationScreenCapture.Core.Interop;

namespace AutomationScreenCapture.Core.Capture;

internal static class VirtualDesktopCapture
{
    public static BitmapSource CaptureRegion(Int32Rect regionPx, bool includeCursor)
    {
        if (regionPx.Width <= 0 || regionPx.Height <= 0)
        {
            throw new ArgumentException("Capture region must have a positive size.", nameof(regionPx));
        }

        var clampedRegion = ClampRegion(regionPx);
        if (clampedRegion.Width <= 0 || clampedRegion.Height <= 0)
        {
            throw new ArgumentException("Capture region does not intersect the virtual desktop.", nameof(regionPx));
        }

        IntPtr screenDc = IntPtr.Zero;
        IntPtr memoryDc = IntPtr.Zero;
        IntPtr bitmap = IntPtr.Zero;
        IntPtr previousObject = IntPtr.Zero;

        try
        {
            screenDc = User32.GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to acquire the screen device context.");
            }

            memoryDc = Gdi32.CreateCompatibleDC(screenDc);
            if (memoryDc == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to create a compatible memory device context.");
            }

            bitmap = Gdi32.CreateCompatibleBitmap(screenDc, clampedRegion.Width, clampedRegion.Height);
            if (bitmap == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to create a compatible bitmap.");
            }

            previousObject = Gdi32.SelectObject(memoryDc, bitmap);
            if (previousObject == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to select the bitmap into the memory device context.");
            }

            var copied = Gdi32.BitBlt(
                memoryDc,
                0,
                0,
                clampedRegion.Width,
                clampedRegion.Height,
                screenDc,
                clampedRegion.X,
                clampedRegion.Y,
                Gdi32.Srccopy | Gdi32.CaptureBlt);

            if (!copied)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "BitBlt failed while capturing the screen.");
            }

            if (includeCursor)
            {
                DrawCursorIfVisible(memoryDc, clampedRegion);
            }

            var bitmapSource = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                bitmap,
                IntPtr.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());

            bitmapSource.Freeze();
            return bitmapSource;
        }
        finally
        {
            if (previousObject != IntPtr.Zero && memoryDc != IntPtr.Zero)
            {
                _ = Gdi32.SelectObject(memoryDc, previousObject);
            }

            if (bitmap != IntPtr.Zero)
            {
                _ = Gdi32.DeleteObject(bitmap);
            }

            if (memoryDc != IntPtr.Zero)
            {
                _ = Gdi32.DeleteDC(memoryDc);
            }

            if (screenDc != IntPtr.Zero)
            {
                _ = User32.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }

    private static Int32Rect ClampRegion(Int32Rect regionPx)
    {
        var left = Math.Max(regionPx.X, VirtualScreen.LeftPx);
        var top = Math.Max(regionPx.Y, VirtualScreen.TopPx);
        var right = Math.Min(regionPx.X + regionPx.Width, VirtualScreen.LeftPx + VirtualScreen.WidthPx);
        var bottom = Math.Min(regionPx.Y + regionPx.Height, VirtualScreen.TopPx + VirtualScreen.HeightPx);
        var width = right - left;
        var height = bottom - top;

        return width <= 0 || height <= 0
            ? Int32Rect.Empty
            : new Int32Rect(left, top, width, height);
    }

    private static void DrawCursorIfVisible(IntPtr targetDc, Int32Rect captureRegion)
    {
        var cursorInfo = new User32.CursorInfo
        {
            cbSize = Marshal.SizeOf<User32.CursorInfo>()
        };

        if (!User32.GetCursorInfo(ref cursorInfo) || (cursorInfo.flags & User32.CursorShowing) == 0 || cursorInfo.hCursor == IntPtr.Zero)
        {
            return;
        }

        var copiedIcon = User32.CopyIcon(cursorInfo.hCursor);
        if (copiedIcon == IntPtr.Zero)
        {
            return;
        }

        try
        {
            if (!User32.GetIconInfo(copiedIcon, out var iconInfo))
            {
                return;
            }

            try
            {
                var cursorX = cursorInfo.ptScreenPos.X - iconInfo.xHotspot;
                var cursorY = cursorInfo.ptScreenPos.Y - iconInfo.yHotspot;
                var drawX = cursorX - captureRegion.X;
                var drawY = cursorY - captureRegion.Y;

                var cursorBounds = new Rect(cursorX, cursorY, 64, 64);
                var captureBounds = new Rect(captureRegion.X, captureRegion.Y, captureRegion.Width, captureRegion.Height);

                if (!cursorBounds.IntersectsWith(captureBounds))
                {
                    return;
                }

                _ = User32.DrawIconEx(targetDc, drawX, drawY, copiedIcon, 0, 0, 0, IntPtr.Zero, Gdi32.DiNormal);
            }
            finally
            {
                if (iconInfo.hbmMask != IntPtr.Zero)
                {
                    _ = Gdi32.DeleteObject(iconInfo.hbmMask);
                }

                if (iconInfo.hbmColor != IntPtr.Zero)
                {
                    _ = Gdi32.DeleteObject(iconInfo.hbmColor);
                }
            }
        }
        finally
        {
            _ = User32.DestroyIcon(copiedIcon);
        }
    }
}
