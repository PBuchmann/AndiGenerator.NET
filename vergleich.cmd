@echo off
rem Bisherige gegen neue Suche (andigen vergleich, Peter 25.12.2026): rechnet "Wuensche der Vereine zuerst" mit dem
rem DTTB-Profil abwechselnd mit beiden, je zweimal hoechstens 6 Minuten. Mit --vorrang gleich,serien,abstand auch deren Vorrang.
rem Aufruf: vergleich.cmd "Datei.xml" [Optionen] - oder die click-TT-Datei auf vergleich.cmd ziehen.
rem Ergebnis: Unterordner "vergleich" neben der Datei (vergleich.txt und je Variante der Plan fuer Meinl), Ausgabe zusaetzlich in
rem vergleich-log.txt (wird von Claude gelesen). Vorher bauen.cmd ausfuehren.
chcp 65001 >nul
cd /d "%~dp0"
set "EXE=%LOCALAPPDATA%\AndiGenerator.NET\artifacts\bin\AndiGenerator.Cli\release\andigen.exe"
if not exist "%EXE%" (
  echo andigen.exe nicht gefunden - bitte zuerst bauen.cmd ausfuehren.
  pause
  exit /b 1
)
"%EXE%" vergleich %* --ausgabe "%~dp0vergleich-log.txt"
echo.
pause
