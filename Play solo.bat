@echo off
rem Play alone: one window, keyboard and mouse or a controller, no network.
set GAME=%~dp0Builds\Sandbox\Sandbox.exe
if not exist "%GAME%" (
  echo The game isn't built yet. In Unity choose Offroad ^> Build Sandbox Game ^(Windows^), then run this again.
  pause
  exit /b
)
start "" "%GAME%" -logFile "%~dp0Builds\Sandbox\solo.log"
