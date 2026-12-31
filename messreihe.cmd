@echo off
rem Rechnet zwoelf anonymisierte Klassen aus testdaten\clicktt mehrmals wie der normale Modus (andigen probelauf), um zu sehen,
rem wie zuverlaessig die Suche ist und ob dieselben Plaene herauskommen.
rem Aufruf: messreihe.cmd [Laeufe je Klasse] [Minuten je Lauf], ohne Angabe 5 Laeufe zu 2 Minuten (zusammen etwa zwei Stunden).
rem Ergebnis: Referenz\messreihe (nicht im Repository), je Klasse Tabelle, Verlauf und Plaene. Vorher bauen.cmd ausfuehren.
setlocal
chcp 65001 >nul
cd /d "%~dp0"
set "EXE=%LOCALAPPDATA%\AndiGenerator.NET\artifacts\bin\AndiGenerator.Cli\release\andigen.exe"
if not exist "%EXE%" (
  echo andigen.exe nicht gefunden - bitte zuerst bauen.cmd ausfuehren.
  pause
  exit /b 1
)
set "LAEUFE=%~1"
if "%LAEUFE%"=="" set "LAEUFE=5"
set "MINUTEN=%~2"
if "%MINUTEN%"=="" set "MINUTEN=2"
set "D=%~dp0testdaten\clicktt"
set "Z=%~dp0Referenz\messreihe"
if not exist "%Z%" mkdir "%Z%"
for %%F in (
  "%D%\Verbandsoberliga (1).xml"
  "%D%\Verbandsliga_Rheinland_S*d-West (1).xml"
  "%D%\Verbandsliga_Rheinhessen (4).xml"
  "%D%\Bezirksoberliga_Rheinhessen_Nord (2).xml"
  "%D%\Kreisoberliga (11).xml"
  "%D%\Kreisoberliga (12).xml"
  "%D%\Kreisliga_Gruppe_B (1).xml"
  "%D%\1__Kreisklasse (7).xml"
  "%D%\3__Kreisklasse (8).xml"
  "%D%\4__Kreisklasse (6).xml"
  "%D%\Damen_Verbandsliga_Rheinhessen (5).xml"
  "%D%\Damen_Bezirksliga_Rheinhessen (1).xml"
) do "%EXE%" probelauf "%%~fF" --verband dttb --wertung meinl --minuten %MINUTEN% --wiederholungen %LAEUFE% --ziel "%Z%" --ausgabe "%Z%\%%~nF_verlauf.txt"
echo.
echo Fertig: %Z%
pause
