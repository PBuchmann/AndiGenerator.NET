@echo off
rem Vergleicht, wie wichtig der normale Modus den Heim/Auswaerts-Wechsel nehmen soll (andigen ablauf, Peter 16.12.2026):
rem je Staffel wie im Programm, lange Serien als Wunsch (serieB) oder der ganze Wechsel als Wunsch (wechselB) - je 5 Minuten, 3 Laeufe.
rem Ohne Angabe: alle XML-Dateien in Referenz\ablauf. Dauer bei drei Staffeln etwa 2 Stunden.
rem Ergebnis: Referenz\ablauf\ergebnis (ergebnis.csv, zusammenfassung.txt, Plaene), Bildschirmausgabe zusaetzlich in
rem ablauf-log.txt (wird von Claude gelesen). Vorher bauen.cmd ausfuehren.
chcp 65001 >nul
cd /d "%~dp0"
set "EXE=%LOCALAPPDATA%\AndiGenerator.NET\artifacts\bin\AndiGenerator.Cli\release\andigen.exe"
if not exist "%EXE%" (
  echo andigen.exe nicht gefunden - bitte zuerst bauen.cmd ausfuehren.
  pause
  exit /b 1
)
if "%~1"=="" (
  "%EXE%" ablauf "%~dp0Referenz\ablauf" --ziel "%~dp0Referenz\ablauf\ergebnis" --wiederholungen 3 --ausgabe "%~dp0ablauf-log.txt"
) else (
  "%EXE%" ablauf %* --ausgabe "%~dp0ablauf-log.txt"
)
echo.
pause
