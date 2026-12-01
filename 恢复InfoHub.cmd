@echo off
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0Startup.ps1" -Action RestoreInfoHub
