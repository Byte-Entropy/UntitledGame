@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\fcc-agy.ps1" %*
exit /b %errorlevel%
