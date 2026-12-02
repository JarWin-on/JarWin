# Original Atoll pattern porting

This branch is based on the original Atoll source repository, not visual re-creations.

## Source of truth

- Original repository: https://github.com/Fuwni/dynamic-island-windows
- Source branch: `main`
- Target repository: https://github.com/JarWin-on/JarWin.Atoll
- Target branch: `port/original-atoll-patterns`

## Components already ported from original source

| Target file | Original source | Original blob |
|---|---|---|
| `src/JarWin.Atoll/Views/RubberStack.cs` | `Views/RubberStack.cs` | `3dacd49434d13e2d2ca9bcbaa7433ba2aa2ae484` |
| `src/JarWin.Atoll/Views/GlassEffect.cs` | `Views/GlassEffect.cs` | `5e5f0352a71d78bd3b24e1c84956dd5bc986e533` |
| `src/JarWin.Atoll/Views/ChromaticEffect.cs` | `Views/ChromaticEffect.cs` | `1b885349d1035cfcca51e37c37fa6051b42ec4fb` |
| `src/JarWin.Atoll/Services/Spring.cs` | `Services/Spring.cs` | `51217465f2aa825f7cbda889e7e7c19c1af9c9c6` |

`Motion.cs` is a small target-side compatibility adapter for the original `Motion.Reduced` contract. The original component implementations retain their algorithms; only namespaces are adapted.

## Findings from source inspection

### Glass and liquid lens

- `MainWindow.Glass.cs`: asynchronous background capture loop, triple-buffered frame handoff, capture cadence based on island state, frame hashing, stationary-backdrop compensation while the island moves, cross-fading between two bitmap layers, and capture exclusion.
- `MainWindow.LiquidGlass.cs`: original liquid-glass tint logic, shader configuration, lens geometry and CPU fallback refraction.
- `Views/GlassEffect.cs`: D3D-compiled HLSL pixel shader. It samples both a blurred input and a sharper image, computes a rounded-rectangle signed-distance field, bends the image near the rim, adds a restrained chromatic fringe, tint and directional rim light.
- `Services/CaptureService.cs`: reduced-resolution GDI capture using a reusable bitmap and `StretchBlt(HALFTONE)`.
- `Services/MagCapture.cs` and Magnification declarations in `Services/Native.cs`: capture the desktop while excluding only the island, so the island can remain visible to recording and screenshots.
- `MainWindow.xaml`: the original glass layer stack is `FrostHost → FrostLens → FrostClip → FrostBlur → FrostPics`, with two image layers for frame transitions.

### Cursor reach and shape deformation

- `MainWindow.Liquid.cs`: separate lead-point and body springs; the nearest point of the rounded outline reaches toward the cursor while the rest of the island follows more slowly.
- The same file contains the original rounded-pill geometry, liquid outline wave, edge ripple and spring-based position/lean handling.
- `Services/Spring.cs`: semi-implicit Euler integration with small substeps, settling thresholds and snap support.

### RubberStack

- `Views/RubberStack.cs`: two independently tuned edge springs, direction-aware stretching, area-preserving thickness, icon pop, orientation support, drag resistance beyond the first/last tab, and nearest-tab release with a small throw bias.
- The original component expects WPF toggle buttons and respects Windows reduced-motion settings.

## Important difference from the previous approximation

The previous target implementation used a periodic single-rectangle capture and a hand-written CPU rim distortion. That is not the original Atoll glass pipeline. The original shader and spring/tab components have now been brought over, but the original glass capture pipeline is **not yet integrated**. Do not describe the target glass as Atoll-equivalent until the capture loop, image layers, exclusion path, positioning compensation and shader are wired together and tested.

## Next implementation order

1. Integrate the original glass capture pipeline and its native dependencies as a cohesive subsystem; do not extend the old periodic capture approximation.
2. Replace the target cursor-reach approximation with the original lead/body spring model and outline geometry, adapting only the window-specific coordinate plumbing.
3. Reconcile drag/touch handling with the original interaction state machine without changing the approved visual composition.
4. Build and test on Windows: shader compilation/fallback, capture exclusion, multi-monitor/DPI, drag movement, reduced-motion mode, tab selection and tab drag.
5. Only after validation decide whether to remove the obsolete target capture implementation.

No Windows build or runtime test has been claimed from this branch yet.
