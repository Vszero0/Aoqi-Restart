@echo off
cd /d "%~dp0"
python sync_hub.py --open
if errorlevel 1 pause
