@echo off
chcp 65001 > nul
cd /d "%~dp0"
echo Baue TruckCom Paket-Sortierer ...
call bauen.cmd
if errorlevel 1 (
  echo.
  echo FEHLER beim Bauen - sag Claude Bescheid und schick ihm den Inhalt von build-log.txt:
  echo.
  type build-log.txt
  pause
  exit /b 1
)
echo Fertig. Starte Setup ...
start "" "dist\TruckCom-Sortierer.exe"
