@echo off
rem Plaene zur Wahl wie im kuenftigen normalen Modus (andigen schwerpunkte, Peter 16.12.2026): je Staffel alle Schwerpunkte
rem gleichzeitig, diesmal hoechstens 15 Minuten (zeigt, was nach 10 Minuten noch kommt), 1 Lauf. Ohne Angabe: alle XML-Dateien
rem in Referenz\ablauf. Dauer bei drei Staffeln hoechstens 45 Minuten.
rem Ergebnis: Referenz\ablauf\schwerpunkte (schwerpunkte.csv, zusammenfassung.txt, Plaene), Bildschirmausgabe zusaetzlich in
rem schwerpunkte-log.txt (wird von Claude gelesen). Vorher bauen.cmd ausfuehren.
chcp 65001 >nul
cd /d "%~dp0"
set "EXE=%LOCALAPPDATA%\AndiGenerator.NET\artifacts\bin\AndiGenerator.Cli\release\andigen.exe"
if not exist "%EXE%" (
  echo andigen.exe nicht gefunden - bitte zuerst bauen.cmd ausfuehren.
  pause
  exit /b 1
)
if "%~1"=="" (
  "%EXE%" schwerpunkte "%~dp0Referenz\ablauf" --ziel "%~dp0Referenz\ablauf\schwerpunkte" --minuten 15 --wiederholungen 1 --ausgabe "%~dp0schwerpunkte-log.txt"
) else (
  "%EXE%" schwerpunkte %* --ausgabe "%~dp0schwerpunkte-log.txt"
)
echo.
pause
