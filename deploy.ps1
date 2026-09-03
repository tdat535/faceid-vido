# =====================================================
# Script Auto Deploy ZKFace Manager (Dynamic Paths)
# =====================================================
$ErrorActionPreference = "Continue"

$ApiDir = $PSScriptRoot
$RootDir = Split-Path -Parent $PSScriptRoot
$NextDir = Join-Path $RootDir "webapp-next"
$TempDeploy = Join-Path $env:TEMP "zkfaceapi_deploy"

Write-Host "1/3. Dang bien dich ZKFaceAPI..." -ForegroundColor Green
Set-Location $ApiDir
dotnet publish -c Release -r win-x64 --self-contained true -o $TempDeploy

# Write-Host "2/3. Dang cap nhat Next.js WebApp sang IIS Server..." -ForegroundColor Green
# if (Test-Path $NextDir) {
#     if (Get-Command npm -ErrorAction SilentlyContinue) {
#         Set-Location $NextDir
#         npm run build
#     }
    
#     $OutDir = Join-Path $NextDir "out"
#     if (Test-Path $OutDir) {
#         if (-not (Test-Path "C:\inetpub\wwwroot\zkface")) {
#             New-Item -ItemType Directory -Path "C:\inetpub\wwwroot\zkface" -Force
#         }
#         # XÃ³a sáº¡ch cÃ¡c file WebApp cÅ© trong C:\inetpub\wwwroot\zkface
#         Remove-Item -Path "C:\inetpub\wwwroot\zkface\*" -Recurse -Force -ErrorAction SilentlyContinue
#         # Copy bá»™ file Next.js má»›i vÃ o
#         Copy-Item -Path "$OutDir\*" -Destination "C:\inetpub\wwwroot\zkface\" -Recurse -Force
#         Write-Host "--> Da xoa file cu va cap nhat giao dien Next.js sang IIS thanh cong!" -ForegroundColor Green
#     } else {
#         Write-Host "--> Canh bao: Khong tim thay thu muc $OutDir. Vui long chay 'git pull' de lay ban build Next.js" -ForegroundColor Red
#     }
# }

Write-Host "3/3. Dang cap nhat ZKFaceAPI Windows Service..." -ForegroundColor Green
taskkill /F /IM ZKFaceAPI.exe /T 2>$null
sc.exe stop ZKFaceAPI 2>$null
Start-Sleep -Seconds 1

if (Test-Path $TempDeploy) {
    Copy-Item -Path "$TempDeploy\*" -Destination "C:\inetpub\zkfaceapi\" -Recurse -Force
}
sc.exe start ZKFaceAPI

Write-Host ""
Write-Host "=================================================" -ForegroundColor Cyan
Write-Host " HOAN TAT DEPLOY! HE THONG DA SAN SANG SU DUNG! " -ForegroundColor Cyan
Write-Host "=================================================" -ForegroundColor Cyan

