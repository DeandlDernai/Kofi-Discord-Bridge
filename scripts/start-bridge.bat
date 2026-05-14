@echo off
REM Einfacher Direkt-Start fuer KofiDiscordBridge.exe
REM Anpassen: den Pfad unten auf den Ablageort der EXE auf deinem Server setzen.

set BRIDGE_DIR=C:\KofiDiscordBridge
set BRIDGE_EXE=KofiDiscordBridge.exe

cd /d "%BRIDGE_DIR%"
start "" "%BRIDGE_EXE%"

echo Bridge gestartet aus %BRIDGE_DIR%
