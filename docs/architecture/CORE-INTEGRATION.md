# Core integration in JarWin.App

This document records the first integration of the approved JarWin Core foundation into the JarWin-based application.

## Source of truth

The source implementation and architecture were taken from the `JarWin-on/JarWin` repository, branch `main`. The JarWin application remains the product shell and visual foundation.

## Imported implementation

The source files are preserved under `src/JarWin.App/Core/` and retain their original `JarWin.*` namespaces:

- `Configuration`: versioned JSON settings model, asynchronous settings service, atomic writes and backup recovery.
- `Logging`: Serilog file logger configuration.
- `Navigation`: navigation contract, item model and navigation service.
- `Platform`: Windows environment abstraction and implementation.
- `Platform/Diagnostics`: Windows and file-system diagnostics.
- `Platform/SystemStateBackup`: capture-once backup of original system values.
- `Theming`: Core appearance theme service.

The JarWin application now creates a dependency-injection service provider during startup and registers these Core services through `AddJarWinCore()`.

## Existing JarWin services intentionally retained

The existing `DynamicIsland.Services.Settings`, `Log`, `Theme` and `Native` classes were not overwritten or renamed. They are currently used by the JarWin shell and its existing feature code. Their gradual consolidation with Core is a separate integration task; replacing them wholesale would risk breaking persisted settings, theme resources, Win32 call sites and startup behavior.

The existing JarWin settings model remains the active persistence path for the current shell. The imported `JarWin.Configuration.SettingsService` is registered as a Core service but is not yet substituted for `DynamicIsland.Services.Settings`.

## Architecture specifications

The following documents are imported as the architectural reference set:

- `ARCHITECTURE.md`
- `MODULES.md`
- `TASKS.md`
- `UI_DESIGN.md`

They describe approved direction and planned interfaces. Their presence does not mean every planned subsystem is implemented.

## Not yet implemented as runtime systems

The following remain design requirements and must not be represented as finished code merely because they are documented:

- Core module catalog and package loader
- Module API, Module Context and Module Manager
- Module UI registration API
- Module settings API
- Permission and capability-discovery systems
- Module-to-module communication and event bus
- Task and resource managers
- Notification service
- Separate JARVIS process and IPC protocol
- Independent Widgets and VPN modules

These systems require their own contracts, lifecycle, security model, tests and integration work. They are not fabricated as empty classes or placeholder folders.

## Build and validation

The GitHub Actions Windows build is the authoritative compile check for this integration. A successful CI build does not replace launching the application on Windows and manually checking startup, settings persistence, visual appearance and existing JarWin features.
