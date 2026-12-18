@echo off
rem The game loop: start on foot with nothing. Strip scrap piles, carry parts to the garage, build a buggy on the stand.
set GAME=%~dp0Builds\Sandbox\Sandbox.exe
if not exist "%GAME%" (
  echo The game isn't built yet. In Unity choose Offroad ^> Build Sandbox Game ^(Windows^), then run this again.
  pause
  exit /b
)
start "" "%GAME%" -onfoot -logFile "%~dp0Builds\Sandbox\scratch.log"
