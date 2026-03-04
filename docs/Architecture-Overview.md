# Architecture Overview

This solution is split into three projects with clear boundaries for capture, overlay UX, and editing/export.

## High-Level Diagram

```text
┌───────────────────────────────┐
│ AutomationScreenStudio (WPF)  │
│ - Main window / toolbar       │
│ - EditorControl               │
│ - Markup tools + undo/redo    │
└───────────────┬───────────────┘
                │ uses
                ▼
┌───────────────────────────────┐
│ AutomationScreenCapture.Core  │
│ - Capture contracts/services  │
│ - Win32 virtual desktop grab  │
│ - Imaging + export services   │
│ - Composite renderer          │
└───────────────┬───────────────┘
                │ region selection via IRegionSelector
                ▼
┌───────────────────────────────┐
│ AutomationScreenCapture.Overlay│
│ - Full-screen selection window │
│ - Multi-monitor + DPI mapping  │
└───────────────────────────────┘
```

## Primary Workflow

```text
Capture command
  -> OverlayRegionSelector (overlay window)
  -> RegionSelectionResult (virtual pixel rect)
  -> VirtualDesktopCapture (GDI pixel capture)
  -> CaptureResult(BitmapSource)
  -> EditorControl shows WorkingImage
  -> User adds/edits markups (retained visuals)
  -> CompositeRenderService merges image + markups
  -> ImageExportService encodes PNG/JPEG
```

## Project Responsibilities

## `AutomationScreenCapture.Core`
- Owns stable contracts (`IScreenCaptureService`, capture/imaging/export DTOs).
- Captures pixels from virtual desktop (including negative virtual coordinates).
- Performs image operations (grayscale, invert, rotate, denoise, deskew contract).
- Composites markups and encodes export output.

## `AutomationScreenCapture.Overlay`
- Owns region-selection UI implementation.
- Handles full virtual desktop overlay placement and input flow.
- Returns selected region in virtual desktop pixel coordinates.

## `AutomationScreenStudio`
- Application shell and tool workflows.
- Image viewport (`EditorControl`) with zoom/pan and coordinate conversion.
- Retained-mode markup renderer, selection handles, inline text edit.
- Undo/redo, image action orchestration, export command flow.

## Key Classes (Top 10)

1. `MainViewModel` (Studio): command orchestration, busy state, image actions, export, undo/redo integration.
2. `EditorControl` (Studio): zoom/pan viewport, markup interaction, style application, inline text edit.
3. `MarkupRenderer` (Studio): incremental retained redraw of markups.
4. `SelectionAdorner` (Studio): selection visuals and handle hit-testing.
5. `ScreenCaptureService` (Core): capture pipeline coordinator (select region -> capture pixels -> result).
6. `VirtualDesktopCapture` (Core): low-level GDI screen capture and optional cursor draw.
7. `OverlayRegionSelector` (Overlay): bridge between Core selector contract and overlay window UX.
8. `RegionSelectionWindow` (Overlay): full-screen transparent selection UI over virtual desktop.
9. `CompositeRenderService` (Core): renders final bitmap from base image + markup DTOs.
10. `ImageExportService` (Core): encodes PNG/JPEG and estimates encoded output size.

## Design Notes

- Markup geometry is stored in image pixel coordinates for stable export fidelity.
- Overlay selection and capture operate in virtual desktop pixel space, including negative coordinates.
- Export is model-based (not visual snapshot), so selection adorners/editor UI are excluded from saved output.
- Studio keeps `OriginalImage` and `WorkingImage` frozen where possible for thread-safe handoff.
