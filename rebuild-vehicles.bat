@echo off
rem Makes the "Vehicles" world anew (every vehicle, parked and fuelled); the old one is kept in %APPDATA%\CubePlanet\world_backups.
cd /d "%~dp0"
tasklist /FI "IMAGENAME eq CubePlanet.exe" | find /I "CubePlanet.exe" >nul && (echo Close the game first, then run this again. & pause & exit /b 1)
dotnet build -v q -nologo || (echo The game did not build. & pause & exit /b 1)
"bin\Debug\net8.0\win-x64\CubePlanet.exe" --demovehicles Vehicles --rebuild
pause
