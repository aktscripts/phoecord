# Per-user installation of the desktop monitor only.
$ErrorActionPreference='Stop'
& "$PSScriptRoot\build.ps1"
$folder=Join-Path $env:LOCALAPPDATA 'PhoeCordLocal'
$exe=Join-Path $folder 'PhoeCordLocal.exe'
$built=Join-Path $PSScriptRoot 'bin\PhoeCordLocal.exe'
if (Get-Process -Name PhoeCordLocal -ErrorAction SilentlyContinue) {
    throw 'Quit PhoeCord Local from its tray menu before installing.'
}
New-Item -ItemType Directory -Force -Path $folder | Out-Null
if ((Get-Item -LiteralPath $folder).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected installation folder' }
if (Test-Path -LiteralPath $exe) {
    if ((Get-Item -LiteralPath $exe).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint) -or
        !(Test-Path -LiteralPath "$exe.sha256") -or
        (Get-Content -LiteralPath "$exe.sha256" -Raw).Trim() -ne (Get-FileHash -LiteralPath $exe).Hash) {
        throw 'Existing file is not a verified previous installation.'
    }
}
$shell=New-Object -ComObject WScript.Shell
$entries=foreach ($place in 'Programs','Startup') {
    $path=Join-Path ([Environment]::GetFolderPath($place)) 'PhoeCord Local.lnk'
    $link=$shell.CreateShortcut($path)
    if ((Test-Path -LiteralPath $path) -and $link.TargetPath -ne $exe) { throw "Unrelated shortcut exists at $path" }
    $link.TargetPath=$exe
    $link.WorkingDirectory=$folder
    $link.Arguments=if ($place -eq 'Startup') { '--tray' } else { '' }
    $link.Description='PhoeCord Local client and plugin monitor'
    $link
}
Copy-Item -LiteralPath $built -Destination $exe
$hash=(Get-FileHash -LiteralPath $exe).Hash
if ($hash -ne (Get-FileHash -LiteralPath $built).Hash) { throw 'Copy failed verification' }
Set-Content -LiteralPath "$exe.sha256" -Value $hash -Encoding ascii
foreach($link in $entries) { $link.Save() }
Start-Process -FilePath $exe -ArgumentList '--tray' -WorkingDirectory $folder -WindowStyle Hidden
Write-Output "Installed $exe"
