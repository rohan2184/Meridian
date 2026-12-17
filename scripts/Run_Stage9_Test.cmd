@echo off
setlocal
set "OLC_TEST=%~dp0Stage9_Test_Events_And_Conservation.ps1"
powershell -NoProfile -Command "Start-Process powershell -Verb RunAs -ArgumentList ('-NoProfile -File ' + [char]34 + $env:OLC_TEST + [char]34)"
