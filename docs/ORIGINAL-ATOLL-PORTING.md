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

The target now has an Atoll-derived Frost pipeline integrated into the WPF shell:

- `MagCapture` is the preferred capture path. Its Magnification host runs on a dedicated STA dispatcher thread and excludes the island HWND from the sampled image.
- `CaptureService.CaptureSmall` is the GDI fallback, using a reusable 32-bit bitmap and HALFTONE stretching. If Magnification is unavailable, the target applies `WDA_EXCLUDEFROMCAPTURE` so GDI does not photograph the island itself; in that fallback case the island is also omitted from external screenshots/recordings, as in Atoll's capture-exclusion mode.
- A dedicated below-normal-priority worker owns the capture loop; screen capture does not run on the WPF dispatcher.
- Three reusable frame slots are used with a free queue and a single pending slot. Newer frames replace stale pending frames, and the UI receives only the newest available frame.
- The worker uses size/generation checks, sampled frame signatures, unchanged-frame suppression, and adaptive intervals (50 ms while expanded/dragged, 220 ms folded, 600 ms after ten unchanged grabs; Magnification is rate-limited to at least 125 ms).
- Two reusable `WriteableBitmap` layers receive frames and cross-fade in the expanded state. Reduced-motion mode skips the fade.
- The original `GlassEffect` HLSL shader is used when D3D shader compilation succeeds. It samples the blurred visual and the sharp frame for rounded-rectangle SDF refraction, chromatic fringe, tint and directional rim light.
- `LiquidGlassRefraction` ports Atoll's CPU refraction fallback for systems where the shader cannot be compiled.
- The captured screen rectangle is retained with each frame. The image is translated to compensate for island movement and hidden when the current island bounds are no longer covered by that frame. The capture band grows symmetrically from 28 DIP to 96 DIP while directly dragging the island.
- The worker is stopped before Magnification shutdown; timed-out Magnification buffers are not recycled until the callback has completed.

### Remaining differences from original Atoll

The target is not yet a byte-for-byte port of the original 906-line `MainWindow.Glass.cs` and 246-line `MainWindow.LiquidGlass.cs`. The following original behaviors remain to be adapted:

1. The original pre-capture path before an expand/resize animation, so the new glass area is covered before the island grows. The target waits for the new size generation to settle before presenting a matching frame.
2. The original asymmetric move capture geometry (including the dynamically chosen area above the island), per-layer screen-position/size metadata, and Canvas placement model. The target uses a symmetric 96-DIP drag band and a shared placement transform.
3. The full adaptive glass-fill/tint system, including backdrop brightness measurement, light/dark theme response, and the original Liquid/Matte/Clear scene settings. JarWin.Atoll currently has one product-defined glass appearance, not Atoll's settings UI.
4. The original NVIDIA recorder detection and user-configurable `WDA_EXCLUDEFROMCAPTURE` behavior. The target currently enables exclusion only when Magnification fails and GDI fallback is required; it has no user-facing capture-visibility setting.

The target keeps JarWin's own shell composition and does not import Atoll-only product features such as its music player, weather, AI chat, settings pages, aura, or audio-reactive drips.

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

**Build verification:** the last recorded successful Windows GitHub Actions build is commit `28eaa1f76844d9a02096e543d018908ffe5e1063` (run 11). The Frost worker, CPU fallback, moving capture band and subsequent integration changes were committed after that run and have not yet been compiled by CI. A local `dotnet` SDK is not available in this editing environment, so current compilation is not confirmed. Magnification API, rendered shader, DPI/multi-monitor behavior, touch input and visual parity also require testing on an actual Windows desktop.
