[README.md](https://github.com/user-attachments/files/26466316/README.md)
# PCaffeinated

A lightweight Windows system-tray utility that prevents your PC from sleeping.
Runs silently in the background — no persistent window, no taskbar entry.

---

## What it does

- **Prevents system sleep** — always active while the app is running.
- **Prevents display sleep** — on by default; toggle in the settings dialog.
- **Prevents sleep when the lid is closed** — optional; requires Administrator.
- **Single instance** — launching a second copy while one is running is a no-op.
- On exit, all original power settings are restored automatically.

---

## Requirements

| | |
|---|---|
| OS | Windows 10 or Windows 11 (x64) |
| Runtime | None — self-contained (.NET 8 bundled inside the exe) |
| Admin rights | Optional. Required only for the "prevent sleep on lid close" toggle |

---

## How to build

**Prerequisite:** [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

```powershell
cd PCaffeinated-1.0.0
dotnet publish pcaffeinated.csproj -c Release -r win-x64 --self-contained true
```

Output: `bin\Release\net8.0-windows\win-x64\publish\pcaffeinated.exe`

---

## How to use

1. Double-click `pcaffeinated.exe`. No installation needed.
2. A coffee-cup icon appears in the system tray (bottom-right).
3. **Left-click** the tray icon to open Settings.
4. In Settings:
   - **Prevent display from sleeping** — keeps the screen on (on by default).
   - **Prevent sleep when lid is closed** — greyed out unless running as admin.
   - **OK** applies changes. **Cancel** (or clicking outside) discards them.
5. **Right-click** the tray icon for the context menu (Settings / Exit).
6. The tooltip shows what's active: `PCaffeinated — system + display awake`.

To use the lid-close feature, right-click the exe → **Run as administrator**.

---

## How to run the tests

Publish the app first (the process tests launch the real exe), then:

```powershell
cd PCaffeinated.Tests
dotnet test
```

> Do not run the tests while PCaffeinated is already running — an active instance holds the mutex and will cause the process-level tests to fail.

### What the tests cover

| Test | Category | Checks |
|---|---|---|
| `IconFile_Exists` | Assets | `assets/PCaffeinated-logo.ico` is on disk |
| `IconFile_IsNonZero` | Assets | Icon file is not empty |
| `IconFile_HasValidIcoMagicBytes` | Assets | First 4 bytes match ICO format (`00 00 01 00`) |
| `PublishedExe_Exists` | Build | `publish/pcaffeinated.exe` exists |
| `PublishedExe_IsNonZero` | Build | Published exe is not empty |
| `App_StartsAndRemainsRunning` | Process | App doesn't exit within 2 s of launch |
| `SecondInstance_ExitsImmediately_WhenFirstIsRunning` | Process | Second launch exits within 3 s (single-instance mutex) |
| `App_ExitsCleanly_WhenKilled` | Process | Process terminates within 5 s after `Kill()` |

---

## Repo structure

```
PCaffeinated/
├── PCaffeinated.sln                # Solution — links app and test projects
├── .gitignore
├── PCaffeinated-1.0.0/             # App project
│   ├── Program.cs                  # All application logic (single file)
│   ├── pcaffeinated.csproj         # Build configuration and metadata
│   ├── assets/
│   │   ├── PCaffeinated-logo.png   # Source image (original, 1024×1024)
│   │   └── PCaffeinated-logo.ico   # Compiled icon embedded into the exe
│   ├── desktop.ini                 # Applies the custom icon to this folder in Explorer
│   └── bin/                        # Generated — do not edit
│       └── Release/net8.0-windows/win-x64/publish/
│           └── pcaffeinated.exe    # Distributable output
└── PCaffeinated.Tests/             # Test project (sibling to app)
    ├── PCaffeinated.Tests.csproj   # xUnit, net8.0-windows
    └── ProcessTests.cs             # 8 black-box tests (assets, build, process)
```

### Key file responsibilities

| File | Responsibility |
|---|---|
| `Program.cs` | Everything: P/Invoke declarations, power management logic, WinForms UI, tray icon, event handlers. Single static `Main()`. |
| `pcaffeinated.csproj` | Target framework, assembly metadata, and icon path. |
| `assets/PCaffeinated-logo.ico` | Embedded into the exe at build time via `<ApplicationIcon>`. Also referenced by `desktop.ini` for the folder icon in Explorer. |
| `desktop.ini` | Windows shell file that tells Explorer to show the custom icon on this folder. Requires the folder to have the `ReadOnly` attribute set. |
| `PCaffeinated.sln` | Ties both projects together so `dotnet build`/`dotnet test` work from the repo root. |
| `ProcessTests.cs` | Black-box tests that launch the real exe as a subprocess. Does not reference `Program.cs` — tests behavior through process lifecycle only. |

---

## Manual test checklist

For UI behaviors that can't be automated without a UI framework:

- [ ] Tray icon appears; tooltip reads `PCaffeinated — system + display awake` on first launch.
- [ ] Settings dialog opens centered, with the display toggle already active (blue).
- [ ] Lid toggle is greyed out without admin; enabled with admin.
- [ ] Clicking outside the dialog closes it without saving.
- [ ] Tooltip updates correctly as toggles are enabled/disabled.
- [ ] Exit confirmation defaults to "No"; clicking "Yes" removes the tray icon cleanly.
- [ ] Launching a second copy produces no second tray icon.
