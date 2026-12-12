@echo off
title Cap nhat Frontend Next.js sang IIS
echo ========================================================
echo   CAP NHAT GIAO DIEN FRONTEND SANG C:\inetpub\wwwroot\zkface
echo   Yeu cau: Phai chay voi quyen 'Run as administrator'
echo ========================================================

set TARGET_WEB=C:\inetpub\wwwroot\zkface
if not exist "%TARGET_WEB%" mkdir "%TARGET_WEB%"

echo Dang sao chep toan bo file Frontend vao %TARGET_WEB%...
xcopy /y /e /i "%~dp0\..\03_Frontend_Web\*" "%TARGET_WEB%\"

echo.
echo [THANH CONG] Da cap nhat Frontend thanh cong!
echo Ban co the truy cap vao dia chi IIS cua ban (vi du: http://localhost/zkface hoac port 80).
echo.
pause
