# Removes the "Zip" submenu. Afterwards this folder can be deleted.
param([switch]$Quiet)
$ErrorActionPreference = 'Stop'
$classes = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Classes', $true)

# Deletes a key only when nothing at all is left in it.
function Remove-IfEmpty($path) {
    $k = $classes.OpenSubKey($path)
    if (-not $k) { return }
    $empty = ($k.SubKeyCount -eq 0) -and ($k.ValueCount -eq 0)
    $k.Close()
    if ($empty) { $classes.DeleteSubKey($path) }
}

$parents = @('AllFilesystemObjects')
$sfa = $classes.OpenSubKey('SystemFileAssociations')
if ($sfa) { $parents += @($sfa.GetSubKeyNames() | ForEach-Object { "SystemFileAssociations\$_" }); $sfa.Close() }
foreach ($p in $parents) {
    $k = $classes.OpenSubKey("$p\shell\ZipMenu")
    if (-not $k) { continue }
    $k.Close()
    $classes.DeleteSubKeyTree("$p\shell\ZipMenu")
    Remove-IfEmpty "$p\shell"
    Remove-IfEmpty $p
}
$classes.DeleteSubKeyTree('ZipMenu.Items', $false)
$classes.Close()
if (-not $Quiet) { Write-Host 'Zip menu removed.' }
