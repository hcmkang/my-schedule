@echo off
chcp 65001 >nul
title Schedule Server
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0시작.ps1"
pause
