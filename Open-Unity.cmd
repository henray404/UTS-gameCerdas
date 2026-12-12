@echo off
setlocal
for /f "tokens=2" %%V in ('findstr /B /C:"m_EditorVersion:" "%~dp0ProjectSettings\ProjectVersion.txt"') do set "UNITY_VERSION=%%V"
if not defined UNITY_EDITOR set "UNITY_EDITOR=%ProgramFiles%\Unity\Hub\Editor\%UNITY_VERSION%\Editor\Unity.exe"
if not exist "%UNITY_EDITOR%" (
  echo Unity %UNITY_VERSION% tidak ditemukan. Pasang melalui Unity Hub atau set UNITY_EDITOR.
  pause
  exit /b 1
)
start "" "%UNITY_EDITOR%" -projectPath "%~dp0."
