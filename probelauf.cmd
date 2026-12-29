@echo off
rem Rechnet eine Datei mehrmals wie der normale Modus und stellt die Plaene nebeneinander (andigen probelauf).
rem Aufruf: probelauf.cmd "Datei.xml" [Optionen], z. B. probelauf.cmd "Datei.xml" --verband dttb --minuten 8 --wiederholungen 4
rem Zum Vergleich mit dem Meinl-Generator: --wertung meinl. Alte gegen neue Suche: --vergleich verfahren. Alle Optionen: andigen probelauf
rem Ergebnis: Unterordner "probelauf" neben der Datei (je Lauf Tabelle und Plaene mit Verband und Uhrzeit), Ausgabe zusaetzlich in
rem probelauf-log.txt (wird von Claude gelesen). Vorher bauen.cmd ausfuehren.
chcp 65001 >nul
cd /d "%~dp0"
set "EXE=%LOCALAPPDATA%\AndiGenerator.NET\artifacts\bin\AndiGenerator.Cli\release\andigen.exe"
if not exist "%EXE%" (
  echo andigen.exe nicht gefunden - bitte zuerst bauen.cmd ausfuehren.
  pause
  exit /b 1
)
"%EXE%" probelauf %* --ausgabe "%~dp0probelauf-log.txt"
echo.
pause
