# Original Atoll pattern porting

This project studies and ports selected technical components from the original Atoll source. It is not a copy of the complete Atoll application.

## Source of truth

- Original repository: https://github.com/Fuwni/dynamic-island-windows
- Source branch: `main`
- Target repository: https://github.com/JarWin-on/JarWin.Atoll
- Target branch: `master`

## Components already ported from original source

| Target file | Original source | Original blob |
|---|---|---|
| `src/JarWin.Atoll/Views/RubberStack.cs` | `Views/RubberStack.cs` | `3dacd49434d13e2d2ca9bcbaa7433ba2aa2ae484` |
| `src/JarWin.Atoll/Views/GlassEffect.cs` | `Views/GlassEffect.cs` | `5e5f0352a71d78bd3b24e1c84956dd5bc986e533` |
| `src/JarWin.Atoll/Views/ChromaticEffect.cs` | `Views/ChromaticEffect.cs` | `1b885349d1035cfcca51e37c37fa6051b42ec4fb` |
| `src/JarWin.Atoll/Services/Spring.cs` | `Services/Spring.cs` | `51217465f2aa825f7cbda889e7e7c19c1af9c9c6` |
| `src/JarWin.Atoll/Services/CaptureService.cs` | `Services/CaptureService.cs` — `CaptureSmall` implementation | `ba6149cd5fe5d71f21a326fbcca1aac514f23d9a` |

`Motion.cs` is a small target-side compatibility adapter for the original `Motion.Reduced` contract. The original component implementations retain their algorithms; namespaces are adapted where required.

## Glass pipeline findings

The original Atoll glass system is a coordinated subsystem, not a single blur effect:

- `MainWindow.Glass.cs`: asynchronous capture loop, triple-buffer frame handoff, capture cadence based on island state, frame hashing, stationary-backdrop compensation while the island moves, cross-fading between two bitmap layers, and capture exclusion.
- `MainWindow.LiquidGlass.cs`: liquid-glass tint logic, shader configuration, lens geometry and CPU fallback refraction.
- `Views/GlassEffect.cs`: D3D-compiled HLSL pixel shader sampling both blurred and sharp images; rounded-rectangle signed-distance field; rim refraction, chromatic fringe, tint and directional rim light.
- `Services/CaptureService.cs`: reduced-resolution GDI capture using a reusable bitmap and `StretchBlt(HALFTONE)`.
- `Services/MagCapture.cs` and Magnification API declarations in `Services/Native.cs`: capture the desktop while excluding only the island, allowing it to remain visible to screen recording and screenshots.
- Original XAML layer stack: `FrostHost → FrostLens → FrostClip → FrostBlur → FrostPics`, with two image layers for frame transitions.

### Current target status

The reusable reduced-resolution capture implementation has now been ported into `Services/CaptureService.cs`. The existing `DesktopGlassCapture` adapter uses it instead of allocating a new GDI bitmap for every frame.

The adapter still retains the previous CPU rim-distortion step for compatibility. That distortion is **not** the original Atoll shader. The target XAML and window code now have two backdrop image layers with a short cross-fade handoff, following one part of Atoll's presentation strategy. However, the current capture still covers only the island rectangle; the full Frost margin/lens composition is not connected. The original worker capture loop, triple-buffer frame handoff, frame hashing/cadence, moving-window compensation, and Magnification API exclusion are not yet integrated. Do not describe the current glass as equivalent to original Atoll.

## Cursor reach and shape deformation findings

- `MainWindow.Liquid.cs`: separate lead-point and body springs; the nearest point of the rounded outline reaches toward the cursor while the rest of the island follows more slowly.
- The same source contains the original rounded-pill geometry, liquid outline wave, edge ripple and spring-based position/lean handling.
- `Services/Spring.cs`: semi-implicit Euler integration with small substeps, settling thresholds and snap support.

## RubberStack findings

- `Views/RubberStack.cs`: two independently tuned edge springs, direction-aware stretching, area-preserving thickness, icon pop, orientation support, drag resistance beyond the first/last tab, and nearest-tab release with a small throw bias.
- The original component expects WPF toggle buttons and respects Windows reduced-motion settings.

## Remaining implementation order

1. Port and integrate the original dual-image glass pipeline as one subsystem, including `MagCapture`, native declarations, frame loop, Frost margin/lens composition, positioning compensation, and XAML layers. The two target image layers currently provide only the basic cross-fade handoff.
2. Replace the target cursor-reach approximation with the original lead/body spring model and outline geometry, adapting only window-specific coordinate plumbing.
3. Reconcile drag/touch handling with the original interaction state machine without changing the approved visual composition.
4. Integrate and validate original `RubberStack` behavior with the target navigation controls.
5. Build and test on Windows: shader compilation/fallback, capture exclusion, multi-monitor/DPI, drag movement, reduced-motion mode, tab selection and tab drag.

No Windows build or runtime test has been performed or claimed in this porting step.
