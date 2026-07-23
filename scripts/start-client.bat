@echo off
setlocal
cd /d %~dp0..\client

echo Building Astra HUD (WPF)...
dotnet build Astra.sln -c Release

echo Starting Astra HUD...
start "" "Astra.Hud\bin\Release\net8.0-windows\Astra.Hud.exe"

endlocal
