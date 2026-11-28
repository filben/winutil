[CmdletBinding()]
param([switch] $Uninstall)

$exe = Join-Path $PSScriptRoot 'publish\EmptyFolderCleaner.exe'
if (-not $Uninstall -and -not (Test-Path -LiteralPath $exe -PathType Leaf)) {
    throw "Build the application first. Missing: $exe"
}

$keys = @(
    @{ Path = 'HKCU:\Software\Classes\Directory\shell\RemoveEmptySubfolders'; Argument = '%1' },
    @{ Path = 'HKCU:\Software\Classes\Directory\Background\shell\RemoveEmptySubfolders'; Argument = '%V' }
)
foreach ($entry in $keys) {
    if ($Uninstall) {
        Remove-Item -LiteralPath $entry.Path -Recurse -Force -ErrorAction SilentlyContinue
    } else {
        $command = Join-Path $entry.Path 'command'
        New-Item -Path $command -Force | Out-Null
        Set-ItemProperty -LiteralPath $entry.Path -Name '(default)' -Value 'Remove empty subfolders'
        Set-ItemProperty -LiteralPath $command -Name '(default)' -Value "`"$exe`" `"$($entry.Argument)`""
    }
}
if ($Uninstall) { 'Explorer menu removed.' } else { 'Explorer menu installed for the current user.' }
