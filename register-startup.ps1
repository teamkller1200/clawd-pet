# Put a shortcut to clawd.exe in the Startup folder (delete the .lnk to unregister). Keep this file ASCII: PowerShell 5.1 misreads UTF-8 without BOM.
$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'clawd.lnk'
$s = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk)
$s.TargetPath = Join-Path $PSScriptRoot 'clawd.exe'
$s.WorkingDirectory = $PSScriptRoot
$s.Save()
Get-Item $lnk | Select-Object FullName, Length
