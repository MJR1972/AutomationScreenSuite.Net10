# AutomationScreenSuite (.NET 10) Rewrite Requirements and Architecture

> This document is the updated .NET 10 rewrite spec for a **new** clean solution (separate from the existing .NET Framework 4.8 implementation).
> It preserves the behavior described in the original spec, while modernizing project structure, APIs, performance targets, and .NET 10 implementation guidance.

## 0) Scope and target

- Target framework: `net10.0-windows` (WPF).
- Packaging: MSIX optional; default is standard installer/zip deployment. Publish options may include single-file where compatible.
- Policy: **No NuGet packages** unless explicitly approved later.
- Goal: **feature parity** with current AutomationScreenSuite behavior, plus improved performance/memory efficiency where feasible without changing UX.

## 1) Overview

- Product purpose:
  - **AutomationScreenCapture**: reusable capture + image-processing + encoding library.
  - **AutomationScreenStudio**: WPF desktop editor used to capture a screen region, annotate it, apply image transforms, and save/export efficiently.
- Primary users: desktop users creating screenshots with lightweight markup for automation, documentation, and support.
- Primary workflows:
  1) Hide the editor window (optional).
  2) Capture a screen region from the **Windows virtual desktop**.
  3) Load captured bitmap into editor.
  4) Add markups on a zoomable canvas.
  5) Optionally apply destructive bitmap transforms (grayscale/invert/rotate/deskew/denoise).
  6) Save final composite image (base image + markups) as **PNG** or **JPEG** (size-efficient).

## 2) Solution structure (new .NET 10 solution)

Create a **new** solution folder, e.g. `AutomationScreenSuite.Net10/` with these projects:

1) `AutomationScreenCapture.Core` (Class Library, `net10.0-windows`)
   - Headless capture orchestration + Win32 interop abstractions
   - Image processing (BitmapSource-based)
   - Encoding/export helpers (PNG/JPEG)
   - DTOs/contracts (CaptureOptions, CaptureResult, DeskewResult, etc.)

2) `AutomationScreenCapture.Overlay` (WPF Class Library or WPF project, `net10.0-windows`)
   - **Selection overlay window** (WPF UI) used for region selection
   - Depends on Core; exported as an internal implementation detail behind Core’s capture service
   - Keeps the capture UI out of Core so Core remains testable and easier to reuse

3) `AutomationScreenStudio` (WPF App, `net10.0-windows`)
   - Menus/toolbar/status bar
   - Editor control: zoom/pan, markup tools, selection, resize handles
   - Calls AutomationScreenCapture.Core for capture + processing + export

**Why split Core vs Overlay?**
- Preserves current behavior (overlay exists), but keeps the API surface clean and improves maintainability.
- Overlay remains WPF/STA-only; Core can still be used by other apps (WPF) without forcing them to reference overlay UI directly.

## 3) Public API surface (Core library)

### 3.1 Capture contracts

- `CaptureOptions`
  - `bool IncludeCursor`
  - `byte DimOpacity` (overlay dim amount)
  - `bool CopyToClipboard`
  - `bool TreatClickAsCancel` (NEW: default **true**; if user clicks without dragging, cancel instead of 1×1 capture)
- `CaptureResult`
  - `bool IsCanceled`
  - `Int32Rect SelectedRegionVirtualPixels`
  - `BitmapSource? Image`

### 3.2 Capture service

- `IScreenCaptureService`
  - `Task<CaptureResult> CaptureRegionAsync(CaptureOptions? options = null, CancellationToken ct = default)`
- Default implementation in Core uses Overlay project internally to display region selection UI.

### 3.3 Imaging services

- `ImageProcessingService`
  - `BitmapSource ToGrayscale(BitmapSource source)`
  - `BitmapSource Invert(BitmapSource source)`
  - `BitmapSource Rotate(BitmapSource source, double degrees, bool expandToFit = true, Color? background = null)`
  - `BitmapSource Rotate90CW/CCW`, `Rotate45CW/CCW`
  - `BitmapSource Denoise(BitmapSource source, DenoiseStrength strength)`
  - `DeskewResult Deskew(BitmapSource source, DeskewOptions? options = null)`

- `ImageExportService`
  - `byte[] Encode(BitmapSource source, ImageExportOptions options)`
  - `long GetEncodedSizeBytes(BitmapSource source, ImageExportOptions options)`

## 4) Functional requirements (app + editor)

All behavior listed in the existing spec remains required. The following are **.NET 10 rewrite clarifications** and **parity guardrails**.

### A) Capture (virtual desktop, overlay, cancel)

- Must capture from the **Windows virtual desktop** (multi-monitor) and support negative virtual coordinates.
- Selection overlay:
  - Topmost, full-virtual-desktop coverage, crosshair cursor.
  - Dim background with transparent cutout over selection.
  - White dashed border around selection.
- Cancel:
  - `Esc` cancels capture.
  - NEW default: click without drag cancels (see `TreatClickAsCancel`).
- Hide/restore:
  - Studio hides before capture and restores after, preserving prior window state.
  - Bring-to-front toggle (Topmost true then false) retained for parity.

### B) Canvas, zoom, coordinate mapping

- ScrollViewer + zoom via ScaleTransform (LayoutTransform or RenderTransform).
- Coordinate mapping must use `TransformToVisual` (or equivalent) to avoid zoom/scroll mismatches.
- Zoom range: 25%–400%, ctrl+wheel zoom, fit-to-window (cap at <=100% by default).

### C) Markup tools (parity)

- Select, Line (shift snap), Arrow (shift snap), Rectangle, Rounded Rectangle, Ellipse, Text, Caption Bubble (speech/thought/callout).
- Selection rules:
  - Single selection.
  - Click empty space while selected = **deselect only** (does not start new item).
  - `Esc` clears selection; if bubble edit active, `Esc` cancels edit first.

### D) Caption bubbles (parity + fixes)

- New bubble shows placeholder text **"Double-click to edit"** in light gray.
- Bubble typing starts **only on double-click**, not on creation.
- Double-click editing must be true in-place edit: replace TextBlock with TextBox (no overlay/ghosting).
- When selected, changing style/tail/color/thickness updates the bubble immediately.
- IMPORTANT parity fix: bubble outline color/thickness must reflect selected color/thickness (not hard-coded).

### E) Image actions (parity)

- Grayscale, Invert, Rotate (45/90 presets in UI; arbitrary degrees in library), Deskew (<=45°), Denoise (median filter).
- All destructive transforms apply to WorkingImage and **clear markups**.

### F) Save/export (size-efficient + accurate reporting)

- Save output is a composite of base image + markups.
- Formats: PNG + JPEG.
- JPEG quality options: 60/75/85/95.
- Alpha optimization: Remove alpha if fully opaque; convert to Bgr24 when possible.
- Status bar must show:
  - pixel dimensions (WxH)
  - selected export format (PNG/JPEG + quality)
  - **estimated encoded bytes** for the current WorkingImage
  - after save: **actual bytes written**
- Improvement target (optional but recommended): encoded-size preview should support **composite preview** (base + markups) or clearly label that it is base-only.

## 5) Non-functional requirements (updated for .NET 10)

- Responsiveness:
  - Deskew/denoise/encode-size must run off UI thread (Task.Run + cancellation).
- Memory efficiency:
  - Use `ArrayPool<byte>` for temporary pixel buffers.
  - Use `Span<byte>` for pixel loops.
  - Avoid repeated full-frame conversions; normalize once per pipeline where feasible.
- Export fidelity:
  - Saved output must match on-screen composition.
  - Export must honor visible z-order (Canvas.ZIndex) or maintain explicit order consistent with selection bring-to-front.
- DPI:
  - Define output DPI behavior explicitly. Preferred: preserve source DPI when known; otherwise default 96.

## 6) UI/UX requirements (menus, toolbar, status bar)

- Menus: File/Edit/Image/View (as in current app).
- Toolbar:
  - Primary actions: Capture (camera), Save (optional), Clear Markups, Delete Selected.
  - Editing controls: Tool, Bubble Style, Tail Side, Color, Thickness.
  - View controls: Zoom (percent + presets and/or slider).
- Status bar:
  - Left: status messages
  - Right: image info (dimensions + export format + encoded size)

## 7) Data model and state

- `OriginalImage` vs `WorkingImage` retained.
- Markup model should be **model-first** (avoid storing mutable state in UI Tag where possible).
- Selection: single selection, with explicit handle overlay layer.

## 8) Implementation recommendations (use .NET 10 effectively)

- Pixel operations:
  - Use `Span<byte>` for loops and `ArrayPool<byte>` for buffers.
  - Consider coalescing repeated CopyPixels calls and reusing buffers between operations.
- Async processing:
  - Use CancellationToken to cancel stale "encoded size" calculations when WorkingImage changes rapidly.
- Capture pipeline:
  - Optional optimization: capture only the selected region rather than capturing full virtual desktop first, if parity is maintained.
- Editor rendering:
  - Keep TransformToVisual coordinate mapping.
  - Export should render with correct z-order and consistent DPI.

## 9) Feature parity checklist (carry-forward)

- The full parity checklist from the original spec remains applicable and should be used as acceptance criteria.
- Additional acceptance criteria for .NET 10 rewrite:
  - [ ] Click-without-drag cancels capture by default (TreatClickAsCancel=true).
  - [ ] Bubble outline respects selected color and thickness.
  - [ ] Export honors visible z-order (no mismatch between on-screen and saved).
