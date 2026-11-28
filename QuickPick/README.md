# QuickPick

Run QuickPick.exe from a writable folder. Windows 11 includes the required .NET Framework.
Press Alt+Space to toggle the launcher, type part of an app name, use the arrows to select a result, and press Enter to open it. Escape hides the panel. Down with an empty query shows recent launches.

Right-click the tray icon for Catalog folders, Rescan catalog, Shortcut key (Alt+Space, Ctrl+Space, or Win+\), or Exit. Results show Windows icons for executables and shortcuts. QuickPick indexes Start menu shortcuts and recursively discovers EXEs in folders you add. It stores settings and launch history next to the executable.

## Rebuild

From PowerShell in this folder on Windows:

    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /out:QuickPick.exe QuickPick.cs


