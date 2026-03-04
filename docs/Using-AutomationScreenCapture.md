# Using AutomationScreenCapture in Another WPF App

This guide shows how to use `AutomationScreenCapture.Core` + `AutomationScreenCapture.Overlay` from another WPF app (`net10.0-windows` or `net8.0-windows`) to:

- let the user select a region,
- capture a `BitmapSource`,
- optionally hide your main window during capture,
- optionally save the image to disk.

No NuGets are required.

---

## Public API used by consumers

From `AutomationScreenCapture.Core`:

- `IScreenCaptureService`
- `CaptureOptions`
- `CaptureResult`
- `CaptureError`
- `ScreenCapture.Create(IRegionSelector regionSelector)`

From `AutomationScreenCapture.Overlay`:

- `OverlayRegionSelector` (implements `IRegionSelector`)

Capture call:

```csharp
Task<CaptureResult> CaptureRegionAsync(CaptureOptions? options = null, CancellationToken ct = default)
```

---

## Integration path 1 (recommended): Project references

Add project references in your consuming app `.csproj`:

```xml
<ItemGroup>
  <ProjectReference Include="..\AutomationScreenCapture.Core\AutomationScreenCapture.Core.csproj" />
  <ProjectReference Include="..\AutomationScreenCapture.Overlay\AutomationScreenCapture.Overlay.csproj" />
</ItemGroup>
```

This is the best path during development because source, build output, and API changes stay in sync.

---

## Integration path 2: DLL references

If you consume built DLLs instead of project references, add references to **both** libraries:

- `AutomationScreenCapture.Core.dll`
- `AutomationScreenCapture.Overlay.dll`

Example:

```xml
<ItemGroup>
  <Reference Include="AutomationScreenCapture.Core">
    <HintPath>libs\AutomationScreenCapture.Core.dll</HintPath>
    <Private>true</Private>
  </Reference>
  <Reference Include="AutomationScreenCapture.Overlay">
    <HintPath>libs\AutomationScreenCapture.Overlay.dll</HintPath>
    <Private>true</Private>
  </Reference>
</ItemGroup>
```

Make sure both DLLs are copied next to your app output.

---

## Minimal example

```csharp
using System.Windows.Media.Imaging;
using AutomationScreenCapture.Core.Capture;
using AutomationScreenCapture.Overlay;

// Typically in your Window or ViewModel command handler
private async Task CaptureAsync()
{
    IScreenCaptureService captureService =
        ScreenCapture.Create(new OverlayRegionSelector());

    var result = await captureService.CaptureRegionAsync(
        new CaptureOptions
        {
            IncludeCursor = false,
            CopyToClipboard = false,
            TreatClickAsCancel = true
        });

    if (result.IsCanceled || result.Image is null || result.Error == CaptureError.UserCanceled)
    {
        // user canceled (Esc or click-without-drag when configured)
        return;
    }

    // Example: show in an Image control
    PreviewImage.Source = result.Image; // PreviewImage is System.Windows.Controls.Image
}
```

---

## Hide calling window during capture

Use `Hide()/Show()` and restore state in `try/finally` so your app is not captured accidentally.

```csharp
using AutomationScreenCapture.Core.Capture;
using AutomationScreenCapture.Overlay;

private async Task CaptureWithHideAsync()
{
    var window = Application.Current.MainWindow;
    var prevState = window?.WindowState ?? WindowState.Normal;

    try
    {
        if (window is not null)
        {
            window.Hide();
            await Task.Delay(50); // let window manager settle
        }

        var service = ScreenCapture.Create(new OverlayRegionSelector());
        var result = await service.CaptureRegionAsync(new CaptureOptions());

        if (!result.IsCanceled && result.Image is not null)
        {
            PreviewImage.Source = result.Image;
        }
    }
    finally
    {
        if (window is not null)
        {
            window.Show();
            window.WindowState = prevState;
            window.Activate();
        }
    }
}
```

---

## Optional: save captured image to file

```csharp
using System.IO;
using System.Windows.Media.Imaging;

private static void SavePng(BitmapSource image, string path)
{
    var encoder = new PngBitmapEncoder();
    encoder.Frames.Add(BitmapFrame.Create(image));

    using var fs = File.Create(path);
    encoder.Save(fs);
}
```

---

## Multi-monitor + DPI notes

- Region coordinates are returned in `CaptureResult.SelectedRegionVirtualPixels` (`Int32Rect`) in **virtual desktop pixel coordinates**.
- On multi-monitor layouts, monitors left/top of primary can produce **negative X/Y**.
- Capture is pixel-accurate in that same virtual screen coordinate space, so using `SelectedRegionVirtualPixels` for downstream processing/export is safe.

---

## Threading

What must run on UI/STA thread:

- Overlay region selection UI (`OverlayRegionSelector` / `RegionSelectionWindow`).

What can run in background:

- Post-processing of the returned `BitmapSource`.
- Encoding/saving to file.

`OverlayRegionSelector` already enforces UI requirements:

- Uses `Application.Current.Dispatcher` when available.
- Falls back to current thread if STA.
- Throws `NotSupportedException` if no dispatcher and non-STA thread.

---

## Common pitfalls

1. Overlay does not show
- Cause: capture called from non-STA thread without WPF dispatcher.
- Fix: call from WPF UI context (or ensure STA thread with dispatcher).

2. Missing overlay reference
- Cause: referenced `AutomationScreenCapture.Core` only.
- Fix: also reference `AutomationScreenCapture.Overlay`, and create service with:
  - `ScreenCapture.Create(new OverlayRegionSelector())`

3. WinForms vs WPF differences
- This integration is WPF-first (`BitmapSource`, WPF dispatcher/overlay window).
- In WinForms hosts, add WPF threading/dispatcher handling explicitly (or host inside a WPF app shell).

4. Treating cancel as error
- User cancel is expected behavior:
  - check `result.IsCanceled` or `result.Error == CaptureError.UserCanceled`.

---

## Quick checklist

- Target framework: `net10.0-windows` or `net8.0-windows`
- Reference both `Core` and `Overlay`
- Create service with `ScreenCapture.Create(new OverlayRegionSelector())`
- Call `CaptureRegionAsync(...)`
- Handle cancel path
- Optionally hide main window and restore in `finally`
- Optionally encode/save with WPF encoders
