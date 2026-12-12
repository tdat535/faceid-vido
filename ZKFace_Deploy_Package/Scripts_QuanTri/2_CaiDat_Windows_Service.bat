@echo off
title Cai dat ZKFaceAPI Windows Service
echo ========================================================
echo   CAI DAT VA KHOI CHAY ZKFACEAPI WINDOWS SERVICE
echo   Yeu cau: Phai chay voi quyen 'Run as administrator'
echo ========================================================

set TARGET_DIR=C:\inetpub\zkfaceapi
echo 1. Tao thu muc dich: %TARGET_DIR%
if not exist "%TARGET_DIR%" mkdir "%TARGET_DIR%"

echo 2. Dung service cu (neu co)...
sc.exe stop ZKFaceAPI >nul 2>&1
timeout /t 2 /nobreak >nul

echo 3. Sao chep ma nguon Backend vao %TARGET_DIR%...
xcopy /y /e /i "%~dp0\..\02_Backend_API\*" "%TARGET_DIR%\"

echo 4. Kiem tra va tao Windows Service ZKFaceAPI...
sc.exe query ZKFaceAPI >nul 2>&1
if %errorlevel% equ 0 (
    echo -> Service da ton tai, cap nhat binPath...
    sc.exe config ZKFaceAPI binPath= "%TARGET_DIR%\ZKFaceAPI.exe" start= auto
) else (
    echo -> Tao moi Windows Service ZKFaceAPI khoi dong tu dong...
    sc.exe create ZKFaceAPI binPath= "%TARGET_DIR%\ZKFaceAPI.exe" start= auto DisplayName= "ZKFace Attendance API Service"
)

echo 5. Khoi dong Service...
sc.exe start ZKFaceAPI

echo.
echo ========================================================
echo   HOAN TAT! Service ZKFaceAPI dang lang nghe tai port 5005
echo ========================================================
pause
