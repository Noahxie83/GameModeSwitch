# GameModeSwitch backend

The WinForms frontend and backend share the internal `GameModeSwitchApp` namespace. Build on Windows with `src\build.ps1`. It compiles every top-level `src\*.cs` with the .NET Framework compiler. Keep C# 5 syntax and the existing framework references.

## Frontend flow

1. Create one `SwitchEngine(AppDomain.CurrentDomain.BaseDirectory)`. Call `engine.Config.Load()` for the v2 `AutoConfig`. Missing preferences return defaults. If reading fails, show the error, disable preference edits and Enable, and keep Restore available. After a failed save, reload before rendering.
2. Call `engine.LoadBackup()` and `engine.Scan(config)` for read-only refresh. A scan can throw if process enumeration fails. Keep recovery accessible independently. Never edit returned plans or backup data.
3. Gate Enable on `backup.CanEnable`, a readable proxy when managed, and a nonempty plan. Scan again just before confirmation. Show `scan.DisableProxy`, `scan.Proxy.GetSummaryText()`, and each PID in `scan.Included`. Explain the disconnect risk. Default to No. Pass that exact scan to `engine.Enable(scan, progress)` on confirmation.
4. Gate Restore on `backup.CanRestore`. Reload before confirming and show `backup.RestoreProxy` plus `RemainingApps` (`Name`, `ExecutablePath`, `LastError`). An empty plan can still finalize an interrupted backup. Default to No. Pass that exact backup to `engine.Restore(backup, progress)`. A different host, user or changed backup stops recovery.
5. Both operations are synchronous. Run one at a time off the UI thread, disable edits and prevent normal window closure until completion. The optional `Action<string>` runs on the caller thread. Marshal updates with `BeginInvoke`. Refresh both snapshots in a completion handler.

`OperationResult.Completed` means the enable pass finished or recovery was finalized. Check `HasIssues` separately for skips and warnings. Display `Message`. `ReportPath` is empty if no text report was saved. `engine.LatestReportPath()` returns the most recent text report or null. Use the refreshed backup state to decide which buttons to enable.

## Detection and preferences

- `scan.Groups` contains every `MatchedAppGroup`, including idle entries. Use `Entry.key/name/type/isCustom`, `Excluded`, `RunningCount`, `MainWindowCount`, `TrayOnlyCount` and `ExecutablePath`. The latter prefers a windowed process. `Processes` holds individual PID, path and window details. Tray-only means no detected main window. A scan skips unverifiable paths and processes outside the interactive session.
- `scan.Included` contains each selected PID once. Tray-only processes remain running. An identity mismatch yields `PidReusedSkipped`. A zero `startTimeUtcTicks` indicates unavailable start time. Name, session and path checks still apply.
- Set `config.excludeSystemProxy`, `config.closeTimeoutSeconds` (default 8), or `config.SetExcluded(entry.key, excluded)`, then call `engine.Config.Save(config)`. The legacy Parsec UI key maps to the Parsec group. Use `ProcessScanner.Candidates()` and `SafeCatalog.AddCustom(config, chosen)` for explicit user selections. Custom matching uses the full executable path stored by the v2 picker in `exePathContains`. Remove only custom entries and clear their exclusion before saving.

## Recovery semantics

`state\backup-latest.json` remains version 1. Missing is distinct from unreadable (`exists && !readable`, see `Error`). Pending or invalid backups block new Enable operations. The engine serializes writers, checks the prior revision and atomically commits the original snapshot with `systemProxy.restorePending` before any proxy write. Avoid concurrent external edits or running legacy scripts during an operation.

Restore checkpoints `systemProxy.proxyRestored`, each app’s `restoreResult` and prior failure details. A retry skips completed work. Only `ClosedGracefully` qualifies for restart. Missing or no-longer-approved paths require manual attention. An interrupted or unconfirmed close is reported for manual checking. Legacy snapshots can only restore the registry kinds they recorded. Reports and timestamped copies are secondary to the latest backup.

Windows compilation and runtime verification are pending. Check missing and malformed state, access-denied and interrupted writes, mixed registry kinds, duplicate PIDs across aliases, stale confirmations, and partial restore retries on Windows.
