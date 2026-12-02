# Original Atoll pattern porting

This project studies and ports selected technical components from the original Atoll source. It is not a copy of the complete Atoll application.

## Source of truth

- Original repository: https://github.com/Fuwni/dynamic-island-windows
- Source branch: `main`
- Target repository: https://github.com/JarWin-on/JarWin.Atoll
- Target branch: `master`

## Components ported from original source

| Target file | Original source | Original blob |
|---|---|---|
| `src/JarWin.Atoll/Views/RubberStack.cs` | `Views/RubberStack.cs` | `3dacd49434d13e2d2ca9bcbaa7433ba2aa2ae484` |
| `src/JarWin.Atoll/Views/GlassEffect.cs` | `Views/GlassEffect.cs` | `5e5f0352a71d78bd3b24e1c84956dd5bc986e533` |
| `src/JarWin.Atoll/Views/ChromaticEffect.cs` | `Views/ChromaticEffect.cs` | `1b885349d1035cfcca51e37c37fa6051b42ec4fb` |
| `src/JarWin.Atoll/Services/Spring.cs` | `Services/Spring.cs` | `51217465f2aa825f7cbda889e7e7c19c1af9c9c6` |
| `src/JarWin.Atoll/Services/CaptureService.cs` | `Services/CaptureService.cs` — `CaptureSmall` implementation | `ba6149cd5fe5d71f21a326fbcca1aac514f23d9a` |
| `src/JarWin.Atoll/Services/MagCapture.cs` | `Services/MagCapture.cs` | `ccea761774bab97d45546cd425ca8a01883b38a4` |
| `src/JarWin.Atoll/Services/MagNative.cs` | Magnification API declarations in `Services/Native.cs` | `e6a4b6a84a2fc074f2d036f84d51da72ba6aa5f0` |

`Motion.cs` remains a small target-side compatibility adapter for the original `Motion.Reduced` contract. The original component implementations retain their algorithms; namespaces and logging are adapted where required. The Magnification crash-guard files are stored under `%LOCALAPPDATA%\\JarWin\\Atoll`, not the original Atoll application directory.

## Current glass integration

The target now uses a connected, adapted Frost/lens pipeline:

- The desktop capture rectangle includes a 28-DIP margin around the island.
- `MagCapture` is the preferred capture path. It runs its Magnification host on a dedicated STA dispatcher thread and excludes only the island HWND from the captured image, leaving the island available to normal screenshots and recordings.
- If the Magnification API fails or is unavailable on a Windows build, the original Atoll-style reusable GDI capture service is used as a fallback.
- `BackdropBlurHost` contains two blurred image layers; the incoming layer fades over the previous frame.
- `BackdropLensImage` uses the original `GlassEffect` HLSL shader. Its input is a live visual brush of the blurred layers, and its clear sampler is the sharp captured frame.
- The lens uses the original rounded-rectangle SDF, edge refraction, chromatic fringe, tint and directional rim-light shader.
- Captures are hashed; unchanged frames are not re-presented, and the cadence slows to 600 ms after ten unchanged frames. Expanded or dragged states capture at 50 ms; the folded state normally captures at 220 ms.
- The capture origin is retained and a shared translation offset compensates for island movement. Frames are hidden when the 28-DIP captured margin no longer covers the island. A size-generation check discards captures made against an obsolete island size.
- The CPU rim-refraction imitation has been removed. If the shader cannot compile, the UI retains the blurred frost layer without pretending that the fallback is the original lens.

### Glass behavior not yet identical to original Atoll

The target has not yet ported the entire original `MainWindow.Glass.cs` worker state machine verbatim. In particular, it does not yet have the original three-slot free/pending frame queue, worker-generation cancellation, variable-size move-margin capture, per-layer stationary-frame metadata, or the original reusable `WriteableBitmap` presentation buffers. The target uses a single-flight asynchronous capture task, a size-generation guard, one shared stationary-offset transform, reusable capture buffers, hash-based frame suppression, and two WPF image layers. These are deliberate compatibility adaptations, not a claim of byte-for-byte subsystem parity.

## Cursor reach and animation integration

- The target uses the original lead/body spring model: a fast lead vector reaches toward the nearest rounded-outline point while a slower body spring follows 42% of the movement.
- The original smoothstep reach falloff, 170-DIP interaction range, 20-DIP maximum pull, and bell-shaped `FlowGeometry` deformation are ported into `MainWindow.xaml.cs`.
- `SpringAnimator` now delegates integration to the original `Services/Spring.cs` implementation, retaining the target's WPF dispatcher scheduling.
- The original chromatic transition effect is used for expand/collapse transitions. The WPF spring adapter delegates to the original spring integrator and snaps transitions when Windows reduced-motion is enabled; Frost frame cross-fades also respect that preference.
- The original `RubberStack` component is present in the expanded navigation and is fed WPF `RadioButton` controls (which derive from `ToggleButton`).

## Remaining validation

The following must still be verified on Windows before calling the port complete:

1. Build the project and resolve any compile/XAML issues found by the actual WPF toolchain.
2. Confirm Magnification API behavior on supported Windows builds, including crash-guard recovery and the GDI fallback.
3. Check shader compilation and rendered refraction at multiple DPI scales and across monitor boundaries.
4. Check capture behavior while the island moves, resizes and expands; verify that the backdrop stays aligned.
5. Check reduced-motion behavior, touch manipulation, tab selection and tab dragging.
6. Compare the rendered result and interaction timing directly against the original Atoll application.

**Build verification:** the Windows GitHub Actions workflow completed successfully with .NET 10 on commit `28eaa1f76844d9a02096e543d018908ffe5e1063`. This confirms compilation, not runtime behavior. The Magnification API, rendered shader, DPI/multi-monitor behavior, touch input and visual parity still require testing on an actual Windows desktop.
