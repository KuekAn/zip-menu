# Adds a "Zip" submenu to the right-click menu for the current user. No admin needed.
# Copies itself to %USERPROFILE%\ZipMenu, builds ZipMenu.exe there with the C# compiler
# that ships with Windows, then registers the menu. Undo with uninstall.cmd.
# Windows only places an entry between Open and WinRAR when it is registered per file
# type, so every known type gets one. A single fallback covers folders and other files.
# If a newly installed file type shows Zip lower down, run this script again.
param([ValidateSet('Ask', 'Yes', 'No')][string]$ClassicMenu = 'Ask')
$ErrorActionPreference = 'Stop'

$release = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction SilentlyContinue).Release
if (-not $release -or $release -lt 461808) { throw 'ZipMenu needs .NET Framework 4.7.2 or newer (Windows 10 1803 or later has it).' }
$csc = @('Framework64', 'Framework') | ForEach-Object { "$env:WINDIR\Microsoft.NET\$_\v4.0.30319\csc.exe" } |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) { throw 'The .NET Framework C# compiler (csc.exe) was not found.' }

# Build first, so a failure leaves any existing install untouched.
$dir = Join-Path $env:USERPROFILE 'ZipMenu'
$exe = Join-Path $dir 'ZipMenu.exe'
$built = Join-Path $env:TEMP "ZipMenu-$([guid]::NewGuid().ToString('N')).exe"
& $csc /nologo /target:winexe /optimize "/out:$built" /r:System.IO.Compression.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "$PSScriptRoot\ZipMenu.cs"
if ($LASTEXITCODE -ne 0) { throw 'Building ZipMenu.exe failed.' }
New-Item -ItemType Directory $dir -Force | Out-Null
Move-Item -LiteralPath $built -Destination $exe -Force
if ((Resolve-Path -LiteralPath $PSScriptRoot).Path.TrimEnd('\') -ne (Resolve-Path -LiteralPath $dir).Path) {
    foreach ($f in 'install.cmd', 'install.ps1', 'uninstall.cmd', 'uninstall.ps1', 'ZipMenu.cs') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $f) -Destination $dir -Force
    }
}

& "$PSScriptRoot\uninstall.ps1" -Quiet
$classes = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Software\Classes')
# The submenu itself, shared by every entry.
$items = @(
    @('1here', 'here', 'Zip here'),
    @('2each', 'each', 'Zip each item separately'),
    @('3ask',  'ask',  'Zip to...')
)
foreach ($i in $items) {
    $k = $classes.CreateSubKey("ZipMenu.Items\shell\$($i[0])")
    $k.SetValue('MUIVerb', $i[2])
    $k.SetValue('MultiSelectModel', 'Player')
    $c = $k.CreateSubKey('command')
    $c.SetValue('', "`"$exe`" $($i[1]) `"%1`"")
    $c.Close(); $k.Close()
}

$types = [Microsoft.Win32.Registry]::ClassesRoot.GetSubKeyNames() | Where-Object { $_ -match '^\.[^\\]+$' }
$parents = @('AllFilesystemObjects') + @($types | ForEach-Object { "SystemFileAssociations\$_" })
foreach ($p in $parents) {
    $k = $classes.CreateSubKey("$p\shell\ZipMenu")
    $k.SetValue('MUIVerb', 'Zip')
    $k.SetValue('Icon', "$env:SystemRoot\System32\zipfldr.dll")
    $k.SetValue('ExtendedSubCommandsKey', 'ZipMenu.Items')
    $k.SetValue('MultiSelectModel', 'Player')
    $k.Close()
}
$classes.Close()
Write-Host "Zip menu installed for $($types.Count) file types, plus folders and everything else."

# Windows 11 hides entries like this under "Show more options" unless the classic menu is on.
$classic = 'HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32'
if ([Environment]::OSVersion.Version.Build -ge 22000 -and -not (Test-Path $classic)) {
    if ($ClassicMenu -eq 'Ask') {
        Write-Host ''
        Write-Host 'On this PC, Zip will be under "Show more options" (Shift+right-click).'
        if ((Read-Host 'Always show the full classic right-click menu instead? (y/n)') -match '^\s*y') { $ClassicMenu = 'Yes' }
    }
    if ($ClassicMenu -eq 'Yes') {
        New-Item $classic -Force | Out-Null
        Set-Item $classic ''
        Write-Host 'Classic menu turned on. Sign out and back in (or restart Explorer) to see it.'
    }
}
