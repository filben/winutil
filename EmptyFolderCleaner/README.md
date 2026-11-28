# Empty Folder Cleaner

A small Windows utility that removes empty folders beneath a selected folder. It can be launched from the File Explorer right-click menu.

## Requirements

- Windows and the .NET 8 SDK to build.
- The .NET 8 Desktop Runtime to run the default, framework-dependent build.
- PowerShell to install the Explorer menu entry.

## Build

Open PowerShell in the project directory and run:

```powershell
dotnet publish .\EmptyFolderCleaner.csproj -c Release -o publish
```

This places the application and its dependencies in `publish`. Keep that directory together and in place after installing the menu entry.

## Install the Explorer menu

From the project directory, run:

```powershell
.\Install-ExplorerMenu.ps1
```

The installer registers **Remove empty subfolders** for the current Windows user; administrator rights are not required. Right-click a folder, or the background inside a folder, and select the command. On Windows 11, it may appear under **Show more options**.

The menu entry points to the executable at its current location. If you move the project, run the installer again from its new location. This installer uses the same menu entry as the earlier PowerShell version, so installing one replaces the other.

To remove the menu entry:

```powershell
.\Install-ExplorerMenu.ps1 -Uninstall
```

## How it works

After confirmation, the utility visits subfolders and deletes empty ones, starting with the deepest. This also removes parent folders that become empty. The selected starting folder is preserved. Junctions and symbolic links are skipped, and folders containing files or other entries are retained. The result dialog reports the number removed, elapsed time, and any issues encountered.

Deletion is permanent; folders are not sent to the Recycle Bin. The utility does not follow links, but changes made to the tree by other programs while it is running can affect the result.

## Run directly

Pass a folder path to the executable, using quotes if the path contains spaces:

```powershell
.\publish\EmptyFolderCleaner.exe "C:\Example Folder"
```

The application prompts for confirmation before deleting folders.
