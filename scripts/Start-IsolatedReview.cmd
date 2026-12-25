@echo off
if not exist "%~dp0Review\Shortpad.Tests.exe" (
  echo Review host missing. Use the complete isolated Debug package.
  pause
  exit /b 1
)
start "" "%~dp0Review\Shortpad.Tests.exe" --review
