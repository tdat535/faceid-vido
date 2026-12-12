@echo off
title Dang ky ZKTeco Standalone SDK x64
echo ========================================================
echo   DANG KY NATIVE SDK ZKTECO VAO WINDOWS SYSTEM32 (x64)
echo   Yeu cau: Phai chay voi quyen 'Run as administrator'
echo ========================================================
cd /d "%~dp0\..\01_ZKTeco_SDK_x64"

copy /y *.dll %windir%\System32\
if %errorlevel% neq 0 (
    echo [LOI] Khong the copy vao System32. Ban da chay Run as Administrator chua?
    pause
    exit /b %errorlevel%
)

regsvr32 /s %windir%\System32\zkemkeeper.dll
if %errorlevel% equ 0 (
    echo [THANH CONG] Da dang ky zkemkeeper.dll vao he thong thanh cong!
) else (
    echo [LOI] Dang ky regsvr32 that bai! Ma loi: %errorlevel%
)
echo.
pause
