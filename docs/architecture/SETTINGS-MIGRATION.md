# Settings migration: JarWin storage to JarWin Core

## Current state (verified in the source)

JarWin currently has two independent settings implementations:

1. **Active JarWin settings**
   - Model and persistence: `src/JarWin.App/Services/Settings.cs`
   - Runtime consumers use `Settings.Current` (for example, `MainWindow.xaml.cs`).
   - File path: `%APPDATA%\\DynamicIsland\\settings.json`.
   - This model contains the existing user preferences and feature state used by the current UI.

2. **Core settings service**
   - Model: `Core/Configuration/AppSettings.cs`
   - Contract and implementation: `ISettingsService.cs`, `SettingsService.cs`
   - Registered by `AddJarWinCore()`.
   - File path: `%LOCALAPPDATA%\\JarWin\\settings.json`.
   - The current Core model only describes a small Appearance and Shell subset. The current MainWindow does not load or save its settings through `ISettingsService`.

These stores are **not interchangeable**. Switching to Core now would make the current UI start reading a different, incomplete settings file and could make existing user preferences appear to have been lost.

## Decision

Do not replace JarWin persistence during the current cleanup. Keep `Settings.Current` as the single active source of truth until the Core model, importer, and all runtime consumers are ready.

The migration should happen after the retained JarWin settings have been audited and before the independent module system starts relying on a public settings API.

## Required migration stages

### 1. Complete the settings inventory

- Keep only settings with an active feature or an explicit migration/compatibility purpose.
- Record each retained setting's owner, default, validation rules, and whether it is global or module-specific.
- Keep obsolete JSON keys in the one-time cleanup list until their removal has shipped and been verified.
- Do not infer that a property is dead from its absence in the settings page; check runtime references, serialization, restore paths, and tests.

### 2. Design the complete Core schema

Expand the Core schema before changing the storage location. It must represent every retained preference, not only theme and window dimensions.

Recommended shape:

- Core appearance and shell behavior.
- Windows integration and privacy preferences.
- Maintenance/update preferences.
- Namespaced module settings, each with its own schema version.
- Extension data for forward compatibility.

JARVIS settings should remain a separate domain and must not be mixed into generic Core preferences.

### 3. Add a one-time importer with rollback

- Read the existing `%APPDATA%\\DynamicIsland\\settings.json`.
- Map every retained field to the new versioned Core schema.
- Preserve unknown fields until their owner is identified.
- Write the new file atomically and create a backup of the source file before changing or retiring it.
- Record a migration marker only after the new file has been read back and validated.
- If import or validation fails, keep the old file untouched and continue using the old settings store.
- Test first-run, upgrade, malformed JSON, partial fields, and rollback scenarios.

### 4. Move runtime consumers through a compatibility layer

- Load Core settings before constructing the main window.
- Inject the settings service through Core DI.
- Introduce a temporary adapter/facade so the current feature code can migrate in controlled groups rather than in one risky rewrite.
- Move each service and UI area to the new API, then remove its old static-property access.
- Ensure background services and module processes use the same documented contracts.

### 5. Retire JarWin persistence only after proof

Remove the old serializer and `Settings.Current` only when:

- no runtime consumer reads or writes the old model;
- upgrade and rollback tests pass;
- all retained settings round-trip without value loss;
- module settings are namespaced and isolated;
- a real upgrade test confirms that existing user preferences survive.

## Cleanup already performed alongside this audit

The legacy `GlassOpacity`, character sketch/glow, old translation-target field, Gemini Live voice settings, and Claude/Codex hook event state are being retired from the active model. Their old JSON keys are explicitly removed during the next settings load/save cycle. The desktop-restore fields `TaskbarWasAutoHide` and `IconsWereVisible` remain active: they preserve the user's original taskbar and icon visibility choices so cleanup can restore them. The active language setting, chat provider, Home actions, and the separate glass-mode tint settings also remain.

The Core migration itself is intentionally not started yet: moving to the current incomplete Core schema would be unsafe.
