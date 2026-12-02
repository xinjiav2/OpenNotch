param(
    [Parameter(Mandatory)][string]$Assets,
    [ValidateSet('arm64','x64')][string[]]$Architectures = @('arm64','x64')
)
$ErrorActionPreference = 'Stop'
$Assets = (Resolve-Path -LiteralPath $Assets).Path
$registry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\OpenNotch'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'OpenNotch.lnk'
if ((Test-Path -LiteralPath $registry) -or (Test-Path -LiteralPath $shortcut)) {
    throw 'An existing installation or Start menu shortcut was detected. Test on a clean Windows user profile.'
}
function Invoke-TestProcess([string]$Exe, [string]$Arguments) {
    $p = Start-Process -FilePath $Exe -ArgumentList $Arguments -WorkingDirectory (Split-Path -Parent $Exe) -PassThru
    try {
        if (!$p.WaitForExit(90000)) { $p.Kill(); throw "Timed out: $Exe" }
        if ($p.ExitCode -ne 0) { throw "Exit $($p.ExitCode): $Exe" }
    } finally { $p.Dispose() }
}
function Assert-Smoke([string]$Exe) {
    $marker = Join-Path (Split-Path -Parent $Exe) 'smoke-result.txt'
    if (Test-Path -LiteralPath $marker) { Remove-Item -LiteralPath $marker }
    Invoke-TestProcess $Exe '--smoke-test'
    $result = Get-Content -Raw -LiteralPath $marker
    if (!$result.StartsWith('PASS:')) { throw $result }
    Write-Output $result
}
foreach ($arch in $Architectures) {
    $root = Join-Path ([IO.Path]::GetTempPath()) ("OpenNotchSetupTest-" + [guid]::NewGuid().ToString('N'))
    $install = Join-Path $root 'installed'
    New-Item -ItemType Directory -Path $root | Out-Null
    $installer = Join-Path $Assets "OpenNotch-Setup-win-$arch.exe"
    $portable = Join-Path $root "OpenNotch-Portable-win-$arch.exe"
    Copy-Item -LiteralPath (Join-Path $Assets (Split-Path -Leaf $portable)) -Destination $portable
    try {
        Assert-Smoke $portable
        Invoke-TestProcess $installer "/S /D=$install"
        $exe = Join-Path $install 'OpenNotch.exe'
        if ((Get-FileHash -LiteralPath $exe).Hash -ne (Get-FileHash -LiteralPath $portable).Hash) { throw 'Installed executable differs from the portable build.' }
        if ((Get-ItemProperty -LiteralPath $registry).InstallLocation -ne $install -or !(Test-Path -LiteralPath $shortcut)) { throw 'Install registration or shortcut is missing.' }
        Invoke-TestProcess (Join-Path $install 'Uninstall.exe') "/S _?=$install"
        if ((Test-Path -LiteralPath $exe) -or (Test-Path -LiteralPath $registry) -or (Test-Path -LiteralPath $shortcut)) { throw 'Uninstall left behind the executable, registration, or shortcut.' }
        Write-Output "PASS: $arch portable launch, installed binary hash, Start menu entry, and uninstall."
    } finally {
        if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
    }
}