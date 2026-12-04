# JarWin Core Foundation Migration

This document records the first code migration from the original `JarWin` repository into the Atoll-based application.

## Destination

The Atoll application remains the executable WPF shell and keeps its existing `DynamicIsland` root namespace, window, XAML, visual components, and Atoll-specific services.

Migrated Core foundation code is isolated under `src/JarWin.Atoll/JarWin/` and keeps the `JarWin.*` namespaces. This prevents collisions with the existing `DynamicIsland.Services.Settings`, `DynamicIsland.Services.Log`, and `DynamicIsland.Services.Theme` implementations.

## Migrated implementation

- `JarWin.Configuration`: schema-versioned application settings, async settings contract, atomic JSON writes, backup recovery, unknown-field preservation.
- `JarWin.Logging`: Serilog rolling file logger under `%LOCALAPPDATA%\JarWin\Logs`.
- `JarWin.Platform`: Windows environment and administrator-state detection.
- `JarWin.Platform.Diagnostics`: operating-system, architecture, elevation, and LocalAppData read/write diagnostics.
- `JarWin.Platform.SystemStateBackup`: capture-once storage for original system values, with schema validation and atomic writes.
- `JarWin.Navigation`: view-model navigation contract and minimal implementation.
- `JarWin.Theming`: application-resource theme application based on JarWin appearance settings.
- `JarWin.DependencyInjection`: `AddJarWinFoundation()` registration extension.

## Existing Atoll services deliberately retained

The existing Atoll services are not replaced or deleted:

- `DynamicIsland.Services.Settings` remains the persistence layer for the currently shipped Atoll controls, widgets, preferences, and encrypted provider key.
- `DynamicIsland.Services.Log` remains the existing Atoll diagnostic log and secret-redaction mechanism.
- `DynamicIsland.Services.Theme` remains the theme engine for the current Atoll visual system.
- `DynamicIsland.Services.Native` remains the existing native interop surface.

The new JarWin services are a separate Core foundation. They must be integrated into application startup and feature-by-feature before any existing Atoll service is retired. Do not run both settings systems against the same file: the new service uses `%LOCALAPPDATA%\JarWin\settings.json`; Atoll's current settings file remains separate.

## Not migrated as executable code

The source repository contains architectural specifications for the future module system, module lifecycle, permissions, module communication, event bus, task/resource managers, notifications, capability discovery, and JARVIS IPC. These are not complete executable implementations in the source tree and are therefore not represented as copied runtime code in this migration.

The original JarWin shell, Dashboard, Settings pages, styles, and App startup were not copied over the Atoll UI. The Atoll application entry point and project configuration were retained; only required package references were added.

## Integration status

The foundation is present as a parallel service layer. `AddJarWinFoundation()` is available for the controlled startup integration step. It is intentionally not invoked automatically yet, so the running Atoll application continues to use its current service lifecycle until a dedicated integration change is tested.
