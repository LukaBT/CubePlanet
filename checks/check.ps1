# Do worlds still come out the same? Builds, compares the fingerprints of worlds made by the older land generators and of the land's mesh with the ones kept here, then runs the self-test.
#   powershell -ExecutionPolicy Bypass -File checks\check.ps1            # compare
#   powershell -ExecutionPolicy Bypass -File checks\check.ps1 -Update    # write new references (only when a change is intended)
param([switch]$Update)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    dotnet build -c Release --nologo -v q | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "build failed" }
    $exe = Join-Path $root 'bin\Release\net8.0\win-x64\CubePlanet.exe'

    # worlds: small default planet and a big one (different band count / scaling)
    # (terrain version 1 too: worlds made with it must stay as they are)
    $worlds = @(@('1200', '1337', '1'), @('20000', '42', '1'), @('1200', '1337', '2'), @('20000', '42', '2'))
    $lines = foreach ($w in $worlds) { & $exe --fingerprint --radius $w[0] --seed $w[1] --terrain $w[2] | Select-String 'FINGERPRINT' | ForEach-Object { $_.Line } }
    $lines | ForEach-Object { Write-Host $_ }
    $refFile = Join-Path $PSScriptRoot 'fingerprint.txt'
    $now = $lines | ForEach-Object { ($_ -replace '\s*\([\d.]+ s\)$', '') }
    if ($Update -or -not (Test-Path $refFile)) { $now | Set-Content -Encoding ascii $refFile; Write-Host "fingerprint references written" -ForegroundColor Yellow }
    else {
        $ref = Get-Content $refFile
        if (Compare-Object $ref $now) { Write-Host "FINGERPRINT CHANGED" -ForegroundColor Red; Compare-Object $ref $now | Out-Host; exit 1 }
        Write-Host "fingerprints unchanged" -ForegroundColor Green
    }

    # meshes: one hash over every mesh around spawn (mesher speed-ups must not change a single vertex)
    $mh = (& $exe --meshhash | Select-String 'MESHHASH' | ForEach-Object { $_.Line }) -replace '\s*\(\d+ ms meshing\)$', ''
    $mhFile = Join-Path $PSScriptRoot 'meshhash.txt'
    if ($Update -or -not (Test-Path $mhFile)) { $mh | Set-Content -Encoding ascii $mhFile; Write-Host "mesh hash reference written" -ForegroundColor Yellow }
    elseif ((Get-Content $mhFile) -ne $mh) { Write-Host "MESH HASH CHANGED: $mh (reference: $(Get-Content $mhFile))" -ForegroundColor Red; exit 1 }
    else { Write-Host "mesh hash unchanged" -ForegroundColor Green }
    # headless rule checks (collision / selection boxes, placement, meshing; later: multiblocks, containers, saving)
    & $exe --selftest | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Host "SELFTEST FAILED" -ForegroundColor Red; exit 1 }

}
finally { Pop-Location }
