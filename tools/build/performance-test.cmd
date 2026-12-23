@echo off
rem Performance test of Island Economy RTS (DD-094): plays a camera tour through a large late game match in every graphics
rem preset, about three minutes. Do not use the PC meanwhile. The result shows in the window and is saved as a file without
rem personal data. Nothing is sent.
cd /d "%~dp0"
start "" /wait IslandEconomyRTS.exe -- --scenario lategame --bench --quality=all --no-steam %*
echo.
echo Results: %APPDATA%\Godot\app_userdata\Island Economy RTS\benchmarks
if exist "%APPDATA%\Godot\app_userdata\Island Economy RTS\benchmarks" explorer "%APPDATA%\Godot\app_userdata\Island Economy RTS\benchmarks"
