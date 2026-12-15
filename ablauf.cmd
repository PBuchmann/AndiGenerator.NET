@echo off
rem Vergleicht, wie der normale Modus 3-Tage-Abstand und 2 Spiele pro Woche am besten behandelt (andigen ablauf, Peter 15.12.2026):
rem je Staffel ohne Eingriff, mit Grenzversuch (Viertel, danach, Haelfte), mit Hochstufen oder sofort in A - je 5 Minuten ("danach" 7), 2 Laeufe.
rem Ohne Angabe: alle XML-Dateien in Referenz\ablauf. Dauer bei drei Staffeln etwa 2 1/4 Stunden.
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
  "%EXE%" ablauf "%~dp0Referenz\ablauf" --ziel "%~dp0Referenz\ablauf\ergebnis" --ausgabe "%~dp0ablauf-log.txt"
) else (
  "%EXE%" ablauf %* --ausgabe "%~dp0ablauf-log.txt"
)
echo.
pause
