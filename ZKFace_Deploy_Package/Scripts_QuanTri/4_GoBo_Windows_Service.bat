@echo off
title Go bo ZKFaceAPI Windows Service
echo ========================================================
echo   GO BO ZKFACEAPI WINDOWS SERVICE
echo   Yeu cau: Phai chay voi quyen 'Run as administrator'
echo ========================================================

sc.exe stop ZKFaceAPI
timeout /t 2 /nobreak >nul
sc.exe delete ZKFaceAPI

echo.
echo Da go bo Service ZKFaceAPI khoi he thong.
pause
