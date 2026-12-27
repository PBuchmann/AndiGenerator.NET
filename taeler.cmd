@echo off
rem Versuch vom 27.12.2026 (andigen taeler): viele Grundplaene suchen, kreuzen und nachoptimieren, verglichen mit der jetzigen Suche.
rem Aufruf: taeler.cmd "Datei.xml" [Optionen], z. B. taeler.cmd "Datei.xml" --verband battv --minuten 8 --wiederholungen 3
rem Ohne Optionen: Profil battv, "Wuensche der Vereine zuerst", drei Verfahren zu je 8 Minuten. Alle Optionen: andigen taeler
rem Ergebnis: Unterordner "taeler" neben der Datei (je Lauf Tabelle und Plaene mit Verband und Uhrzeit), Ausgabe zusaetzlich in
rem taeler-log.txt (wird von Claude gelesen). Vorher bauen.cmd ausfuehren.
chcp 65001 >nul
cd /d "%~dp0"
set "EXE=%LOCALAPPDATA%\AndiGenerator.NET\artifacts\bin\AndiGenerator.Cli\release\andigen.exe"
if not exist "%EXE%" (
  echo andigen.exe nicht gefunden - bitte zuerst bauen.cmd ausfuehren.
  pause
  exit /b 1
)
"%EXE%" taeler %* --ausgabe "%~dp0taeler-log.txt"
echo.
pause
