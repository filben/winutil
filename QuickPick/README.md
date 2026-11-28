# QuickPick

QuickPick is a portable Windows launcher. It indexes Start menu shortcuts and scans folders you add for executables. Search results show app icons and rank frequently launched apps higher within the same match type.

## Build

On Windows 11, open PowerShell in the project root and run:

```powershell
.\build.ps1
```

The script uses the C# compiler included with Windows .NET Framework. It builds `bin\QuickPick.exe` from `src\QuickPick.cs` without NuGet packages or a separate SDK. Exit any running copy of QuickPick before rebuilding over it.

## Run

Run `bin\QuickPick.exe` or copy it to a writable folder. Press **Alt+Space**, type part of an app name, use the arrows to move through results, and press **Enter** to launch. **Esc** hides the panel. **Down** on an empty query shows recent launches.

Use the tray menu to add catalog folders, rescan, switch between **Alt+Space**, **Ctrl+Space**, and **Win+\**, or exit. QuickPick stores its settings and launch history next to the executable in `QuickPick.settings.xml`.
