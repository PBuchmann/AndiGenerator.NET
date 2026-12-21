@echo off
rem Meinl-Plan und Plaene zur Wahl (Schwerpunkte) gleich bewerten (andigen bewerten, Peter 19.12.2026).
rem Aufruf: meinl.cmd [Staffel]; ohne Angabe alle drei Staffeln. Voraussetzung: Referenz\ablauf\<Staffel>.xml,
rem Referenz\ablauf\meinl\<Staffel>_clicktt.csv (aus Meinls Datei umgesetzt) und die Plaene von schwerpunkte.cmd
rem in Referenz\ablauf\schwerpunkte (_1 = Lauf 1). Ausgabe je Staffel in meinl-log-<Staffel>.txt (wird von Claude gelesen).
chcp 65001 >nul
cd /d "%~dp0"
set "EXE=%LOCALAPPDATA%\AndiGenerator.NET\artifacts\bin\AndiGenerator.Cli\release\andigen.exe"
if not exist "%EXE%" (
  echo andigen.exe nicht gefunden - bitte zuerst bauen.cmd ausfuehren.
  pause
  exit /b 1
)
set "A=%~dp0Referenz\ablauf"
if not "%~1"=="" (
  call :lauf "%~1"
) else (
  call :lauf Verbandsliga_Sued-West
  call :lauf Verbandsoberliga
  call :lauf Kreisklasse_R07
)
echo.
pause
exit /b 0

:lauf
echo === %~1 ===
"%EXE%" bewerten "%A%\%~1.xml" "%A%\meinl\%~1_clicktt.csv" "%A%\schwerpunkte\%~1_Wuensche_1.csv" "%A%\schwerpunkte\%~1_WenigeDoppelbelastungen_1.csv" "%A%\schwerpunkte\%~1_Ausgewogen_1.csv" "%A%\schwerpunkte\%~1_Wechsel_1.csv" --ausgabe "%~dp0meinl-log-%~1.txt"
exit /b 0
