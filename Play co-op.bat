@echo off
rem Co-op test on one PC: two copies of the sandbox side by side.
rem Left window hosts and uses the keyboard and mouse. Right window joins and uses the controller.
set GAME=%~dp0Builds\Sandbox\Sandbox.exe
if not exist "%GAME%" (
  echo The game isn't built yet. In Unity choose Offroad ^> Build Sandbox Game ^(Windows^), then run this again.
  pause
  exit /b
)
start "" "%GAME%" -screen-fullscreen 0 -host -input keyboard -window left -logFile "%~dp0Builds\Sandbox\host.log"
timeout /t 2 /nobreak >nul
start "" "%GAME%" -screen-fullscreen 0 -join 127.0.0.1 -input gamepad -outfit 1 -window right -logFile "%~dp0Builds\Sandbox\join.log"
