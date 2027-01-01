# SPDX-FileCopyrightText: 2026 Peter Buchmann
# SPDX-License-Identifier: GPL-3.0-only
#
# Prüft selbst gebaute OR-Tools-Pakete: Cbc, Clp, Cgl, Osi und CoinUtils (COIN-OR, EPL-2.0) dürfen weder als Datei noch fest
# eingebunden enthalten sein. Unter Windows steckt Cbc im fertigen Paket in ortools.dll, deshalb zählt auch der Inhalt.
# Bricht mit einem Fehler ab, wenn etwas gefunden wird oder nichts zu prüfen war.
param(
    [Parameter(Mandatory)] [string] $Pakete,
    [string] $Abhaengigkeiten
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$dateinamen = '^(lib)?(Cbc|Clp|Cgl|Osi|CoinUtils)'
$klassen = 'CbcModel', 'ClpSimplex', 'CglGomory', 'OsiSolverInterface', 'OsiClpSolverInterface', 'CoinPackedMatrix'
$funde = @()
$ortools = 0

foreach ($paket in Get-ChildItem $Pakete -Filter *.nupkg) {
    $zip = [IO.Compression.ZipFile]::OpenRead($paket.FullName)
    try {
        foreach ($eintrag in $zip.Entries | Where-Object FullName -like 'runtimes/*/native/*') {
            '{0,8:N2} MB  {1}' -f ($eintrag.Length / 1MB), $eintrag.FullName
            if ($eintrag.Name -match $dateinamen) { $funde += "$($paket.Name): Datei $($eintrag.Name)" }
            if ($eintrag.Name -match '^(lib)?ortools\.') { $ortools++ }

            $strom = $eintrag.Open()
            $speicher = [IO.MemoryStream]::new()
            $strom.CopyTo($speicher)
            $strom.Dispose()
            $inhalt = [Text.Encoding]::Latin1.GetString($speicher.ToArray())
            foreach ($klasse in $klassen) {
                if ($inhalt.Contains($klasse, [StringComparison]::Ordinal)) { $funde += "$($paket.Name): $klasse in $($eintrag.Name)" }
            }
        }
    }
    finally {
        $zip.Dispose()
    }
}

if ($ortools -eq 0) { throw "Keine OR-Tools-Bibliothek in den Paketen unter $Pakete gefunden - nichts geprüft." }

if ($Abhaengigkeiten) {
    $quellen = @(Get-ChildItem $Abhaengigkeiten -Directory -Filter '*-src' | ForEach-Object { $_.Name -replace '-src$' })
    if ($quellen.Count -eq 0) { throw "Keine mitgebauten Bibliotheken unter $Abhaengigkeiten gefunden - nichts geprüft." }
    "Mitgebaut: $($quellen -join ', ')"
    $funde += $quellen | Where-Object { $_ -match '^(cbc|clp|cgl|osi|coinutils)$' } | ForEach-Object { "Quelltext $_ geladen" }
}

if ($funde.Count -gt 0) { throw "EPL-2.0-Teile gefunden:`n  $($funde -join "`n  ")" }
'Keine EPL-2.0-Teile gefunden.'
