@echo off
rem Starts the newest PC version of the game in webcam mode.
setlocal
set "ROOT=%~dp0"
if exist "%USERPROFILE%\bs\Builds\Default" set "ROOT=%USERPROFILE%\bs\"
for /f "delims=" %%D in ('dir /b /ad /o-n "%ROOT%Builds\Default\*_PC" 2^>nul') do (
  for %%E in ("%ROOT%Builds\Default\%%D\*Saber.exe") do (
    start "" "%%~fE" -motion -camera "Integrated Camera"
    exit /b
  )
)
echo No PC version of the game was found in Builds\Default.
pause
