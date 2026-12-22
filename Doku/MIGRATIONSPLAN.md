# AndiGenerator → C#: Zentraler Migrationsplan

> Stand: 27.09.2026 · Status: **E1–E15 entschieden**; offen sind noch die Klasse-3-Einzelentscheidungen (E9), die Signierung (E12), Frage 12 (CSV-Encoding bestätigen) und die Bereitstellung der Testdaten (Frage 13)
> Grundlage: vollständige Analyse aller 101 Dateien des Delphi-Projekts (Version 24.5.1.0). **Seit 27.09.2026 ist 26.7.1.0 die Referenzversion.** Deren Änderungen sind in Abschnitt 1.5 bewertet. Zu jeder Quelldatei gibt es eine eigene Doku unter [`Dateien/`](Dateien/).
> Dieses Dokument sammelt, was für die Migration gebraucht wird, und führt Schritt für Schritt durch die Vorentscheidungen. Entscheidungen werden in Abschnitt 4 mit **Status** gepflegt.

---

## 1. Ausgangslage

### 1.1 Was die Anwendung tut
Der **AndiGenerator** (Andreas Hofmann, GPL v3, Version 24.5.1) erstellt **Spielpläne für Tischtennis-Staffeln**. Eingabe ist eine **click-TT-Exportdatei (XML)** mit Mannschaften, Heimspiel-Wunschterminen, Sperr- und Ausweichterminen, Koppelwünschen, Nachbar-/Vereinsmannschaften, spielfreien Tagen, Pflichtspieltagen, Setzliste usw. Der Benutzer kann diese Daten in Dialogen ändern (gespeichert als Differenz in `<Datei>.modifications`) und die Gewichtung von 21 Kostenarten einstellen. Dann sucht ein **stochastischer Optimierer auf vielen Threads** fortlaufend bessere Pläne. Gute Pläne werden gespeichert, verglichen, gedruckt und als **CSV für den Rückimport in click-TT** exportiert.

### 1.2 Umfang
| Bereich | Units | Zeilen (ca.) | Anteil |
|---|---|---|---|
| Kern: Datenmodell, Kostenfunktion, Füll-Algorithmus (`PlanTypes`) | 1 | 9 500 | 28 % |
| Optimierung/Threads (`PlanOptimizer`, `PlanMainThread`) | 2 | 960 | 3 % |
| Persistenz/Hilfen (`PlanDataObjects`, `PlanUtils`) | 2 | 3 000 | 9 % |
| Plan-Anzeige + Druck (`PlanPanel`, `PrintUtil`) | 2 | 4 300 | 13 % |
| Hauptfenster (`AndiGeneratorMain`) | 1 | 2 000 | 6 % |
| 42 Dialoge/Panels (`Dialog*`, `EditMandatoryDatesDialog`) | 42 | 14 200 | 41 % |
| Projekt-/IDE-Dateien, FastMM4 (Drittbibliothek) | – | – | entfällt |
| **Summe eigener Code** | **50** | **≈ 34 000** | |

### 1.3 Architektur des Originals (Ist)

```
┌────────────────────────── UI-Thread (VCL, Windows) ──────────────────────────┐
│ AndiGeneratorMain ── PlanPanel (Owner-Draw Tabs/Diagramme) ── PrintUtil       │
│      │   Timer 777 ms: Ergebnis holen, speichern, anzeigen                    │
│      ├── DialogForMultiplePanel / DialogForSinglePanel (Host)                  │
│      │       └── 13 DialogPanel* (Seiten) ── DialogPanelMultiTeams (Master/Detail)
│      │               └── EditOne*-Dialoge (modal)                             │
│      └── DialogOptions (Gewichtungen, live an Optimizer)                       │
└───────────────┬───────────────────────────────────────────────────────────────┘
                │ TPlanData (generischer XML-Baum)  →  TPlan (Arbeitsmodell)
┌───────────────▼──────────── TPlanOptimizer (1 Thread, Takt ~1 s) ─────────────┐
│  4 × TPlanMainThread („Inseln", Takt ~0,2 s)   + 1 Spezial-Insel ab 3 Mio.    │
│     └─ je 14 feste + 10 dynamische TPlanCalcThread (Worker, Sleep(0))         │
│          Worker-Schleife: Rücksetzen → Teil neu würfeln → Termine füllen →    │
│          Kosten mit Early-Exit → besser? → unter Lock nach oben melden        │
│  = 96 bis 120 Worker-Threads, fest verdrahtet (unabhängig von CPU-Kernen)     │
└───────────────────────────────────────────────────────────────────────────────┘
```

Wesentliche Eigenschaften (Details in [PlanTypes](Dateien/PlanTypes.md), [PlanMainThread](Dateien/PlanMainThread.md), [PlanOptimizer](Dateien/PlanOptimizer.md)):
- **Algorithmus:** Ruin-&-Recreate-Local-Search mit strenger Verbesserung (kein Simulated Annealing). Strategien: `R` (Round-Robin-Raster neu), `100/15/5/2/1` (% der Spiele neu), `S<n>,<p>` (n Spieltage), `M<n>,<p>` (n Mannschaften). Dynamische Threads übernehmen die jeweils erfolgreichste Strategie.
- **Inselmodell:** Jede Insel optimiert unabhängig. Die schlechteste Insel wird nach 100 000 Durchläufen ohne Verbesserung neu gestartet (leer oder mit der Lösung der Spezial-Insel, die eine zufällige Kostenart extrem hoch gewichtet).
- **Kostenfunktion:** 16 Mannschafts- und 5 Plan-Kostenarten plus harte Fehler (10¹⁰ je Spiel). Gewichtsstufen 0/1/10/100/10³/10⁴/10⁵ auf drei Ebenen (global × Mannschaft × Mannschaft-und-Kostenart). Feste Reihenfolge „billig → teuer" mit Abbruch, sobald die aktuelle Bestmarke überschritten ist.
- **Inkrementelle Kosten:** Kosten-Cache pro Mannschaft mit Commit/Rollback (`KostenCache`/`KostenCacheRef`). Nur Mannschaften mit geänderten Spielen werden neu berechnet. **Das ist der wichtigste Performance-Mechanismus.**
- **Speicher:** FastMM4 als Multithread-Speichermanager; der Hot-Path erzeugt trotzdem pro Durchlauf temporäre Listen.
- **Leistung laut Autor (2015):** bis 40 000 Pläne/s (2. Kreisliga).

### 1.4 Plattformabhängigkeiten, die ersetzt werden müssen
| Original (Windows/VCL) | Wo | Ersatz in C# |
|---|---|---|
| VCL-Formulare, `TStringGrid`, `TValueListEditor`, `TListView`, `TTreeView`, `TDateTimePicker` | alle Dialoge | Cross-Platform-UI (Abschnitt 4, E2) |
| GDI-Canvas, `TPaintBox`, `SetViewportOrgEx`, `Font.Orientation` | PlanPanel, PrintUtil | SkiaSharp-Rendering |
| VCL-`Printer`, `TPrintDialog`, `GetDeviceCaps` | PrintUtil, DialogPrintSelect | PDF-Export (+ Systemdruck) |
| Registry `HKCU\Software\Andreas Hofmann\Andi-Generator` | Main, DialogGetUpdates | JSON-Einstellungsdatei im App-Datenverzeichnis |
| `CSIDL_LOCAL_APPDATA`, `'\'`-Pfade, Groß-/Kleinschreibung egal | Main, DialogSavePlan | `Environment.SpecialFolder` / plattformspezifischer Storage, `Path.Combine`, Namen normalisieren |
| `ShellExecute` (PDF-Anleitung, Download-URL) | Main, DialogGetUpdates | `Launcher`-Service der UI-Bibliothek |
| `URLDownloadToFile` (WinINet), `TIniFile` | DialogGetUpdates | `HttpClient` + einfacher INI-Parser |
| `TThread`, `TCriticalSection`, `Sleep`, `GetTickCount`, `TerminateThread` | Engine, Update | `Thread`, `lock`/`Interlocked`, `CancellationToken`, `Stopwatch` |
| MSXML (`Xml.XMLDoc`) | PlanDataObjects, PlanTypes | `System.Xml.Linq` / `XmlReader` |
| FastMM4 | dpr | entfällt; dafür allokationsfreier Hot-Path |
| Locale-abhängige Datums-/Zahlenformate | überall | `CultureInfo.InvariantCulture` für Dateien, `de-DE` für Anzeige |

---

### 1.5 Neue Version 26.7.1.0 (Stand 27.09.2026)
Der Quellcode liegt (seit dem Umzug am 15.10.2026) neben dem Repository unter `..\AndiGenerator`; der ältere Stand 24.5.1.0, mit dem die Analyse begann, wurde danach gelöscht. Laut Release Notes wurden nur Hänger korrigiert. Ein normalisierter Vergleich (ohne Groß-/Kleinschreibung, Leerzeichen und Kommentare) bestätigt das:
- **Kostenfunktion, Füll-Algorithmus, Suche: unverändert.** Die ca. 2.200 geänderten Zeilen in `PlanTypes.pas` stammen fast vollständig von einem Code-Formatierer. Übrig bleiben 10 Stellen, alle `try … finally` um `ParentCriticalSection`. **Die Referenzwerte (Referenz/werte) bleiben gültig.**
- `PlanOptimizer`/`PlanMainThread`: `try … finally` um alle Sperren, Ausnahmen werden protokolliert (`LogException` in `PlanUtils`), und `ReInit` + `SetMaxOption` sind zu `ReInitWithMaxOption` zusammengefasst (atomar unter Lock). Damit ist **Befund #11 im Original behoben**.
- `AndiGeneratorMain`: Debug-Ausgabe `SaveToXML('D:\temp\andigenerator.xml')` entfernt. `DialogProfile`: ebenfalls nur `try … finally`.
- Build: neuere Delphi-Version (ProjectVersion 19.2 → 20.1). FastMM4 wird weiter eingebunden (`.dpr`), liegt aber nicht mehr im Projektordner. Neu im Ordner ist das Handbuch als `Andigenerator.docx`.
- Konsequenz für die Migration: keine. Die Einzeldokus unter `Dateien/` beschreiben weiterhin die Logik korrekt. Die Hänger-Ursache (nicht freigegebene Sperren bei Ausnahmen) ist in C# durch `lock`/`using` und das lockfreie Design aus E6 ohnehin ausgeschlossen.

---

## 2. Nebenbedingungen (vorgegeben)

| # | Anforderung | Konsequenz |
|---|---|---|
| N1 | **Client-App** auf dem Gerät, keine Web-App | Native .NET-App je Plattform; keine Browser-/WASM-Auslieferung als Ziel |
| N2 | **Komplett in C#**, kein JavaScript oder andere Sprachen | UI-Bibliothek muss reine C#-UI erlauben (XAML optional, siehe E3); keine Blazor-Hybrid-/Electron-Lösung; keine nativen C/C++-Eigenentwicklungen (Drittbibliotheken wie Skia sind in Ordnung) |
| N3 | Möglichst **alle gebräuchlichen Geräte und Betriebssysteme** | Windows, macOS, Linux; Android und iOS/iPadOS wünschenswert (siehe E1) |
| N4 | Performance **nahe an nativem Code** – präzisiert 27.09.2026: *gleiche Leistung ist nicht wörtlich gefordert* (spätere, bessere Optimierungsverfahren sind ausdrücklich möglich), aber **keine Technik mit deutlich schlechterer Grundleistung** | .NET 10 (LTS) mit JIT + Dynamic PGO bzw. Native AOT; datenorientiertes, allokationsfreies Engine-Design. Abnahme: Pläne/s pro Kern in derselben Größenordnung wie das Original (Richtwert ≥ 80 %); Messung siehe [Referenz/performance.md](../Referenz/performance.md) |
| N5 | **Massive Parallelität** wie im Original | Worker-Anzahl skaliert mit den Kernen; kein Lock und keine Allokation im inneren Loop |
| N6 (abgeleitet) | **Funktionsgleichheit** | Gleiche Kostenfunktion, gleiche Dateiformate (click-TT-Import, CSV-Export), vergleichbare Planqualität; Nachweis durch Tests gegen Referenzdaten |
| N7 (abgeleitet) | **Lizenz GPL v3** | Die C#-Portierung ist ein abgeleitetes Werk und muss bei Weitergabe unter GPL v3 stehen; alle Bibliotheken müssen GPL-kompatibel sein (siehe E11) |

---

## 3. Vorgehen zur Entscheidungsfindung

Die Entscheidungen bauen aufeinander auf. Vorschlag für die Reihenfolge:

```
E1 Zielplattformen ─► E2 UI-Framework ─► E3 XAML oder reines C#
        │                    │
        ▼                    ▼
E4 Runtime/Kompilierung   E5 Schichtenarchitektur ─► E6 Engine-Parallelisierung ─► E7 Datenmodell der Engine
                                   │
                                   ├─► E8 Dateiformate/Kompatibilität
                                   ├─► E9 Umgang mit Original-Bugs
                                   ├─► E10 Druck/Export
                                   └─► E11 Lizenz/Bibliotheken ─► E12 Verteilung/Updates ─► E13 Sprache/Benennung
```

Jede Entscheidung hat: **Frage · Optionen · Bewertung · Empfehlung · Status**. Status-Werte: `offen` → `vorgeschlagen` → `entschieden (Datum)`.

---

## 4. Entscheidungen

### E1 – Zielplattformen und Gerätetypen · Status: **entschieden (27.09.2026)**
**Frage:** Auf welchen Plattformen muss die App laufen, und mit welcher Priorität?

| Option | Bewertung |
|---|---|
| A: Nur Desktop (Windows, macOS, Linux) | Deckt die typische Nutzung ab (Staffelleiter am PC, große Tabellen, lange Optimierungsläufe). Geringstes Risiko. |
| B: Desktop + Tablet (iPad, Android-Tablet) | Große Bildschirme vorhanden; Optimierung läuft, solange die App im Vordergrund ist. Mittlerer Mehraufwand (Touch-Bedienung, Dateizugriff über Picker). |
| C: Zusätzlich Smartphones | Kosten- und Plan-Tabellen sind sehr breit; braucht eigene kompakte Ansichten. Optimierung im Hintergrund wird von iOS/Android gedrosselt oder beendet. Hoher UX-Aufwand bei geringem Nutzen. |

**Zu beachten für Mobile:** iOS erlaubt keinen JIT → Pflicht zu AOT-Kompilierung. Das Betriebssystem kann Apps im Hintergrund pausieren; lange Läufe müssen darum jederzeit unterbrochen und fortgesetzt werden können (Zwischenstand speichern). Dateien können nicht „neben" der click-TT-Datei abgelegt werden (Sandbox), deshalb braucht es eine eigene Projekt-/Arbeitsmappen-Ablage statt `<Datei>.modifications` im selben Ordner.

**Empfehlung:** **Desktop zuerst (Option A) als Release 1**, aber die Architektur von Anfang an so bauen, dass B (Tablet) ohne Umbau folgen kann. Smartphone nur als „Betrachter" (Plan ansehen, Optimierung anstoßen), falls überhaupt.

**Entscheidung (27.09.2026):** Release 1 = **Desktop (Windows, macOS, Linux)**. Die Architektur bleibt tablettauglich: Engine AOT-fähig, Dateizugriff über eine Storage-Abstraktion statt fester Pfade, Optimierungsläufe unterbrechbar und fortsetzbar, keine Desktop-Annahmen in den ViewModels. Smartphones sind nicht geplant.

---

### E2 – UI-Framework · Status: **entschieden (27.09.2026)**
**Frage:** Mit welcher C#-UI-Bibliothek wird die Oberfläche gebaut?

| Kriterium | **Avalonia 12** | **Uno Platform 6** | **.NET MAUI (.NET 10)** | WPF / WinUI 3 |
|---|---|---|---|---|
| Windows / macOS / Linux | ✔ / ✔ / ✔ | ✔ / ✔ / ✔ (Skia) | ✔ / ✔ (Mac Catalyst) / **✘ kein offizielles Linux** | nur Windows |
| Android / iOS | ✔ / ✔ | ✔ / ✔ | ✔ / ✔ | ✘ |
| Rendering | eigenes, Skia-basiert → pixelgleich auf allen Plattformen | Skia (neu Standard) oder nativ | native Steuerelemente je Plattform | nativ |
| Reine C#-UI ohne XAML möglich | ✔ (Code-UI; zusätzlich Community-Bibliotheken für deklaratives C#) | ✔ (C# Markup) | ✔ (C# Markup Toolkit) | eingeschränkt |
| Eigene Zeichenflächen (Diagramme, Zeitachsen) | sehr gut (`Render`-Override, direkter Skia-Zugriff) | gut (SKCanvasElement) | mittel (GraphicsView) | gut |
| DataGrid für große Tabellen | vorhanden (Avalonia.Controls.DataGrid; TreeDataGrid nur kommerziell) | vorhanden (Community Toolkit) | kein eingebautes DataGrid | vorhanden |
| Desktop-Reife (Menüs, mehrere Fenster, Tastatur) | hoch | hoch | mittel (Mobile-first) | sehr hoch |
| Lizenz | MIT | Apache 2.0 | MIT | MIT |

**Empfehlung:** **Avalonia 12** (aktuell 12.1.x). Gründe: echte Desktop-Stärke inklusive Linux, einheitliches Skia-Rendering (die Diagramme aus `PlanPanel` lassen sich 1:1 auf dieselbe Zeichen-API bringen), reife DataGrids, Mobile möglich, reine C#-UI möglich. **Uno Platform** ist die ernsthafte Alternative mit ähnlichem Profil. MAUI scheidet wegen fehlendem Linux-Support aus, WPF/WinUI wegen N3.

**Entscheidung (27.09.2026):** **Avalonia 12** (Stand 27.09.2026: 12.1.3 auf NuGet). Uno Platform (aktuell 6.7) wird nicht weiter verfolgt. Zeichenflächen (PlanPanel, Druck/PDF) werden direkt mit Skia umgesetzt, Tabellen mit **Avalonia.Controls.DataGrid (MIT)**. **Nicht** verwendet wird TreeDataGrid: Es ist inzwischen Teil des kommerziellen „Avalonia Accelerate“ und passt damit nicht zur GPL (vgl. E11). Baumansichten werden mit `TreeView` bzw. eigenen Controls umgesetzt.

---

### E3 – UI-Beschreibung: XAML oder reines C# · Status: **entschieden (27.09.2026)**
**Frage:** Zählt XAML (eine XML-Beschreibungssprache für Oberflächen) als „andere Sprache" im Sinne von N2?

| Option | Bewertung |
|---|---|
| A: XAML-Views + C#-ViewModels (Standard bei Avalonia) | Beste Werkzeugunterstützung (Previewer, Beispiele, Doku), klare Trennung. XAML ist aber zusätzliche Syntax. |
| B: Reines C# (Views im Code) | Erfüllt N2 wörtlich, alles typsicher und refaktorierbar; weniger Beispiele, kein Designer-Previewer. |
| C: Mischform | XAML nur für Styles/Themes, Views in C# |

**Empfehlung:** Entscheidung liegt bei dir. Wenn N2 auch Oberflächen-Markup ausschließen soll → **B**. Technisch gehen beide Wege mit Avalonia; die Engine und alle ViewModels sind ohnehin reines C#.

**Entscheidung (27.09.2026):** **Option A – AXAML-Views + C#-ViewModels.** XAML gilt als deklaratives Markup und nicht als „andere Sprache“ im Sinne von N2. Leitplanken: keine Logik in Code-Behind außer reiner View-Mechanik, **kompilierte Bindings** (`x:CompileBindings`/`x:DataType`) überall (typsicher und AOT-fähig), eigene Zeichen-Controls (Plan, Diagramme) als C#-Klassen mit `Render`-Override.

---

### E4 – Runtime und Kompilierung · Status: **entschieden (27.09.2026)**
**Frage:** Welche .NET-Version und welche Kompilierungsart?

| Option | Bewertung |
|---|---|
| A: **.NET 10 LTS**, JIT mit Tiered Compilation + Dynamic PGO (Standard) | Für lange laufende, heiße Schleifen oft die **höchste Spitzenleistung**, weil der JIT zur Laufzeit profilgesteuert optimiert und die tatsächliche CPU (AVX2/AVX-512/ARM-NEON) nutzt. Start etwas langsamer. |
| B: ReadyToRun (vorkompiliert + JIT) | Schneller Start, danach wie A. Gute Standardwahl für Desktop-Auslieferung. |
| C: Native AOT | Kleinster Speicher, schnellster Start, keine .NET-Installation nötig; kein Dynamic PGO → Spitzenleistung kann leicht unter A liegen. **Auf iOS Pflicht.** Stellt Anforderungen (keine dynamische Codegenerierung, Reflection eingeschränkt). |

**Empfehlung:** **.NET 10 LTS**. Desktop: **B (ReadyToRun, self-contained)**; Engine und Bibliotheken von Anfang an **AOT-kompatibel** schreiben (Analyzer aktivieren), damit iOS/Native AOT jederzeit möglich ist. A vs. C wird **per Benchmark gegen die Delphi-Referenzwerte** entschieden (Phase 3). Upgrade auf .NET 12 LTS (Nov. 2027) einplanen.

**Entscheidung (27.09.2026):** **.NET 10 LTS, Desktop self-contained mit ReadyToRun** (JIT mit Tiered Compilation + Dynamic PGO). Alle Projekte setzen `IsAotCompatible=true` bzw. aktivieren die Trim-/AOT-Analyzer, Warnungen gelten als Fehler. Native AOT wird in Phase 3 gegengemessen und nur dann zum Standard, wenn es gleich schnell oder schneller ist. Ein Upgrade auf .NET 12 LTS ist eingeplant.

---

### E5 – Schichtenarchitektur der Lösung · Status: **entschieden (27.09.2026)**
**Frage:** Wie wird die Solution aufgeteilt?

Vorschlag (Clean-/Hexagonal-Architektur, MVVM in der UI):

```
AndiGenerator.sln
├─ src/
│  ├─ AndiGenerator.Domain         Fachmodell: Staffel, Mannschaft, Termin, Spiel, Optionen, Gewichtung (reines C#, keine Abhängigkeiten)
│  ├─ AndiGenerator.Engine         Kostenfunktion, Füll-Algorithmus, Raster, Worker/Inseln/Optimizer (hochoptimiert, keine UI, AOT-fähig)
│  ├─ AndiGenerator.Persistence    click-TT-Import, eigenes XML/.modifications (Diff/Merge), Optionen, gespeicherte Pläne, CSV-/XML-Export
│  ├─ AndiGenerator.Rendering      Zeichenmodell für Terminplan, Kosten-Heatmap, Diagramme (SkiaSharp) → Bildschirm, PNG, PDF
│  ├─ AndiGenerator.Application    Anwendungsfälle/Services: Plan öffnen, Optimierung steuern, Pläne verwalten, Einstellungen, Updatecheck
│  ├─ AndiGenerator.Presentation   ViewModels (CommunityToolkit.Mvvm), Dialog-/Seiten-Framework (Ersatz für DialogPanel*)
│  ├─ AndiGenerator.UI             Avalonia-Views, Styles, Plattform-Dienste (Dateiauswahl, Launcher)
│  ├─ AndiGenerator.Desktop        Start-Projekt Windows/macOS/Linux
│  └─ AndiGenerator.Android / .iOS Start-Projekte Mobile (später)
├─ tests/
│  ├─ AndiGenerator.Domain.Tests / Engine.Tests / Persistence.Tests   (xUnit)
│  ├─ AndiGenerator.Parity.Tests   Vergleich mit Delphi-Referenzdaten (gleiche Kosten für gleichen Plan)
│  └─ AndiGenerator.Benchmarks     BenchmarkDotNet (Ersatz für DialogProfile)
└─ tools/
   └─ AndiGenerator.Cli            Kommandozeile: optimieren ohne UI (Tests, Benchmarks, Server-/Batchläufe)
```

**Kernaussagen:**
- Die **Engine kennt keine UI** und keinen Dateizugriff. Die UI kennt die Engine nur über `IOptimizationService` (Start, Pause, Stop, Optionen ändern, Snapshot des besten Plans als Ereignis/Observable).
- Das **Dialog-Framework** des Originals (`TDialogPanel` mit `DataToForm/FormToData/toDefault/isDefault/CheckData/OnChange`, Host mit Baum-Navigation, Master/Detail pro Mannschaft) wird als generisches ViewModel-Muster abgebildet: `EditorPageViewModel` → `MultiPageEditorViewModel` → `PerTeamEditorPageViewModel<TDetail>`. Die 7 Wrapper-Units entfallen dabei (reine Konfiguration). Details: [DialogPanel](Dateien/DialogPanel.md), [DialogForMultiplePanel](Dateien/DialogForMultiplePanel.md), [DialogPanelMultiTeams](Dateien/DialogPanelMultiTeams.md).
- **Arbeitskopie-Prinzip** bleibt: Dialoge bearbeiten eine tiefe Kopie, erst „OK" übernimmt; der Optimizer wird währenddessen über den Service pausiert.
- Der **generische String-Baum** `TDataObject` wird durch **typisierte Records** ersetzt. Der Baum bleibt nur noch intern im Persistence-Projekt für Diff/Merge-Kompatibilität.

**Entscheidung (27.09.2026):** Struktur **wie vorgeschlagen** übernommen. Abhängigkeiten nur von außen nach innen (UI → Presentation → Application → Engine/Persistence/Rendering → Domain). **Anpassung 29.09.2026 (Phase 7):** Rendering darf Domain und Engine verwenden (Diagramme zeichnen Engine-Auswertungen), Presentation verweist auf Rendering (baut die Druckbausteine); Rendering bleibt frei von Paketen, SkiaSharp (`SKDocument` für PDF) steckt nur in der UI. Das wird per Projektverweis erzwungen und zusätzlich durch einen Architekturtest abgesichert. Das Android-/iOS-Projekt wird erst angelegt, wenn Tablets anstehen (siehe E1).

---

### E6 – Parallelisierung der Engine · Status: **entschieden (27.09.2026)**
**Frage:** Wird die Thread-Hierarchie 1:1 übernommen oder modernisiert?

| Option | Bewertung |
|---|---|
| A: 1:1 (Optimizer → 4 Inseln → je 24 Worker, fest 96–120 Threads) | Verhalten am nächsten am Original. Aber: Überbelegung auf Rechnern mit wenigen Kernen, Unterauslastung auf Rechnern mit vielen Kernen; auf Mobilgeräten ungeeignet. |
| B: **Gleiches Inselmodell, Größen konfigurierbar** (Default: Worker = `Environment.ProcessorCount`, Inseln = max(2, Kerne/6), Strategiemix proportional) | Gleiche Suchlogik, skaliert von 4 bis 128 Kernen, energiesparend auf Laptops/Mobile (Kernzahl begrenzbar). |
| C: Neues Verfahren (z.B. Simulated Annealing, Tabu-Suche) | Möglicherweise bessere Pläne, verletzt aber die Funktionsgleichheit. Nur als spätere, optionale Erweiterung. |

**Technische Umsetzung (für B):**
- **Dedizierte Threads** (`new Thread { IsBackground = true, Priority = BelowNormal }`) statt ThreadPool/Tasks für die Dauer-Worker; Pause/Stopp über `CancellationToken` und `ManualResetEventSlim` statt Sleep-Schleifen.
- **Eigener Zufallsgenerator pro Worker** (z.B. Xoshiro256**, deterministisch aus Seed ableitbar) statt des globalen, nicht thread-sicheren Delphi-`Random` → reproduzierbare Läufe möglich.
- **Kein Lock im inneren Loop:** Ergebnisaustausch über atomar ersetzte, unveränderliche Snapshots (`Interlocked.Exchange` auf ein kompaktes Termin-Array); Re-Init-Aufträge als Nachricht (`Volatile`-Feld oder `Channel<T>`).
- **Nur den Terminvektor kopieren** (wenige KB) statt ganzer Plan-Objekte (im Original ca. 25 volle `TPlan`-Kopien pro Verbesserung unter Lock).
- **False Sharing vermeiden:** Zähler pro Worker in eigenen, gepolsterten Strukturen.
- Die bekannten Bugs der Steuerlogik (siehe Abschnitt 6) werden bewusst behandelt (E9).

**Empfehlung:** **B**, mit einem Kompatibilitätsprofil „Original" (4 × 24, gleiche Strategien) für Vergleichsmessungen.

**Entscheidung (27.09.2026):** **Option B – Inselmodell skalierend**, zusätzlich das Profil „Original“ (4 × 24) für Vergleichsmessungen.
- **Standard-Kernzahl:** `ProcessorCount − 1` (mindestens 1), in den Einstellungen änderbar (Frage 14).
- **Reproduzierbarkeit:** optionaler Seed. Mit Seed im Einzelthread-/CLI-Modus deterministisch; im Parallelbetrieb bleibt das Ergebnis timingabhängig (Frage 6).

---

### E7 – Datenmodell der Engine (Performance) · Status: **entschieden (27.09.2026)**
**Frage:** Objektorientierte 1:1-Portierung oder datenorientiertes Design für die Engine?

| Option | Bewertung |
|---|---|
| A: 1:1-Klassenportierung (`TPlan`, `TMannschaft`, `TGame` als Klassen mit Listen und Referenzen) | Schnell zu schreiben, leicht mit dem Original zu vergleichen. In .NET aber GC-Druck und schlechtere Cache-Lokalität; Delphi-Niveau vermutlich knapp erreichbar, nicht sicher. |
| B: **Zweiteilung: unveränderliche `PlanDefinition` (Stammdaten, von allen Threads gemeinsam gelesen) + veränderliche `PlanSolution` pro Worker aus Arrays** | Datum als `int`-Tagnummer (+ Minuten), Mannschaften/Spiele als Indizes statt Referenzen und String-Schlüssel (`"HeimId|GastId"`), Bitsets für Sperr-/Ausweichtage, Commit/Rollback per `Array.Copy`/`Span`, **keine Allokation im Hot-Path**. Aufwendiger, aber deutlich bessere Parallel-Skalierung. |

**Wichtig in beiden Fällen:** Die Semantik der Kostenfunktion muss exakt erhalten bleiben, inklusive Eigenheiten wie „Spielliste je Mannschaft nach Datum sortiert, undatierte vorne", „Koppel = Nachbarspiel in dieser Liste", Rundungen und Reihenfolge der Kostenarten (Details in [PlanTypes](Dateien/PlanTypes.md)).

**Empfehlung:** **B**, abgesichert durch **Paritätstests**: Für eine Sammlung realer click-TT-Dateien und fest vorgegebener Pläne muss die C#-Kostenfunktion exakt dieselben Teilkosten liefern wie Delphi. Dafür brauchen wir **Referenzdaten aus der Delphi-Version** (siehe Phase 0).

**Entscheidung (27.09.2026):** **Option B – datenorientiert** (`PlanDefinition` + `PlanSolution` pro Worker).
**Parität (Frage 5), angepasst am 27.09.2026:** Referenz ist die Original-Exe 24.5.1.0. Sie zeigt Kosten nur gerundet an, ein Delphi-Build mit exaktem Kostenexport ist nicht vorgesehen. Deshalb gilt für jeden Referenzplan:
- **Exakt gleich:** Anzahl der Verstöße und Soll-/Gesamtzahl (`Fehler /AllCount`) je Mannschaft und Kostenart sowie die Anzahl harter Fehler.
- **Gleich nach Formatierung:** Kostenwerte je Zelle, Zeilen- und Spaltensummen und die Gesamtkosten müssen, mit `MyFormatFloatShort` (de-DE) formatiert, **dieselbe Zeichenkette** ergeben wie in der Exe.
- **Ergänzend:** Die Reihenfolge der Pläne nach Gesamtkosten muss übereinstimmen. Kostenarten, bei denen die Rundung Abweichungen verdecken könnte (Werte ≥ 100 000), werden zusätzlich mit veränderten Gewichtungen geprüft, damit die Werte in einen genau angezeigten Bereich fallen.
Die Referenzwerte werden per Bildschirmsteuerung aus dem Kosten-Tab abgelesen (Druck nach PDF scheitert an Befund #31); Ablauf in `Referenz/README.md`. Ohne grüne Paritätstests ist Phase 2 nicht abgeschlossen.

---

### E8 – Dateiformate und Kompatibilität · Status: **entschieden (27.09.2026)**
| Datei | Richtung | Vorschlag |
|---|---|---|
| click-TT-Export (XML, Wurzel `TT`) | lesen | **Pflicht, 100 % kompatibel** |
| CSV-Export für click-TT-Import | schreiben | **Pflicht, byte-genau** (Spalten, Trennzeichen, Datumsformat, Encoding klären) |
| `<Datei>.modifications` (Diff-XML) | lesen + schreiben | Lesen **Pflicht** (Bestandsdaten der Anwender); Schreiben im selben Format (v1), damit Delphi- und C#-Version parallel nutzbar sind |
| `AndiGenerator.options` (XML, iso-8859-15, Delphi-Enum-Namen als Werte) | lesen + schreiben | Enum-Namen (`coNormal`, `mktHalleBelegt`, `rpCorona` …) als feste Zeichenketten beibehalten; Encoding beim Schreiben: bleibt iso-8859-15 oder UTF-8 (klären) |
| Gespeicherte Pläne `*.xml` in `%LOCALAPPDATA%\Andi-Generator\<Liga Jahr>\` | lesen + schreiben | kompatibel; plattformabhängiges Basisverzeichnis; Dateinamenkodierung (`#` + 3-stelliger Code) beibehalten |
| Manueller Plan (`<andigenerator><plan>`) | lesen + schreiben | kompatibel |
| Registry-Wert `lastSearch` | – | ersetzt durch Einstellungsdatei; einmalige Übernahme unter Windows optional |

**Empfehlung:** Volle **Lese-Kompatibilität** mit allen Formaten; **Schreiben im Originalformat** in Release 1, damit Anwender gefahrlos wechseln können. Ein neues Projektformat (z.B. eine Datei statt `.modifications` neben der Quelle, nötig für Mobile) erst später und zusätzlich.

**Entscheidung (27.09.2026):** **Lesen und Schreiben aller Originalformate** in Release 1 (Frage 11), damit Delphi- und C#-Version parallel nutzbar sind. Die Optionsdatei wird weiterhin in **iso-8859-15** geschrieben; beim Lesen werden iso-8859-15 und UTF-8 akzeptiert. CSV-Export: wie Delphi **Windows-1252 ohne BOM** (`TStringList.SaveToFile` ohne Encoding). Das muss noch mit einem echten click-TT-Import bestätigt werden (Frage 12).

---

### E9 – Umgang mit Fehlern und Eigenheiten des Originals · Status: **entschieden (27.09.2026)**
Bei der Analyse wurden ca. 50 Auffälligkeiten gefunden (Liste in Abschnitt 6). Sie lassen sich drei Klassen zuordnen:

| Klasse | Beispiele | Vorschlag |
|---|---|---|
| **1 – Abstürze/Speicherfehler** | Array-Überlauf bei > 31 Mannschaften, Division durch 0, Zugriff auf `nil`-Default-Daten, Race `ReInit`→`SetMaxOption` | **Sofort beheben** (in C# ohnehin Exceptions) |
| **2 – UI-/Bedienfehler** | ID-Eindeutigkeitsprüfung vergleicht Namen, Umbenennung zieht Setzliste nicht nach, X-Schließen = „Ja", `isDefault` schreibt Daten | **Beheben**, im Änderungsprotokoll dokumentieren |
| **3 – Verhaltensändernd in Kostenfunktion/Suche** | `assignedGame`-Rückzeiger (Z. 8137), Überlappung letzter Spieltag überschrieben statt summiert (Z. 3944), `DynamicThreads[0]` statt `[i]`, Zähler-Reset der Spezial-Insel wirkungslos, fehlender Spieltag bei ungerader Teamzahl im Raster | **Zuerst 1:1 nachbauen** (Paritätstests grün), dann einzeln per Schalter korrigieren und die Planqualität vergleichen |

**Empfehlung:** Vorgehen wie in der Tabelle. Für Klasse 3 jeweils eine Einzelentscheidung mit dir.

**Entscheidung (27.09.2026):** Vorgehen **nach Klassen** wie in der Tabelle. Klasse-3-Befunde (#3, #4, #5, #6, #9, #10) werden jeweils einzeln entschieden, sobald die Paritätstests grün sind; jeder bekommt einen Schalter `Compat.<Name>` (Standard: Original-Verhalten).
- **Limits (Frage 7):** Das Limit von 30 Mannschaften und die Beschränkung auf Spiellokal 1–5 werden **aufgehoben** (dynamische Größen); Befund #1 ist damit erledigt.
- **Corona-Rundenplanung (Frage 8):** `rpCorona` bleibt **vollständig erhalten**, inklusive Sonderabfrage und UI-Option. Aus Befund #29 wird damit nur der Corona-Teil migriert.

---

### E10 – Druck und Export · Status: **entschieden (27.09.2026)**
Das Original druckt direkt über den Windows-Drucker (7 Abschnitte, Hoch-/Querformat, fester Zoom, nur vertikaler Seitenumbruch, Inhalte werden rechts abgeschnitten).

| Option | Bewertung |
|---|---|
| A: **PDF-Export** mit SkiaSharp (`SKDocument`), dieselbe Zeichenroutine wie für den Bildschirm; danach Öffnen im System-Viewer zum Drucken | Plattformunabhängig, auch auf Mobile; bessere Qualität (Vektor); Seitenumbruch sauber lösbar. |
| B: Zusätzlich direkter Druck je Plattform | Viel Plattformcode, geringer Mehrwert. |
| C: Zusätzlich Excel-/CSV-Export der Pläne | Nützlich für Staffelleiter, geringer Aufwand. |

**Empfehlung:** **A (+ C optional)**. Kopfzeile mit Planname, Datum, Seitenzahl ergänzen.

**Entscheidung (27.09.2026):** **A + C.** Der PDF-Export (7 Abschnitte, sauberer Seitenumbruch horizontal und vertikal, Kopfzeile mit Planname/Datum/Seitenzahl) läuft über `SKDocument` mit derselben Zeichenroutine wie am Bildschirm; gedruckt wird über den System-Viewer. Dazu kommt ein Tabellenexport des Plans als CSV (UTF-8 mit BOM, Excel-tauglich) und als `.xlsx`. Für `.xlsx` ist eine MIT-lizenzierte Bibliothek vorgesehen (z.B. ClosedXML), vorbehaltlich E11. Direkter Plattformdruck ist nicht geplant.

---

### E11 – Lizenz und Bibliotheken · Status: **entschieden (27.09.2026)**
- Das Original steht unter **GPL v3**. Eine Portierung ist ein abgeleitetes Werk → **GPL v3** (sofern sie weitergegeben wird). Rücksprache mit dem Autor (Andreas Hofmann) ist empfehlenswert, auch wegen der Update-Adresse und des Namens.
- Vorgeschlagene Bibliotheken, alle GPL-kompatibel: Avalonia (MIT), SkiaSharp (MIT), CommunityToolkit.Mvvm (MIT), xUnit (Apache 2.0), BenchmarkDotNet (MIT).
- **Nicht** vorgesehen: Bibliotheken mit eigenen kommerziellen oder „Community"-Lizenzen (z.B. QuestPDF, Avalonia TreeDataGrid/Accelerate), weil die GPL-Kompatibilität unklar ist.

**Frage an dich:** Ist die neue App für die Weitergabe (Vereine/Verbände) gedacht oder für den eigenen Gebrauch? Gibt es Kontakt zum Autor?

**Entscheidung (27.09.2026):** **Öffentliche Weitergabe** an Vereine und Verbände, daher **GPL v3** für die gesamte Solution: öffentliches Quellcode-Repository, Lizenztext und Copyright-Hinweis auf das Original (Andreas Hofmann) in der App (Über-Dialog) und im Repository. **Kontakt zum Autor besteht bereits**; Name, Update-Adresse und Rollenverteilung werden mit ihm abgestimmt. Zulässig sind nur Bibliotheken mit MIT-, Apache-2.0-, BSD- oder LGPL-Lizenz; jede neue Abhängigkeit wird in einer `THIRD-PARTY-NOTICES`-Datei geführt. **Präzisiert (01.10.2026):** Die Lizenzregel gilt für alles, was mit dem Programm ausgeliefert wird (Bibliotheken, Schriften, Laufzeit) und für Pakete, die im Quellcode als Bibliothek verwendet werden. **Ausgenommen sind reine Entwicklungswerkzeuge**, die nur beim Bauen laufen und nicht ausgeliefert werden (Analyzer über `GlobalPackageReference`, Test- und Build-Werkzeuge); sie werden trotzdem in `THIRD-PARTY-NOTICES.md` mit Lizenz geführt. Anlass: SonarAnalyzer.CSharp steht seit 10.33 unter der Sonar Source-Available License; bewusst beibehalten, weil er nur zur Build-Zeit läuft (siehe dort).

---

### E12 – Verteilung und Updates · Status: **entschieden (27.09.2026)**
| Plattform | Vorschlag |
|---|---|
| Windows | self-contained, signiertes Installationspaket (MSIX oder Setup) bzw. ZIP; Updates über ein Update-Framework (z.B. Velopack) oder den bestehenden Mechanismus (INI mit Version + URL) |
| macOS | signiertes und notarisiertes `.app` im `.dmg` (Apple-Entwicklerkonto nötig) |
| Linux | AppImage und/oder Flatpak |
| Android/iOS | Stores (Entwicklerkonten nötig) |

Der Updatecheck des Originals (`https://sv-schwaig.de/download/generator/updateinfo.ini`, höchstens alle 2 Tage) wird durch einen asynchronen `HttpClient`-Check mit Timeout ersetzt; die URL aus dem Internet wird vor dem Öffnen geprüft.

**Frage an dich:** Wer hostet künftig Downloads und Update-Info?

**Entscheidung (27.09.2026):**
- **Hosting:** **GitHub Releases** im öffentlichen Repository, Builds per CI (GitHub Actions) für win-x64, osx-arm64/osx-x64 und linux-x64. sv-schwaig.de verlinkt darauf (mit dem Autor abstimmen).
- **Updates:** **Velopack** (MIT) mit GitHub Releases als Quelle, Update auf Knopfdruck. Der alte INI-Mechanismus entfällt.
- **Signierung:** Die Beta wird **zunächst unsigniert** ausgeliefert. Ob signiert wird (Windows-Zertifikat, Apple-Notarisierung), entscheiden wir **vor der öffentlichen Freigabe** (offener Punkt für Phase 8/9).

---

### E13 – Sprache, Benennung, Lokalisierung · Status: **entschieden (27.09.2026)**
- **Oberfläche:** Deutsch (wie Original). Texte trotzdem in Ressourcendateien, damit spätere Übersetzungen möglich sind?
- **Code-Bezeichner:** Das Original mischt Deutsch/Englisch (`Mannschaft`, `Kosten`, `Wunschtermin`, `game`, `teamId`). Vorschlag: **Englische Bezeichner im Code**, mit einem **Glossar** der Fachbegriffe (Koppeltermin = `HomeCoupleDate`, Auswärtskoppel = `AwayCouple`, Sperrtermin = `BlockedDate`, Ausweichtermin = `AlternativeDate`, Pflichtspieltag = `MandatoryGameDay`, Nachbarmannschaft = `SisterTeam`, Setzliste = `Ranking` …). Die Fachbegriffe in der UI bleiben deutsch.

**Entscheidung (27.09.2026):**
- **Fachbegriffe im Code auf Deutsch** (z.B. `Mannschaft`, `Spiel`, `Koppeltermin`, `Sperrtermin`, `Ausweichtermin`, `Pflichtspieltag`, `Nachbarmannschaft`, `Setzliste`, `Kostenart`), damit Code, Original und Fachsprache übereinstimmen. **Technische Begriffe** und .NET-Muster bleiben englisch (`ViewModel`, `Service`, `Repository`, `Load/Save`, `Engine`, Projektnamen aus E5). Bezeichner werden ohne Umlaute geschrieben (`ae/oe/ue/ss`, z.B. `Auswaertskoppel`, `Gewichtung`), um Encoding-Probleme in Werkzeugen zu vermeiden. Ein kurzes Glossar Original-Bezeichner → C#-Bezeichner wird trotzdem geführt.
- **Oberflächentexte** liegen in `.resx`-Ressourcen; Release 1 gibt es nur auf Deutsch.
- **Entwickler-Werkzeuge (Frage 15):** Profiling-Dialog und Testdatengenerator werden **nicht** in die App übernommen, sondern gehen in `AndiGenerator.Benchmarks` bzw. `AndiGenerator.Cli`.

---

### E14 – Automatische Gewichtungsanpassung (Erweiterung nach Release 1) · Status: **entschieden (27.09.2026)**
**Anlass (Peter):** Wer im Frontend die Gewichtungen nachschärft, bekommt oft deutlich bessere Pläne. Ziel ist dabei nicht eine kleinere Kostensumme, sondern **weniger Kollisionen**, also kleinere Verstoß-Anzahlen (z.B. weniger verletzte Sperrtermine). Die Performance-Messung stützt das: Bei M1 war der beste Plan nach ca. 15 s erreicht, danach gab es 4 Minuten lang keine Verbesserung mehr (lokales Optimum).

**Idee:** Ein Automatismus variiert die Gewichtungen selbst.
1. **Getrennte Zielgröße:** Die Suche optimiert weiter die gewichtete Kostensumme. Die Frage, ob ein Plan „besser“ ist, beantwortet aber ein eigenes Qualitätsmaß aus den **Verstoß-Anzahlen je Kostenart** in konfigurierbarer Rangfolge (lexikografisch, z.B. harte Fehler > Hallenbelegung > Sperrtermine > …).
2. **Adaptive Gewichte** („Guided Local Search“ / adaptive Straffunktionen): Kostenarten mit hartnäckigen Verstößen werden schrittweise höher gewichtet und später zurückgesetzt.
3. **Inseln mit unterschiedlichen Gewichtungsprofilen**, die ihre besten Pläne austauschen. Das verallgemeinert die Spezial-Insel des Originals.

**Einordnung:** Nicht in Release 1 (dort gilt Funktionsgleichheit, E7/E9). Die Architektur muss es aber **ohne Umbau** erlauben:
- Die Engine bekommt die Gewichtung als austauschbares, unveränderliches Objekt **pro Insel** (nicht global). Wechsel zur Laufzeit bleiben möglich (Live-Übernahme, Frage 9).
- Die Kostenberechnung liefert neben der Summe immer auch den **Vektor der Anzahlen je Kostenart** (existiert im Original als `TKostenValue.Anzahl`) und hält ihn im Snapshot des besten Plans vor.
- Das Vergleichskriterium „besserer Plan“ ist eine austauschbare Strategie (`IPlanComparer`): Standard = Kostensumme (Original), später lexikografisch nach Anzahlen.
- Die Insel-Steuerung (Neustart, Austausch, Spezial-Insel) wird als austauschbare Strategie gekapselt (`IIslandPolicy`).
- Das CLI-Werkzeug (E5) kann Gewichtungsprofile über mehrere Läufe vergleichen und bildet damit die Grundlage für Experimente.

**Rangfolge „besserer Plan“ (Vorgabe Peter, 27.09.2026)**, lexikografisch ausgewertet: Eine Stufe zählt erst, wenn alle höheren gleich sind.

| Stufe | Kriterium | Kostenart(en) im Original | Ziel |
|---|---|---|---|
| **A1** | Alle Begegnungen terminiert | ungültige Spiele / harte Fehler (undatierte Spiele, ungültige Termine) | **0 – Pflicht** |
| **A2** | Hallenbelegung | Hallenbelegung | **0, wann immer möglich** |
| **A3** | Parallele Spiele | parallele Spiele | so wenig wie möglich |
| **A4** | Paarungen von Mannschaften desselben Vereins am Anfang | Vereinsinterne Spiele am Anfang (Plan-Kostenart) | **einhalten** |
| **A5** | Letzter Pflichtspieltag wird von allen Mannschaften wahrgenommen (damit nicht einige Mannschaften schon fertig sind, während andere noch spielen) | Pflichtspieltage (`mktMandatoryGames`), insbesondere der letzte Pflichtzeitraum der Runde | **einhalten**; Ausnahme bei ungerader Mannschaftszahl, siehe unten |
| B1 | Sperrtermine | Sperrtermine | möglichst 0, aber **Ermessenssache**: Bei sehr vielen gemeldeten Sperrterminen (z.B. 100+) ist ein Rest vertretbar. Vorschlag: Bewertung relativ zur Zahl der gemeldeten Sperrtermine (das Original zeigt schon „Verstöße /gemeldet“, z.B. `5 /178`) |
| B2 | Ausweichtermine | Ausweichtermine | so wenig wie möglich |
| C | Alle übrigen Kostenarten (3-Tage-Abstand, 2 Spiele pro Woche, Spielverteilung, H/A-Wechsel/-Abstand/-Ungleichheit, Koppel, 60 km, Pflichtspieltage, Überlappung/Länge Spieltage …) | – | „nice to have“, je kleiner desto besser (hier genügt die gewichtete Summe) |

**Pflichtspieltag bei ungerader Mannschaftszahl (Vorgabe Peter):** Am letzten Pflichtspieltag spielen alle Mannschaften. Bei ungerader Zahl ist eine Mannschaft zwangsläufig spielfrei. Diese Mannschaft soll dann **möglichst am vorletzten Spieltag** spielen.
- *Verhalten des Originals:* Die Kostenart zählt nur die fehlenden Spiele je Mannschaft im Pflichtzeitraum (`fehlende² · 1000 · Faktor`). Bei ungerader Zahl wird die spielfreie Mannschaft also **immer** bestraft, obwohl es unvermeidbar ist. Beispiel: Referenzfall R3 (9 Mannschaften), Tlpg Vsxc „1 Spiel(e) zu wenig vom Mo 12.04.2027 – So 18.04.2027“ = 100 T. Das verzerrt den Kostenvergleich, weil ein fixer Sockelbetrag die eigentlich interessanten Verstöße überlagert. Einen Hinweis „vorletzter Spieltag“ gibt es nicht. Der Erststart-Assistent empfiehlt nur, den Zeitraum von Hand zu verlängern.
- *Vorschlag für die Erweiterung:* Die Kostenart Pflichtspieltage erkennt den unvermeidbaren Fall selbst: Bei ungerader Mannschaftszahl und einem Pflichtzeitraum mit 1 Spiel ist genau eine fehlende Mannschaft zulässig, wenn diese im vorangehenden Spieltag (Woche davor) gespielt hat. Sonst wird wie bisher bestraft. In Release 1 bleibt das Originalverhalten (Parität, E7/E9). Die neue Regel kommt als Schalter wie die Klasse-3-Korrekturen.

**Folgerungen für den Automatismus:**
- Stufe A ist ein **Muss**. Ein Plan, der A verletzt, ist schlechter als jeder Plan, der A erfüllt, egal wie gut der Rest ist. Die Suche soll erst A erfüllen und dann B und C verbessern, ohne A wieder zu verletzen.
- Die gewichtete Kostensumme bleibt als Steuergröße der Suche erhalten. Die Rangfolge entscheidet, welcher Plan „der beste“ ist und welche Gewichte der Automatismus anhebt: zuerst die der höchsten Stufe mit Verstößen.
- Die Rangfolge wird **konfigurierbar** (Standard = obige Tabelle), weil andere Staffelleiter andere Schwerpunkte setzen könnten.

**Entscheidung (27.09.2026):** Der Automatismus wird eine **vollautomatische Sonderfunktion** (eigener Modus neben der normalen Generierung). Er wird eingebaut, **sobald die Originalfunktion nachweislich hergestellt ist** (Paritätstests grün, Parallelbetrieb abgeschlossen), also als Folgestufe von Release 1 (Phase 10). Die normale Generierung bleibt unverändert und originalgetreu. Die Sonderfunktion variiert die Gewichtungen selbständig nach der Rangfolge A → B → C und liefert den nach dieser Rangfolge besten Plan. ~~Ist mit „letzter Spieltag eingehalten“ die Kostenart „Überlappung letzter Spieltag“ gemeint?~~ → Nein, gemeint ist der letzte Pflichtspieltag (A5).

### E15 – Anordnung der Ansichten im Hauptfenster · Status: **entschieden (28.09.2026)**

Im Original zeigt das Hauptfenster die Ansichten (Abweichungen/Kosten, Plan, Spieltage, …) als Reiter; sichtbar ist immer nur einer. Wunsch (Peter): den laufenden Generierungsvorgang in mehreren Ansichten **gleichzeitig** beobachten.

**Entscheidung (28.09.2026):**
- **Andock-Layout** mit **Dock.Avalonia** (MIT, vgl. E11; Pakete `Dock.Avalonia`, `Dock.Avalonia.Themes.Fluent`, `Dock.Model.Mvvm`): Jede Ansicht ist ein Dokument, das als Reiter, nebeneinander/untereinander angedockt oder als eigenes Fenster (z. B. auf einem zweiten Bildschirm) angezeigt werden kann. Dieselbe Ansichtsart darf mehrfach geöffnet sein.
- **Planquelle je Ansicht:** Jede Ansicht wählt selbst, welchen Plan sie zeigt – die laufende Generierung (aktualisiert sich bei jeder Verbesserung), den in click-TT vorhandenen Plan oder einen gemerkten Plan. So lassen sich z. B. die Kosten des laufenden Plans neben denen eines gemerkten Plans vergleichen.
- Die Ansichtslogik liegt in `AndiGenerator.Presentation` (ViewModels, abhängig von `Dock.Model.Mvvm`, ohne Avalonia-Steuerelemente); Views in `AndiGenerator.UI`, Programmstart in `AndiGenerator.Desktop`.
- Später (nicht im ersten Gerüst): Speichern/Wiederherstellen der Anordnung, Gewichte per Klick in der Kostenansicht ändern (Phase 5).


### E16 – Programmname · Status: **entschieden (29.09.2026)**

Die Portierung soll sich deutlich vom Original unterscheiden, ohne ihre Herkunft zu verbergen. „AndiGenerator V2“ wurde verworfen, weil es wie eine Folgeversion des Originalautors klingt (vgl. GPL-3.0 §7c).

**Entscheidung (29.09.2026, Peter):** **AndiGenerator.NET**.
- Sichtbar: Fenstertitel, Dialog „Über“, Programmdatei `AndiGenerator.NET.exe`, Produktname der Programmdateien, Dateiköpfe im SPDX-Format nach der REUSE-Spezifikation (`SPDX-FileCopyrightText: 2017 Andreas Hofmann`, `SPDX-FileCopyrightText: 2026 Peter Buchmann`, `SPDX-License-Identifier: GPL-3.0-only`; von StyleCop über `stylecop.json` bei jedem Build geprüft; Skripte unter `tools/` sind reine Neuentwicklungen und nennen nur Peter Buchmann).
- Eigener Datenordner `%LOCALAPPDATA%\AndiGenerator.NET` (vorher `AndiGeneratorNeu`); beim ersten Start werden die Staffelordner von dort einmalig übernommen (ohne Überschreiben, der alte Ordner bleibt unverändert). Build-Ausgaben unter `%LOCALAPPDATA%\AndiGenerator.NET\artifacts`.
- **Unverändert** bleiben die Dateiformate des Originals (`AndiGenerator.options`, `<andigenerator>`-XML, `.modifications`; E8) und die internen Projekt- und Namensräume `AndiGenerator.*` (technische Bezeichner, für Anwender unsichtbar; eine Umbenennung brächte nur Aufwand).
- Herkunft: Über-Dialog, `LIZENZ.md`, `Doku/ENTSTEHUNG.md`.
---

## 5. Migrations-Fahrplan (Phasen)

| Phase | Inhalt | Ergebnis / Abnahmekriterium | Grober Aufwand |
|---|---|---|---|
| **0 – Entscheidungen & Referenzdaten** | E1–E13 entscheiden. **5–10 reale click-TT-Dateien** sammeln (kleine/große Staffeln, mit Koppel-/Auswärtskoppel-/Nachbarmannschaften). Aus Delphi exportieren: Pläne (XML), CSV, Kosten je Kostenart und Mannschaft (Screenshot/Druck bzw. kleines Delphi-Hilfsprogramm), Pläne/s-Messung. | Entscheidungsprotokoll, Referenz-Datensatz, Performance-Basislinie | 1–2 Wochen |
| **1 – Domain + Persistence** (abgeschlossen 27.09.2026) | Fachmodell, click-TT-Import, `.modifications` Diff/Merge, Optionen, gespeicherte Pläne, CSV-Export | Round-Trip-Tests: Delphi-Dateien lesen → schreiben → identisch | 2–3 Wochen |
| **2 – Engine einsträngig** | Kostenfunktion (21 Kostenarten + harte Fehler), inkrementeller Cache, Füll-Algorithmus, Raster, Neu-Würfeln-Strategien | **Paritätstests grün**: gleiche Kosten wie Delphi für alle Referenzpläne | 4–6 Wochen (größter Block) |
| **3 – Engine parallel + Tuning** | Inseln/Worker/Optimizer, Pause/Re-Init, CLI, BenchmarkDotNet; JIT vs. AOT messen | **Performance:** Pläne/s pro Kern in derselben Größenordnung wie das Original (Richtwert ≥ 80 %, kurze Läufe von 1–2 Min genügen). **Optimierungsqualität** (getrennt davon): Läufe bis zur Konvergenz je Staffel; erreichte Kosten bzw. Verstöße mindestens gleich gut wie im Original, Zeit bis zur Konvergenz vergleichbar (statistisch über mehrere Läufe, abhängig von der Komplexität der Staffel) | 2–3 Wochen |
| **4 – UI-Grundgerüst** (abgeschlossen 28.09.2026) | Hauptfenster, Öffnen/Neu, Start/Pause, Plan-Auswahl, Optimierungsstatus, Einstellungen (DialogOptions) | Plan laden, optimieren, Ergebnis sehen und exportieren – ohne Datendialoge | 2–3 Wochen |
| **5 – Plan-Anzeige & Diagramme** (abgeschlossen 28.09.2026) | 5 Tabs aus `PlanPanel` (Terminwünsche, Nachbarmannschaften, Kosten-Heatmap mit Klick-Gewichtung, Terminplan, Diagramme) auf Skia | Visuelle Abnahme gegen Original-Screenshots | 3–4 Wochen |
| **6 – Datendialoge** (abgeschlossen 29.09.2026: Seiten-Framework, Speichern als `.modifications`, alle 13 Seiten samt Bearbeitungsdialogen, Erststart-Assistent mit Bearbeiten-Knöpfen; Befunde #16, #21, #22, #23 behoben, #27 teilweise. **Abgleich mit dem Original:** 14 im Original gemachte Bearbeitungen (`Referenz/datendialoge`) ergeben inhaltsgleiche `.modifications`, bei D03 bis auf die gewollte Korrektur #21; 745/745 Tests grün, 0 Warnungen) | Seiten-Framework + 13 Seiten + EditOne-Dialoge + Erststart-Assistent + gespeicherte Pläne | Alle Bearbeitungen erzeugen identische `.modifications` wie Delphi | 4–5 Wochen |
| **7 – Export, Druck, Anleitung** (begonnen 29.09.2026: Druckmodell und Seitenumbruch in `Rendering`, Druckauswahl, PDF über SkiaSharp mit allen 7 Abschnitten; Terminwunschraster und Diagramme zeichnen Bildschirm und Ausdruck mit derselben Routine (`Diagrammzeichner`, `Terminwunschzeichner` in `Rendering`), im Ausdruck jedes Diagramm einzeln und bei Bedarf verkleinert; Dialog „Über“ mit Urhebern und GPL-Hinweisen (`Doku/ENTSTEHUNG.md`); Excel-Export (eigener xlsx-Schreiber ohne Fremdbibliothek: Übersicht, Spielplan und Mannschaftspläne als filterbare Listen mit echten Datums- und Zeitwerten, Kostentabelle mit Hinterlegung); Anleitung `Doku/ANLEITUNG.md` mit 17 Bildschirmfotos und daraus `Doku/Anleitung.pdf` (30 Seiten, `tools/anleitung`), im Programm über „Anleitung“ (30.09.2026). Der Updatecheck wandert nach Phase 8 (Velopack/GitHub Releases)) | PDF-Export (7 Abschnitte), Druckauswahl, Anleitung | – | 1–2 Wochen |
| **8 – Plattformen & Auslieferung** | Pakete für Windows/macOS/Linux, Signierung, ggf. Tablet | Installierbare Builds | 1–2 Wochen |
| **9 – Parallelbetrieb/Beta** | Echte Staffelleiter planen mit beiden Versionen; Klasse-3-Bugfixes einzeln aktivieren | Freigabe | 2–4 Wochen |
| **10 – Sonderfunktion Auto-Gewichtung (E14)** | Qualitätsmaß nach Rangfolge A/B/C, adaptive Gewichte je Insel, Pflichtspieltag-Regel für ungerade Mannschaftszahl (Befund #33, als Schalter) | Auf den Referenz- und Testdaten bei Läufen bis zur Konvergenz im Mittel weniger Verstöße in Stufe A/B als die normale Generierung | 3–5 Wochen |

**Gesamtaufwand grob:** ca. 22–34 Personenwochen für Release 1 (Desktop). Grundlage sind die Einschätzungen in den Einzeldokus: 1 × XL (PlanTypes), 3 × L (AndiGeneratorMain, PlanPanel, Druck), ca. 15 × M, Rest S.

---

## 6. Konsolidierte Liste der Auffälligkeiten im Original
(Details und Zeilennummern in den jeweiligen Einzeldokus; Klasse gemäß E9)

| # | Datei | Befund | Klasse |
|---|---|---|---|
| 1 | PlanTypes Z. 5235/6120 | Hartes Limit 30 Mannschaften (`MAX_MANNSCHAFT`, Exception nur in „Abstand H/A“); Auswärtskoppel-Kosten prüfen nicht und schreiben bei > 31 Mannschaften über das Array hinaus | 1 |
| 2 | PlanTypes Z. 6509 | Division durch 0 in „Spielverteilung", wenn ein Team keine Spiele hat | 1 |
| 3 | PlanTypes Z. 8137 | `setDate` löscht `assignedGame` des Wunschtermins ohne Besitzprüfung → Termin gilt ggf. fälschlich als frei – **korrigiert** (Entscheidung 11.10.2026, `Korrekturen.WunschterminNurVomEigentuemerFreigeben`) | 3 |
| 4 | PlanTypes Z. 3944 | Überlappungskosten letzter Spieltag überschrieben statt summiert – **korrigiert** (Entscheidung 11.10.2026, `Korrekturen.LetzteUeberlappungSummieren`); die Kosten können dadurch etwas höher sein als im Original | 3 |
| 5 | PlanTypes Z. 1436 | Bei ungerader Teamzahl fehlt im Raster ein Spieltag – **korrigiert** (Entscheidung 11.10.2026, `Korrekturen.VollstaendigesRaster`) | 3 |
| 6 | PlanTypes Z. 4695 | Auswärtskoppel-Pfad kann bereits datierte Spiele neu terminieren – **korrigiert** (Entscheidung 11.10.2026, `Korrekturen.AuswaertskoppelNurOffeneSpiele`) | 3 |
| 7 | PlanTypes Z. 8562 | Fehlendes Freitags-Attribut → `false` statt Standard `true`; Ladefehler verschluckt | 2 |
| 8 | PlanTypes (CSV) | Lücken in der Nummerierung; undatierte Spiele mit `DateBegin` exportiert | 2 |
| 9 | PlanMainThread Z. 199 | `DynamicThreads[0]` statt `[i]` → 1/3-Grenze wirkungslos – **in C# korrigiert** (Entscheidung 27.09.2026, `Insel.DynamischeAnpassen`) | 3 |
| 10 | PlanOptimizer Z. 185 | Zähler-Reset der Spezial-Insel wirkungslos → nach erster Schwelle nie mehr Neustart „leer" – **in C# korrigiert** (Entscheidung 27.09.2026, `Insel.SeitNeustart`) | 3 |
| 11 | PlanOptimizer/PlanMainThread | Race `ReInit` → `SetMaxOption` → mögliche Zugriffsverletzung; `ReInitAll` ohne Lock (**in 26.7.1.0 behoben**; dazu Hänger durch nicht freigegebene Sperren bei Ausnahmen) | 1 |
| 12 | PlanTypes | Globales `Random` aus allen Threads; `SetThreadType` ohne Lock | 1 |
| 13 | PlanPanel Z. 1784/1816, 2586, 2599 | Formularbreite versehentlich gesetzt; Größenänderung beim Zeichnen; modaler Dialog während Iteration | 2 |
| 14 | PlanPanel Z. 2931–3038, 1947 | Doppelte Vorrunden-Auswertung; Legende passt nicht zu Farben | 2 |
| 15 | PrintUtil Z. 386, 244 | Y-Umrechnung mit X-Faktor; leere Zusatzseite; kein Clipping; gewählte Ausrichtung überschrieben | 2 |
| 16 | DialogPanelTeams Z. 159/244 | ID-Eindeutigkeitsprüfung vergleicht Namen; Umbenennung zieht Setzliste/Vorgaben nicht nach – **in C# behoben** (28.09.2026: ID wird mit IDs verglichen; Umbenennung zieht Setzliste, Heimrecht, 60 km, Auswärtskoppeln und vorgegebene Spiele nach) | 2 |
| 17 | DialogPanelRanking Z. 110 | Duplikate bei Lücken in `rankingindex`; Drop unter letztem Eintrag → Exception | 1 |
| 18 | DialogPanelHomeDaysDetail Z. 92 | Doppelspieltag-Prüfung testet falsche Variable; Termine nach Tag 360 gehen verloren; ein Termin/Tag | 2 |
| 19 | DialogPanelHomeCoupleCompactDetail | Kombinationen außerhalb der 13er-Liste werden gelöscht; zweite Anfangszeit 00:00 | 2 |
| 20 | DialogPanelAuswaertsKoppelDetail Z. 470/503, HomeCoupleCompactDetail Z. 571, SisterTeamsDetail | Absturz bei fehlenden Default-Daten | 1 |
| 21 | DialogPanelHomeRightDetail Z. 71 | Fehlendes Attribut → „Vorrunde: 0" statt „Automatisch" – **in C# behoben** (29.09.2026: fehlendes Attribut wird als „Automatisch“ angezeigt und bleibt ohne Änderung fehlend; neue Mannschaften erhalten wie beim click-TT-Import `homerights="-1"`; Werte außerhalb der Liste bleiben erhalten) | 2 |
| 22 | DialogPanelFreeDays / LocationsCompactDetail | Freie Tage ohne Wunschtermin gelöscht; doppelte Zeilenschlüssel – **in C# behoben** (28.09.2026: freie Tage bleiben erhalten, eine Zeile je Heimtermin) | 2 |
| 23 | Panel-Framework | `isDefault` ruft `FormToData` auf (Anzeigen verändert Daten); „Standard" uneinheitlich; Single-Host validiert nicht – **in C# behoben** (28.09.2026: `IstStandard` verändert keine Daten, Seitenwechsel nur mit gültigen Eingaben) | 2 |
| 24 | DialogSavePlan Z. 133 | Klick in leeren Listenbereich → Zugriffsverletzung | 1 |
| 25 | DialogGetUpdates | `TerminateThread`; Fehler → „ist aktuell"; Versionsvergleich 1.2.0.1 vs 1.2; URL ungeprüft an ShellExecute | 1/2 |
| 26 | DialogEditSisterTeam Z. 204, DialogEditOneAuswaertsKoppel, DialogEditOneHomeDay | Row-Index außerhalb; leerer 4. Eintrag → `sameday=3`; Altwerte bleiben erhalten | 2 |
| 27 | EditMandatoryDatesDialog, DialogQuestionUseUserOptions, DialogProfile | Exception bei Wert außerhalb 1–10; X = „Ja"; Division durch 0 – Pflichtspieltag **in C# behoben** (28.09.2026: Anzahl auf 1–10 begrenzt), Rest offen | 2 |
| 28 | andigenerator64.manifest | `processorArchitecture="ia64"` statt `amd64` | – |
| 29 | Toter Code | `DialogCreateTestData`, `DialogPanel.dfm`, `DialogPanel60km.dfm` | nicht migrieren; **Corona-Sonderfall wird migriert** (E9) |
| 30 | PlanTypes (CSV) | CSV-Kopfzeile hat 15 Felder, Datenzeilen 16 (abschließendes `;`) – für Byte-Parität beibehalten | – (Eigenheit) |
| 31 | Druck (PrintUtil/Main) | Wechsel des Druckers im Druckdialog (z.B. auf „Microsoft Print to PDF“) → „Ausgewählter Drucker ist ungültig“ / „Operation auf ausgewähltem Drucker nicht verfügbar“; gedruckt werden kann nur auf den Windows-Standarddrucker | 2 (entfällt mit PDF-Export, E10) |
| 32 | PlanDataObjects/PlanTypes (Import) | Mannschaftsnamen im click-TT-Export teils mit führendem Leerzeichen; das Original trimmt beim Laden, CSV und `.modifications` nutzen den getrimmten Namen | – (Eigenheit, beibehalten) |
| 33 | PlanTypes (`mktMandatoryGames`) | Bei ungerader Mannschaftszahl wird die am Pflichtspieltag zwangsläufig spielfreie Mannschaft immer bestraft (z.B. R3: 100 T); keine Regel „spielfreie Mannschaft spielt am vorletzten Spieltag“ – **Regel eingebaut** (Entscheidung 11.10.2026): bei ungerader Zahl darf in einem Pflichtzeitraum mit einem Spiel die erste Mannschaft fehlen, die in der Woche davor gespielt hat; Einstellung `SpielfreiAmPflichtspieltag` (Standard an, Attribut `odd-team-free` nur bei „aus“ in der Optionsdatei) | 3 (fachliche Erweiterung, siehe E14/A5) |
| 34 | AndiGeneratorMain (`OpenFile`) | Dialog „Benutzereinstellungen“: **„Nein, die Standardeinstellungen verwenden“ setzt die Optionen zurück und speichert sie sofort**, ohne Warnung und ohne Sicherung. Die gespeicherten Einstellungen der Staffel sind danach verloren (am 27.09.2026 bei den Referenzmessungen für 19 Staffeln passiert). C#: nie stillschweigend überschreiben; „Standard nur für diese Sitzung“ anbieten, vor dem Überschreiben sichern | 2 |
| 35 | AndiGeneratorMain (`GetCurrentPlanDirectory`), AndiGeneratorMain (`ButtonSaveClick`) | Staffelordner = `Name + ' ' + Jahr(Beginn)`: ein Plan ohne Namen/Beginn (z. B. „Neu“) landet im Ordner „ 1899“ (vorhanden). Gemerkte Pläne speichern keine Spiellokale (Namensvergleich im Dialog „Plan merken“: getrimmt, ohne Groß-/Kleinschreibung, mit Rückfrage vor dem Überschreiben). C#: Verhalten beim Lesen/Schreiben übernommen; Ordner ohne Staffelnamen später abfangen (ein führendes Leerzeichen im Namen ist unter Windows problematisch, OneDrive synchronisiert solche Namen z. B. nicht) | 1 |

---

## 7. Gesammelte offene Fragen an dich
**Scope & Produkt**
1. ~~Welche Zielplattformen in Release 1?~~ → Desktop, tablettauglich (E1)
2. ~~Gilt XAML als „andere Sprache“ (E3)?~~ → nein, AXAML erlaubt (E3)
3. ~~Für wen ist die App gedacht? Kontakt zum Autor?~~ → öffentlich (GPL v3), Kontakt besteht (E11)
4. ~~Wer hostet künftig Downloads und Update-Info?~~ → GitHub Releases + Velopack (E12)

**Funktionsgleichheit**
5. ~~Müssen die Kosten **numerisch identisch** zu Delphi sein?~~ → Anzahlen exakt, Kosten gleich nach Anzeige-Formatierung (E7, angepasst)
6. ~~Sollen Optimierungsläufe **reproduzierbar** sein (fester Seed)?~~ → optionaler Seed (E6)
7. ~~Bleibt das Limit von 30 Mannschaften bzw. Spiellokal 1–5?~~ → aufgehoben (E9)
8. ~~Soll die Corona-Rundenplanung erhalten bleiben?~~ → ja, vollständig (E9)
9. ~~Live-Übernahme geänderter Gewichtungen?~~ → ja, live wie im Original
10. ~~Neue Funktionen in Release 1?~~ → nein, erst Parität; Drag&Drop/Plan-Vergleich frühestens ab Release 2

**Daten**
11. ~~Müssen `.modifications`, Optionsdateien und gespeicherte Pläne lesbar und schreibbar bleiben?~~ → ja, beides; Optionen in iso-8859-15 (E8)
12. ~~CSV-Encoding für click-TT?~~ → **Windows-1252, CRLF, ohne BOM wird von click-TT akzeptiert** (belegt: `4. Kreisklasse.csv` kommt 1:1 als bestehender Plan im nächsten Export zurück). Schema des Exports: `TTGenerator.xsd` ist **nicht öffentlich verfügbar** (nur verlinkt). Der Import stützt sich auf die Delphi-Implementierung und die Testdaten.
13. ~~Reale click-TT-Dateien?~~ → **bereitgestellt** (50 Exporte, 21 `.modifications`, 18 CSV), siehe [TESTDATEN](TESTDATEN.md)

**Technik**
14. ~~Wie viele Kerne … einen frei lassen?~~ → alle minus einen, einstellbar (E6)
15. ~~Profiling-Dialog und Testdatengenerator?~~ → nur Entwickler-Werkzeuge (E13)
16. ~~Englische Code-Bezeichner mit Glossar?~~ → nein, deutsche Fachbegriffe, technische Begriffe englisch (E13)

---

## 8. Nächste Schritte (Stand nach den Entscheidungen vom 27.09.2026)
1. ~~**Testdaten**~~ → erledigt (27.09.2026): Inventar, Abdeckung und Referenz-Set R1–R10 in [TESTDATEN](TESTDATEN.md).
2. **Referenzdaten aus Delphi** (Phase 0): Zu jeder Testdatei in der Delphi-Version Plan-XML, CSV-Export und Teilkosten je Kostenart und Mannschaft erzeugen, dazu die Pläne/s-Basislinie auf Peters Rechner messen. Die Werte werden per Bildschirmsteuerung aus dem Kosten-Tab des installierten Originals abgelesen; Ablauf und Stand in [Referenz/README](../Referenz/README.md). **Erledigt: 25 Referenzfälle (R1–R26 ohne R23).** Offen: Pläne/s-Basislinie.
3. ~~**Solution-Gerüst** nach E5 anlegen~~ → erledigt (27.09.2026): `AndiGenerator.slnx` (.NET 10.0.401, Warnungen = Fehler, AOT-kompatible Bibliotheken, GPL-Header, `THIRD-PARTY-NOTICES.md`, Build-Ausgaben unter `%LOCALAPPDATA%\AndiGeneratorNeu`). **Phase 1 begonnen:** click-TT-Import (`ClickTtLeser`) und CSV-Export (`ClickTtCsvExport`); **Byte-Parität aller 17 vollständig terminierten CSV-Pläne** und Schichtenregeln (E5). **`.modifications` fertig** (27.09.2026): generischer Datenbaum `DatenKnoten` (1:1 `TDataObject`), click-TT → Basisbaum (`ClickTtNachPlanDaten`, inkl. Koppel-Zweitzeit, Doppelspieltage, Pflichtspielbereiche), Merge/Diff exakt nach Original, Lesen/Schreiben (`PlanDatenDatei`). Belegt durch Tests: **alle 21 `.modifications` byte-gleich zurückgeschrieben**, bei 20 Paaren `Diff(Merge(Basis, M), Basis) = M`, bei allen 21 stabiler Speicher-/Lade-Zyklus. **Optionsdatei fertig** (27.09.2026): Fachtypen `Gewichtung`, `MannschaftsKostenart`, `Rundenplanung`, `Berechnungsoptionen` (Domain), Datei `OptionenDatei` (Persistence, iso-8859-15) mit allen Lade-Eigenheiten des Originals (fehlendes `friday-is-part-of-weekend` = false, unbekannte Werte = Normal, jeder Fehler = Standard); **alle 26 gesicherten `.options` byte-gleich zurückgeschrieben**. **Gemerkte Pläne fertig** (27.09.2026): `GespeicherterPlanDatei` (`<plan><schedule><game …/>`, Sortierung und Nullpunkt 30.12.1899 wie im Original, ungültige Termine machen den Plan ungültig) und `Staffelordner` (Ordnername, `EncodeFileName`/`DecodeFileName`, Liste neueste zuerst); strenge Delphi-Parser (`StrToInt`, `DateFromString`, `TimeFromString`) zentral in `DelphiKompatibel`. Gegen eine mit dem Original gemerkte Datei (1. Kreisklasse, 110 Spiele, alle noch ohne Termin) geprüft: gleiche Länge, gleicher Inhalt; nur die Attributreihenfolge weicht ab – sie folgt im Original der Hash-Reihenfolge von `TDictionary` (abhängig von der Einfügegeschichte) und ist für das Format bedeutungslos, deshalb wird sie nicht nachgebildet. **Spiellokale fertig** (27.09.2026): `Spiellokale` (vorgegebenes Spiel → Heimspieltermin inkl. Koppel-/Auswärtskoppel-Zweitzeit → Mannschaft; nur „1“–„5“ gültig; Halbrunde filtert wie `isValidDateForWunschtermin`); **alle 17 CSV-Exporte mit selbst ermittelten Spiellokalen byte-gleich** („2. Kreisklasse.csv“ stammt aus dem Stand „(7)“). Nicht nachgebildet: Spiellokal aus bestehendem Spielplan (`OverrideLocation`), da click-TT dort immer leer liefert. **212/212 Tests grün.** **Analyzer eingeführt** (27.09.2026): StyleCop.Analyzers und SonarAnalyzer.CSharp für alle Projekte (`Directory.Packages.props`, `stylecop.json`, `.editorconfig`); Code angepasst (eine Klasse je Datei, vollständige XML-Doku öffentlicher Member, Member-Reihenfolge, `DateTimeKind`, LINQ statt Schleifen mit Bedingung), **0 Warnungen**, Analyzer-Warnungen brechen den Build wie alle anderen. Bewusst abgeschaltet: SA1101 (`this.`-Präfix), SA1623/SA1642 (englische Pflichtformulierungen, passt nicht zu E13), SA1600 in Tests. **Fachmodell fertig** (27.09.2026): typisierte Stammdaten in `AndiGenerator.Domain.Stammdaten` (`Staffel`, `Mannschaft`, `Heimspieltermin`, `Auswaertskoppel`, `Heimrechtvorgabe`, `Nachbarmannschaft`, `Spiel`, `Pflichtspielzeitraum`, `Setzliste` u. a.) und `StaffelAbbildung` (Persistence) für beide Richtungen: Lesen wie `TPlan.load`/`TMannschaft.load` (fehlende Werte = leer/0/false, Spiellokale bereinigt, Koppeltermin vor Doppelspieltag, `coupleprio`/`sameday`/`homeright` wie im Original ausgewertet, ungültige Termine = Fehler), Schreiben in der Form von click-TT-Import und `SetHomeDays`. Belegt: **alle 52 click-TT-Importe und alle 21 Stände mit `.modifications` überstehen Datenbaum → Fachmodell → Datenbaum inhaltsgleich** (Vergleich wie im Original: leeres Attribut = fehlendes; leere Listen vorgegebener Spiele/bestehender Spielplan = fehlende). Bewusst **nicht** im Fachmodell: abgeleitete Laufzeitdaten des Originals (erzeugte Spiele, Koppel-Zweittermine als eigene Wunschtermine, Vereinsgeschwister, sortierte Mannschaftsliste). Sie entstehen in Phase 2 beim Aufbau der `PlanDefinition` der Engine (E7). **241/241 Tests grün, 0 Warnungen. Phase 1 ist damit abgeschlossen**; GitHub-Repository/CI folgen später (E12). **Phase 2 begonnen** (27.09.2026): **Referenzmodell** `AndiGenerator.Engine.Referenz` – eine bewusst wörtliche Portierung von `TPlan.load`, `AssignOptions` (inkl. `ModifyTermineFromOptions`, `AssignSchedule`, `MarkNotNecessaryGames`), Runden, Spielgültigkeit und **allen 16 Mannschafts- sowie 5 Plan-Kostenarten und den harten Fehlern**, mit Delphi-`TDateTime` als `double` (gleiche Bildung wie `EncodeDate`+`EncodeTime`, damit Gleichheitsvergleiche übereinstimmen), ohne Caches. Öffentliche Schnittstelle `Referenzbewertung.Bewerten(Staffel, Berechnungsoptionen)` liefert den Inhalt des Kosten-Tabs; `Kostenanzeige` formatiert wie `MyFormatFloat(Short)`. **Paritätstests: alle 25 Referenzfälle R1–R26 stimmen vollständig mit dem Original überein** (Gesamtkosten, alle Plan-Kostenarten, sichtbare Spalten, jede Tabellenzelle „Anzahl /Gesamt (Kosten)“ und die Mannschaftssummen, jeweils in der Anzeigeformatierung). Vorgehen für den Rest von Phase 2: Das Referenzmodell ist der Maßstab; die schnelle, datenorientierte Engine (E7) wird dagegen mit vielen zufällig erzeugten Plänen verglichen (differenzielles Testen), zusätzlich zu den 25 Fällen. **266/266 Tests grün, 0 Warnungen.** **Optimierungsschritte im Referenzmodell** (27.09.2026): `FillTermine` (inkl. Auswärtskoppel-Pfad mit 70 %, Zweittermin-Bereinigung), `NeuWuerfeln` in allen vier Arten (Normal, Spieltag, Mannschaft, Raster mit Kreisverfahren), `FillPredefinedGames`, Merken/Zurücksetzen der besten Lösung (ohne Neusortierung wie im Original) und `RemoveNotValidDates`; dazu ein einsträngiger Worker `Referenzoptimierung` mit festem Startwert (Zufall wie Delphi `Random(n)`). Tests: Ausgehend vom leeren Plan entstehen für drei Staffeln mit fünf Strategien vollständige, gültige Pläne, deren Kosten bei erneuter Bewertung als bestehender Spielplan übereinstimmen; gleicher Startwert = gleiches Ergebnis. Das Referenzmodell schafft rund 150 Durchläufe pro Sekunde und ist damit nur Maßstab, nicht Produktivcode. **273/273 Tests grün.** **Schnelle Engine** (27.09.2026, `AndiGenerator.Engine.Kern`): `KernDefinition` (unveränderliche Stammdaten als Arrays, aus dem geladenen Referenzmodell aufgebaut, Sollspiele über Präfixsummen) und `KernPlan` (Zustand als Arrays, alle 16 Mannschafts- und alle Plan-Kostenarten, harte Fehler, alle Optimierungsschritte; im inneren Durchlauf keine Speicheranforderung). Rechenweg und Summationsreihenfolge folgen dem Referenzmodell, deshalb sind die Kosten **bitgleich** und gleiche Startwerte ergeben **dieselben Verläufe**. Öffentlich: `Kernbewertung.Bewerten`, `Kernoptimierung.Optimieren` (Meldungen für die Oberfläche weiterhin aus dem Referenzmodell). Differenzielle Tests (`KernDifferenzTests`): alle 27 Eingaben bitgleich bewertet; 216 zufällig veränderte Pläne (fehlende, verschobene, fremde, vertauschte, doppelte, entfernte Spiele) mit zufälligen Optionen (alle Rundenplanungen, Doppelrunde, Gewichtungen je Kostenart und Mannschaft) bitgleich, bei Ausnahmen werfen beide; 56 Optimierungsläufe (8 Staffeln, 5 Strategien, 2 Optionsvarianten) mit identischem Ergebnis. **Messung** (R2, Strategie 15, ein Thread, Release): Kern rund **51 000 Durchläufe/s**, Referenz rund 1 700/s, **Faktor 30** – noch ohne Kosten-Cache je Mannschaft (im Debug-Build rund 10 000/s). **573/573 Tests grün, 0 Warnungen.** Smart App Control blockierte neu gebaute Test-DLLs (Policy `{0283ac0f-…}`) und ist auf dem Entwicklungsrechner jetzt aus; als Ausweichweg ohne Abschalten gibt es `tests-wsl.cmd` (Doku/WSL-TESTS.md). Für die Auslieferung heißt das: Das fertige Programm braucht eine Code-Signatur einer vertrauenswürdigen Zertifizierungsstelle, sonst blockiert Smart App Control es bei Anwendern ebenso (Punkt für Release/E12). **Kosten-Cache je Mannschaft** (27.09.2026, `KernPlan.Cache.cs`): Vor jeder Kostenrechnung wird der Stand aller Spiele (Datum, Optionen, Hallenkapazität, nicht notwendig, Spiellokal) und aller Spiellisten mit dem Stand der letzten Rechnung verglichen; nur betroffene Mannschaften werden neu gerechnet, bei Hallenbelegung und parallelen Spielen auch deren Vereinsmannschaften. Die Summation bleibt unverändert, das Ergebnis bitgleich (Test: in 56 Läufen à 150 Durchläufe jede Kostenrechnung mit und ohne Cache verglichen; Verläufe weiterhin identisch zum Referenzmodell). Messung R2, ein Thread, Release (mit / ohne Cache / Referenz): R 30 500 / 30 300 / 1 600; 15 46 400 / 45 100 / 1 700; 5 78 300 / 69 600 / 1 800; S1,25 116 500 / 80 500 / 1 800; M2,10 100 300 / 88 200 / 1 700 Durchläufe/s. Der Cache bringt je nach Strategie 0–45 %; bei R und 15 dominiert nicht mehr die Kostenrechnung, sondern das Füllen der Termine. **629/629 Tests grün, 0 Warnungen.** Nebenbei behoben: `DelphiKompatibel.CodepagesRegistrieren` setzte das Merkerflag vor der Registrierung, sodass parallel laufende Tests iso-8859-15 zeitweise nicht fanden. **Inselmodell** (27.09.2026, `AndiGenerator.Engine.Inseln`, E6): `Inseloptimierer` mit der Topologie des Originals (Standard 4 Inseln × 14 feste + 10 dynamische Suchplätze), aber die Suchplätze sind keine eigenen Threads mehr: Kerne − 1 Rechen-Threads (einstellbar, Priorität BelowNormal) arbeiten ihre Suchplätze reihum ab. Jeder Suchplatz hat eigenen `KernPlan` und eigene Zufallsfolge (aus einem optionalen Startwert abgeleitet); alle Pläne teilen sich eine `KernDefinition`. Ein Koordinator gleicht alle 200 ms die Inseln ab (beste Lösung einsammeln und an alle Plätze der Insel verteilen, dynamische Plätze auf die erfolgreiche Strategie umstellen) und macht jeden fünften Abgleich den Optimierer-Schritt (Gesamtbestes übernehmen, schlechteste Insel nach 100 000 Durchläufen ohne Verbesserung leer neu starten). Austausch nur über kompakte Lösungen (`Loesung`: Termin und Terminangaben je Spiel) und Aufträge (`Volatile`/`Interlocked`), im inneren Durchlauf keine Sperre. Raster- und 100-%-Plätze werden wie im Original nach 10 000 Durchläufen gedrosselt (hier: nur jeder 50. Aufruf). Pause über `ManualResetEventSlim`, Stopp über `CancellationToken`. `Rechnen(n)` rechnet einsträngig mit festen Abgleichpunkten und ist mit Startwert reproduzierbar (Kommandozeile, Tests). **Befund #9 korrigiert** (Entscheidung Peter, 27.09.2026): die Drittel-Grenze der dynamischen Plätze zählt wirklich alle dynamischen Plätze. **Spezial-Insel** (Original `SpecialThread`, einschaltbar, Standard an): startet nach 3 Mio. Gesamtdurchläufen als fünfte Insel mit dem Gesamtbesten und einer zufällig gewählten, im Gesamtbesten Kosten verursachenden Kostenart in extremer Gewichtung (eigene `KernDefinition`, die Suchplätze erhalten neue Pläne per Auftrag). Wird die schlechteste Insel neu gestartet und hat die Spezial-Insel seit ihrem letzten Wechsel mindestens 200 000 Durchläufe gerechnet, startet die Insel mit der Spezial-Lösung (mit normalen Gewichten bewertet) und die Spezial-Insel wechselt die Kostenart; sonst startet die Insel leer. **Befund #10 korrigiert** (Entscheidung Peter, 27.09.2026): der Zähler der Spezial-Insel beginnt bei jedem Wechsel neu, leere Neustarts bleiben dadurch möglich. Tests: reproduzierbar mit Startwert, gültige und bessere Pläne für vier Staffeln (Kosten bei erneuter Bewertung gleich), Neustart der schlechtesten Insel, Parallelbetrieb, Pause. Messungen laufen jetzt in einer eigenen, nicht parallelen Testsammlung. **Messung R2** (Strategiemix aller 24 Suchplätze, Release, 12 logische Prozessoren): 1 Thread rund 74 000 Durchläufe/s, 11 Threads rund **433 000/s** (Skalierung 5,9 – entspricht etwa der Zahl physischer Kerne). Zum Vergleich: Der Autor nennt für das Original bis 40 000 Pläne/s (2. Kreisliga, 2015); eine Basislinie des Originals auf Peters Rechner steht noch aus. **639/639 Tests grün, 0 Warnungen.** **Kommandozeile** (27.09.2026, `tools/AndiGenerator.Cli`, `andigen optimieren <xml> [--sekunden N | --durchlaeufe N] [--kerne N] [--startwert N] [--optionen DATEI|auto] [--leer] [--ohne-spezial] [--intervall N] [--protokoll CSV] [--plan DATEI] [--ausgabe DATEI]`): lädt Staffel samt `.modifications` und Optionen (auch aus dem Staffelordner des Originals, nur lesend), optimiert mit dem Inselmodell, zeigt alle N Sekunden Durchläufe, Pläne/s, beste Kosten, Verbesserungen, Neustarts und die Kostenart der Spezial-Insel, schreibt den Verlauf optional als CSV und bewertet am Ende den besten Plan mit dem Referenzmodell (Plan-Kostenarten und Summe je Kostenart). Der beste Plan kann als gemerkter Plan im Format des Originals gespeichert werden (in den Staffelordner kopiert, erscheint er im Original unter „Gemerkte Pläne“). Aufruf per `optimieren.cmd` (XML-Datei daraufziehen), Ausgabe zusätzlich in `optimierung-log.txt`. Damit sind die Vergleiche aus Phase 3 möglich: Pläne/s gegen das Original auf demselben Rechner und die erreichten Kosten bis zur Konvergenz. **Erster Vergleich mit dem Original** (27.09.2026, Peters Rechner, 12 logische Prozessoren, 4. Kreisklasse Gruppe A, leerer Plan, 1 Minute): Original rund **65 000 Pläne/s**, Gesamtkosten nach 1 Minute rund 320 T; C# (11 Threads, Standardoptionen) rund **286 000 Pläne/s (Faktor 4,4)**, Gesamtkosten nach 1 Minute 300 T (321 T bereits nach 10 s). Die Kostenwerte sind nur eingeschränkt vergleichbar, solange nicht geklärt ist, ob das Original mit den Standardoptionen oder mit den gespeicherten Optionen der Staffel gerechnet hat (C#-Lauf dafür mit `--optionen auto` wiederholen); für die Qualität sind mehrere und längere Läufe nötig. Damit ist die Performance-Abnahme N4 (≥ 80 % der Pläne/s des Originals) deutlich erfüllt. **Feinoptimierung nach Messung** (28.09.2026, Test `Messungen.Phasen_messen` zerlegt einen Durchlauf in Zurücksetzen, Neu würfeln, Termine füllen und Kostenrechnung, dazu die Zeit je Kostenart): (1) Belegungszähler „Spiele je Mannschaft und Tag“ – `IstTerminFrei` beantwortet die meisten Anfragen ohne Durchlaufen der Spielliste; (2) Gültigkeitsprüfung nutzt den zugeordneten Wunschtermin statt ihn zu suchen; (3) Runde und „in zu planender Runde“ je Spiel und je Wunschtermin werden beim Setzen des Datums gemerkt statt an rund 20 Stellen neu bestimmt; (4) Spielverteilung: Koppelungen einmal je Mannschaft statt je Runde, Sollspiele über Präfixsummen je Tag statt Binärsuche. Alle Ergebnisse bitgleich (641/641 Tests, inkl. aller Vergleichstests gegen das Referenzmodell). Wirkung: Verbandsoberliga Strategie 15 von 92,6 auf **71,6 µs** je Durchlauf (−23 %), ungültige Spiele 10,2 → 2,9 µs, Spielverteilung 12,2 → 4,8 µs; Inselmodell R2 mit 11 Threads von 441 000 auf **644 000 Durchläufe/s** (+46 %). Größter verbleibender Posten ist das Füllen der Termine (~29 µs bei der Verbandsoberliga), danach viele Kostenarten mit je 1–4 µs. **Anwendungsschicht, erste Stufe** (28.09.2026, `AndiGenerator.Application`): `Plansitzung` (Ablauflogik des Original-Hauptfensters ohne Oberfläche: click-TT-Datei samt `.modifications` bzw. eigene Plandatei öffnen, Erststart erkennen, Optionen im Staffelordner laden/speichern, **„Standard nur für diese Sitzung“ ohne Überschreiben der gespeicherten Optionen (Befund #34 behoben)**, Rundenvorschlag Halbrunde/Rückrunde wie im Original ohne die fest einkodierte Corona-Abfrage 2020, gemerkte Pläne merken/auflisten/laden/entfernen nur im eigenen Staffelordner, Bewertung mit Meldungen, harte Fehler vor dem Export, CSV-Export für click-TT) und `Optimierungsdienst` (Starten mit leerem oder vorhandenem Plan, Pause, Pausenbereich für Dialoge, Datenänderung während der Generierung vom besten Plan aus, Stand mit Plänen, Pläne/s, Kosten, Verbesserungen, Zeit seit der letzten Verbesserung, Spezial-Kostenart und bestem Plan; Verbesserungen als Ereignis höchstens alle 500 ms). Dazu `Rundenpruefung` (Engine) für „Vor/Rück“ im CSV-Export. Tests mit Kopien in temporären Ordnern, u. a. CSV-Export byte-gleich zu einem echten Export des Originals. **651/651 Tests grün, 0 Warnungen.** Noch offen in der Anwendungsschicht: Schreiben geänderter Stammdaten als `.modifications` (kommt mit den Datendialogen, Phase 6), Programmeinstellungen (Kerne, Spezial-Insel), Updatecheck.
   - *Build-Umgebung:* Cloud-Umgebung ohne .NET/NuGet (Netzwerkrichtlinie), deshalb Build auf Peters Windows über `bauen.cmd` (von Claude per Explorer-Doppelklick gestartet, Protokoll `build-log.txt`). Die **Intelligente App-Steuerung** von Windows blockierte eine neu gebaute Test-DLL; die Architekturtests prüfen daher die `.csproj`-Dateien statt die DLLs zu laden. Bleibt das Problem bei weiteren Projekten, entscheidet Peter über Ausschalten bzw. Dev Drive.
**Oberfläche, Phase 4 abgeschlossen** (28.09.2026, E15): Avalonia 12 mit Dock.Avalonia (`AndiGenerator.Presentation` ViewModels ohne Avalonia, `AndiGenerator.UI` Views, `AndiGenerator.Desktop` = `AndiGeneratorNeu.exe`, Start per `starten.cmd`). Ansichten als andockbare Dokumente mit Planquelle je Ansicht (laufende Generierung, click-TT-Plan, gemerkte Pläne): Kosten (wie Original inkl. Hinterlegung, Gewichtungsmarken und Gewichtsänderung per Klick mit Meldungen je Kostenart), Qualität (Verstöße nach E14-Rangfolge), Terminplan. Öffnen wie im Original (Benutzereinstellungen weiterverwenden – Befund #34 behoben –, Rundenvorschlag, Erststart-Hinweise ohne Bearbeiten), Einstellungen als andockbares Dokument (Rundenplanung, Doppelrunde/Viertelrunden, Freitag/60 km, alle Gewichtungen; sofort gespeichert und von der laufenden Generierung übernommen), Start mit leerem, bestem, click-TT- oder gemerktem Plan, Plan merken, CSV-Export. **Eigener Datenordner** `%LOCALAPPDATA%\AndiGeneratorNeu`: Optionen und gemerkte Pläne des Originals werden beim ersten Öffnen nur kopiert, das Original bleibt unverändert. **Benchmark-Qualität:** Verbandsoberliga 91 Mio mit eigenen Gewichten (Original erreicht das nicht; `Testdaten/Benchmarks`, `Referenz/performance.md`). **675/675 Tests grün, 0 Warnungen.** Vorgemerkt (Peter): Die Dialoge sind funktional, aber schlicht – **modernere Gestaltung der Oberfläche später** (Ideen siehe Abschnitt 10). Offen: Ursache der geringen Pläne/s in der Oberfläche bei der Verbandsoberliga messen.

**Plan-Anzeige, Phase 5 abgeschlossen** (28.09.2026): alle Tabs des Original-`PlanPanel` als andockbare Dokumente. **Terminwünsche** (`Terminwunschauswertung`: Zeitachse mit Heimspielwünschen/Koppel-/Sperrterminen, je Mannschaft Wünsche mit Koppelpartner, max. Heimspielen, Ausweichtermin, Spiellokal, Hallenbelegung durch Nachbarn, parallele Nachbarspiele, spielfreie Tage, Sperrtermine, Auswärtskoppeln, 60 km, Heimrecht und Auswertung „reichen die Termine“ mit der Mindestzahl des Originals). **Termine der Nachbarmannschaften** (`Nachbarterminauswertung`, `PaintSisterTeams`). **Terminplan** in drei Darstellungen mit allen Hinweisen von `PaintOneTermin`. **Diagramme** (`Diagrammauswertung` + `Diagrammzeichnung`, `PaintVerteilung`): Spieltage mit Überlappungen, Wechsel Heim/Auswärts, Spielverteilung mit Koppel-Quadraten, Abstand Heimspiel zu Auswärtsspiel, Spiele pro Woche mit maximaler Differenz, Setzliste – Koordinaten und Farben wie im Original. Terminwünsche und Nachbarmannschaften hängen nur von Stammdaten/Optionen ab (je ein Dokument), Terminplan und Diagramme vom gewählten Plan (beliebig viele). **688/688 Tests grün, 0 Warnungen.** Visuelle Abnahme gegen das Original steht noch aus.

4. Später: Klasse-3-Einzelentscheidungen (E9) nach grünen Paritätstests; Signierung (E12) vor der öffentlichen Freigabe.

**Erledigt (05.10.2026, vor dem Release v0.9.3):**

- **Bildschirmfotos:** In Bildern, die nur einen Teil des Fensters zeigen, zerfiel die Schrift, wenn nur dieser Teil gezeichnet wurde (ein Versuch mit dem Fensterhintergrund ergab schwarzen Grund). Jetzt zeichnet `Bildschirmfotos.cs` immer das ganze Fenster und schneidet zu; alle Bilder und `Doku/Anleitung.pdf` sind neu erzeugt.
- **Ansichten nach dem Start:** Nach „Start mit“ einem vorhandenen Plan zeigten die Ansichten nach dem Start weiter den unveränderten Ausgangsplan (Kostenansicht 104 T, Kachel 85.400). Behoben mit `StartplanAnsichtenZuruecksetzen` und Test.

### Checkliste für Version 1.0 (Stand 11.10.2026)

Funktional ist der Umfang des Originals portiert und um Automodus, Leitstand, gesicherten Plan und Drag & Drop erweitert. Vor 1.0 fehlen vor allem Absicherung und Abrundung.

**Muss vor 1.0**

- [x] **Stand abschließen:** *(erledigt 11.10.2026, PR #11)* Branch `feature/automodus-uebergang` committen und zusammenführen; Bildschirmfotos und `Doku/Anleitung.pdf` neu erzeugen (Leitstand, Start/Pause/Stopp, Spielplandaten-Seiten haben sich geändert).
- [x] **Absturzschutz:** *(erledigt 11.10.2026: `Fehlerprotokoll`, `Fehlerbehandlung`, `NotfallSichern`; statt den gesicherten Plan anzutasten, wird der Plan als gemerkter Plan „Notfallsicherung“ abgelegt)* globaler Fehlerfänger (`AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException`, Fehler im UI-Thread): verständliche Meldung, Protokolldatei im Datenordner, vorher den laufenden Plan als gesicherten Plan ablegen.
- [x] **Klasse-3-Befunde entscheiden (E9):** *(entschieden 11.10.2026: #3, #4, #5, #6 korrigiert, #33 als Einstellung; #9 und #10 waren schon korrigiert. Erste Messung 11.10.2026 mit `korrekturvergleich.cmd`, siehe Änderungsprotokoll; eine längere Messung der Suchkorrekturen steht noch aus)* #3, #4, #5, #6, #9, #10 und #33 – je Befund korrigieren (ggf. als Schalter) oder bewusst wie im Original lassen; Entscheidung in Abschnitt 6 eintragen.
- [x] **Signierung entscheiden (E12):** *(entschieden 11.10.2026: Die SignPath Foundation hat abgelehnt – zu wenig öffentliche Sichtbarkeit, erneuter Antrag später möglich. Die Signierung darf derzeit nichts kosten, deshalb erscheint 1.0 **unsigniert** mit dem Hinweis zur SmartScreen-Warnung in Anleitung und README und mit den Herkunftsnachweisen von GitHub. Geprüfte, aber kostenpflichtige Wege: Azure Artifact Signing, ca. 9,99 $/Monat, für Einzelpersonen außerhalb USA/Kanada unklar; Certum Open Source, ab 49 €; OV-Zertifikat. Kostenlos wäre später der Microsoft Store mit MSIX-Paket – Microsoft signiert dann selbst, allerdings ohne Velopack-Updates)*

**Sollte vor 1.0**

- [ ] **Beta mit echten Staffelleitern (Phase 9):** zwei bis drei Staffeln parallel mit Original und neuem Programm planen, Befunde sammeln.
- [x] **Sprache fest auf Deutsch:** *(erledigt 11.10.2026 in `Program.Main`; Prüfung auf englischem Windows steht noch aus)* `CultureInfo.DefaultThreadCurrentCulture`/`UICulture` beim Start auf de-DE setzen und auf einem englisch eingestellten Windows prüfen (Monatsnamen der Datumsauswahl, Zahlenformate, Standardtexte; vgl. Platzhalter „hour“/„minute“).
- [x] **Änderungsprotokoll für Anwender:** *(erledigt 11.10.2026: `CHANGELOG.md`; offen: Abschnitt der Version automatisch als Release Notes ins GitHub-Release übernehmen)* `CHANGELOG.md` bzw. Release Notes je GitHub-Release, mit 1.0 eine Übersicht „Was ist anders als im Original“.
- [x] **Testabdeckung der Oberfläche** *(12.10.2026: `BedienungTests` – Bearbeitungsdialoge, Rückfrage beim Sichern, Ziehen in Setzliste und Wunschterminen, Leitstand und Verlauf während einer Generierung; UI 71,4 % → 85,3 %, gesamt 90,4 % → 93,6 %)* neu messen (zuletzt 01.10.2026: gesamt 92,8 %, UI 76 %) und die neuen Abläufe absichern (Drag & Drop, Kalender, Sicherungsdialog, Einrichtung).

**Abrundung (auch nach 1.0 möglich)**

- [ ] **Tablet-Bedienung (E1):** Drag & Drop per Finger, Tooltips ohne Maus, Größe der Bedienelemente.
- [ ] **Barrierefreiheit:** `AutomationProperties.Name` für Bildschirmleser (bisher nirgends gesetzt), Tastaturbedienung systematisch prüfen.
- [ ] **macOS und Linux** im Alltag ausprobieren (Pakete existieren).
- [ ] **Feinschliff-Durchgang** durch alle Dialoge bei kleiner Fenstergröße und 150 % Windows-Skalierung (Umbrüche, abgeschnittene Texte, Ausrichtung).

---

## 9. Dokumentenverzeichnis (Einzeldokus)
| Datei | Kategorie | Aufwand |
|---|---|---|
| [PlanTypes](Dateien/PlanTypes.md) | Kern: Datenmodell, Kostenfunktion, Füll-Algorithmus, Worker-Thread | XL |
| [PlanOptimizer](Dateien/PlanOptimizer.md) | Optimierung/Threading (oberste Ebene) | M |
| [PlanMainThread](Dateien/PlanMainThread.md) | Optimierung/Threading (Insel) | M |
| [PlanDataObjects](Dateien/PlanDataObjects.md) | Persistenz: XML-Datenbaum, click-TT-Import, Diff/Merge | M |
| [PlanUtils](Dateien/PlanUtils.md) | Hilfsfunktionen | S |
| [AndiGenerator](Dateien/AndiGenerator.md) | Programmstart (.dpr), TODO-Liste, Performance-Historie | S |
| [AndiGeneratorMain](Dateien/AndiGeneratorMain.md) | Hauptfenster, Programmablauf, Dateien | L |
| [PlanPanel](Dateien/PlanPanel.md) | Plan-Anzeige (5 Tabs, Diagramme, Kosten-Heatmap) | L |
| [PrintUtil](Dateien/PrintUtil.md) | Zeichen-/Druckschicht | M |
| [DialogPanel](Dateien/DialogPanel.md) | Basis Panel-Framework | S |
| [DialogTeamPanel](Dateien/DialogTeamPanel.md) | Basis Panel pro Mannschaft | S |
| [DialogPanelMultiTeams](Dateien/DialogPanelMultiTeams.md) | Master/Detail-Container | S–M |
| [DialogForMultiplePanel](Dateien/DialogForMultiplePanel.md) | Host „Spielplandaten" (13 Seiten) | M |
| [DialogForSinglePanel](Dateien/DialogForSinglePanel.md) | Host für eine Seite | S |
| [DialogOptions](Dateien/DialogOptions.md) | Einstellungen/Gewichtungen | M |
| [DialogPanelOptionArray](Dateien/DialogPanelOptionArray.md) | Gewichtungs-Steuerelement | S |
| [DialogForSingleGewichtungsOptions](Dateien/DialogForSingleGewichtungsOptions.md) | Gewichtung einzeln | S |
| [DialogPanelMainData](Dateien/DialogPanelMainData.md) | Seite Stammdaten | S |
| [DialogPanelTeams](Dateien/DialogPanelTeams.md) | Seite Mannschaften | M |
| [DialogPanelHomeDays](Dateien/DialogPanelHomeDays.md) / [Detail](Dateien/DialogPanelHomeDaysDetail.md) | Seite Heimspieltermine | S / M |
| [DialogPanelHomeCoupleCompact](Dateien/DialogPanelHomeCoupleCompact.md) / [Detail](Dateien/DialogPanelHomeCoupleCompactDetail.md) | Seite Heim-Koppeltermine | S / M |
| [DialogPanelAuswaertskoppel](Dateien/DialogPanelAuswaertskoppel.md) / [Detail](Dateien/DialogPanelAuswaertsKoppelDetail.md) | Seite Auswärtskoppel | S / M |
| [DialogPanelLocationsCompact](Dateien/DialogPanelLocationsCompact.md) / [Detail](Dateien/DialogPanelLocationsCompactDetail.md) | Seite Spiellokale | S / M |
| [DialogPanelHomeRight](Dateien/DialogPanelHomeRight.md) / [Detail](Dateien/DialogPanelHomeRightDetail.md) | Seite Heimrecht | S / S |
| [DialogPanel60km](Dateien/DialogPanel60km.md) / [Detail](Dateien/DialogPanel60kmDetail.md) | Seite 60-km-Regel | S / S |
| [DialogPanelSisterTeams](Dateien/DialogPanelSisterTeams.md) / [Detail](Dateien/DialogPanelSisterTeamsDetail.md) | Seite Nachbarmannschaften | S / S–M |
| [DialogPanelFreeDays](Dateien/DialogPanelFreeDays.md) | Seite spielfreie Tage | S |
| [DialogPanelMandatoryDays](Dateien/DialogPanelMandatoryDays.md) | Seite Pflichtspieltage | S–M |
| [DialogPanelPredefinedGames](Dateien/DialogPanelPredefinedGames.md) | Seite vorgegebene Spiele | S–M |
| [DialogPanelRanking](Dateien/DialogPanelRanking.md) | Seite Setzliste | S |
| [DialogEditOneHomeDay](Dateien/DialogEditOneHomeDay.md) | Einzel-Dialog Heimtermin | M |
| [DialogEditOneAuswaertsKoppel](Dateien/DialogEditOneAuswaertsKoppel.md) | Einzel-Dialog Auswärtskoppel | S |
| [DialogEditOneGame](Dateien/DialogEditOneGame.md) | Einzel-Dialog Spiel | S |
| [DialogEditOneSisterGame](Dateien/DialogEditOneSisterGame.md) | Einzel-Dialog Nachbarspiel | S |
| [DialogEditSisterTeam](Dateien/DialogEditSisterTeam.md) | Dialog Nachbarmannschaft | M |
| [DialogEditTeamName](Dateien/DialogEditTeamName.md) | Dialog Mannschaftsname | S |
| [EditMandatoryDatesDialog](Dateien/EditMandatoryDatesDialog.md) | Dialog Pflichtspieltage | S |
| [DialogFirstStart](Dateien/DialogFirstStart.md) | Erststart-Assistent | S |
| [DialogSavePlan](Dateien/DialogSavePlan.md) | Plan speichern | S |
| [DialogPrintSelect](Dateien/DialogPrintSelect.md) | Druckauswahl | S |
| [DialogQuestionHardErrors](Dateien/DialogQuestionHardErrors.md) | Rückfrage harte Fehler | S |
| [DialogQuestionUseUserOptions](Dateien/DialogQuestionUseUserOptions.md) | Rückfrage Benutzeroptionen | S |
| [DialogGetUpdates](Dateien/DialogGetUpdates.md) | Updatecheck | S |
| [DialogProfile](Dateien/DialogProfile.md) | Entwickler: Benchmark/Statistik | S/M |
| [DialogCreateTestData](Dateien/DialogCreateTestData.md) | Entwickler: Testdaten (toter Code) | – |
| Projekt/Build: [dproj](Dateien/AndiGenerator.dproj.md), [dproj.local](Dateien/AndiGenerator.dproj.local.md), [dsk](Dateien/AndiGenerator.dsk.md), [identcache](Dateien/AndiGenerator.identcache.md), [res](Dateien/AndiGenerator.res.md), [Icon1](Dateien/AndiGenerator_Icon1.ico.md), [Icon2](Dateien/AndiGenerator_Icon2.ico.md), [manifest](Dateien/andigenerator.manifest.md), [manifest32](Dateien/andigenerator32.manifest.md), [manifest64](Dateien/andigenerator64.manifest.md), [tvsconfig](Dateien/AndiGenerator_project.tvsconfig.md), [optset](Dateien/temp.optset.md) | Build/IDE | S / – |
| Drittbibliothek: [FastMM4.pas](Dateien/FastMM4.pas.md), [FastMM4Messages.pas](Dateien/FastMM4Messages.pas.md), [FastMM4Options.inc](Dateien/FastMM4Options.inc.md) | Speichermanager | entfällt |

---

## 10. Ideen aus der TT-Spielplan Engine (Stand 28.09.2026)

Die **TT-Spielplan Engine** (Stephan Rüb, v1.1.2) ist ein neues, unabhängiges Programm für dieselbe Aufgabe: Python-Backend mit Google OR-Tools CP-SAT, Oberfläche als lokale Web-App (React), Einlesen der click-TT-XML, Export als XML/CSV. Untersucht wurden nur die Programmbestandteile und die Oberflächentexte, nicht die Programmlogik; eine Lizenz ist nicht angegeben – Ideen werden übernommen, Code nicht.

**Qualitätsvergleich** (4. Kreisklasse Gruppe A als Halbrunde, bewertet mit `andigen bewerten` im Kostenmodell des Originals): TT-Spielplan Engine 1,3 Mio (Standard-Zeitlimit 15 s), AndiGenerator (neue Engine, 2 min) 66 T. Unterschied vor allem bei Spieltagsstruktur (die TT-Engine bildet keine kompakten Spieltage) und Pflichtspielwoche (5 Mannschaften ohne Spiel); bei Sperrtermin-Verstößen, Doppelwochen und Heim-/Auswärtswechsel lag die TT-Engine leicht vorn. Einschränkung: Sie kannte vermutlich die `.modifications` (Sperrtermine, Nachbartermine) nicht. Nicht weiter verfolgt (Entscheidung Peter).

**Merkposten:**
1. **Oberflächenkonzepte** (Kandidaten für Phase 4/5): Top-5-Pläne mit „ab hier optimieren“; Planqualität als Zahl der Verstöße je Kriterium (live, Ziel 0; passt zu E14); Diagramme (Heim-/Auswärts-Rhythmus je Mannschaft, Spiel- und Pausenrhythmus, Auslastung je Kalenderwoche); Gewichtungs-Voreinstellungen; Konfliktliste; Terminwünsche mit Erfüllungsstatus; Kalender mit Verschieben per Klick; Verlauf früherer Läufe; Batch-Modus für mehrere Staffeln; Importe (Rahmenterminplan-PDF, Vereinsbemerkungen-PDF, Setzliste aus TTR-CSV); Plausibilitätsprüfung der Daten vor dem Start; geführte Einführung (Tour).
2. ~~**Andere Optimierungsverfahren prüfen**~~ (CP-SAT geprüft 28.10.2026 im einfachen Modus: gleichauf mit HiGHS, wieder entfernt – Abschnitt 14), insbesondere **Google OR-Tools CP-SAT** (Apache-2.0, GPL-v3-kompatibel; .NET-Paket `Google.OrTools`, nativ ca. 35 MB): z. B. als Startlösung oder für Teilprobleme (Paarungen/Heimrecht, Pflichtspielwoche) in Kombination mit der bestehenden lokalen Suche. Maßstab bleibt das Kostenmodell des Originals (`andigen bewerten`). Ausgearbeitet in **Abschnitt 11** (O7).

**Zweiter Blick (15.10.2026)** – die TT-Spielplan Engine (v1.1.2) erneut untersucht (nur entpackt, Texte und Programmteile
gelesen, nicht ausgeführt). Ihr „KI Konfliktberater“ ist eine **regelbasierte Analyse** (zu wenige Wunschtermine für die
Heimspiele, Wunschtermine durch Sperren blockiert, kein Spielraum, je nicht platziertem Spiel und Termin der Grund:
Gast gesperrt, Halle voll, Mannschaft spielt schon; Spiele auf Sperrterminen, Doppelbelegungen), deren Ergebnis optional
mit eigenem API-Schlüssel an Google Gemini geht, das daraus einen Fließtext mit Empfehlungen formuliert. Die KI findet
nichts Neues. **Empfehlung (15.10.2026): vorerst keine LLM-Anbindung** (Datenschutz, API-Schlüssel, Kosten,
Nachvollziehbarkeit); stattdessen die regelbasierten Teile selbst bauen. Offene Punkte, nach Nutzen geordnet:

3. **Datencheck vor dem Start** (offline, regelbasiert): je Mannschaft, was knapp ist und was helfen würde – Heimtermine
   im Verhältnis zu den Heimspielen der Runde, durch Sperrtermine blockierte Heimtermine, kein Spielraum (genau so viele
   nutzbare Termine wie Heimspiele), Hallenkapazität (parallele Spiele, Vereinsmannschaften in derselben Halle),
   Pflichtspielwoche ohne mögliche Termine. Anzeige in der Einrichtung und auf Wunsch vor dem Start.
4. **Warum nicht besser?** Für einen Verstoß bzw. ein Spiel zeigen, warum es an keinem anderen möglichen Termin liegt:
   je Termin der Grund (Gegner gesperrt, Halle voll, schon ein Spiel, Pflichtspielwoche …) und die Kostenänderung,
   wenn man es dorthin verschöbe.
5. **Was-wäre-wenn für Meldungen (Sensitivität):** Welche einzelne Änderung an den Meldungen (ein zusätzlicher
   Heimtermin bei Verein X, eine aufgehobene Sperre) würde die meisten Verstöße beseitigen? Ergebnis als kurze Liste
   „Bei diesen Vereinen lohnt eine Rückfrage“ – mit Textvorschlag für die Rückfrage an den Verein.
6. **Spiel im Plan von Hand verschieben** (Terminplan oder Kalender) mit sofortiger Bewertung (Kostenänderung,
   neue/entfallene Verstöße), danach auf Wunsch festhalten und um das festgehaltene Spiel herum weiteroptimieren.
7. **Neuplanung mit wenig Änderungen:** Wenn sich nach der Veröffentlichung etwas ändert (Halle fällt aus, neuer
   Sperrtermin), einen Plan suchen, der möglichst wenige bereits veröffentlichte Spiele verschiebt (Abstand zum
   bestehenden Plan als zusätzliche Kostenart).
8. **Untere Schranke („geht es überhaupt besser?“):** Mit dem vorhandenen Löser HiGHS für Teilziele (z. B. Zahl
   unvermeidbarer Sperrtermin-Verstöße, Pflichtspielwoche) nachweisen, dass ein Wert nicht zu unterbieten ist – dann
   sagt der Automodus „Stufe A ist bestmöglich“, und man weiß, wann sich weiteres Rechnen nicht lohnt.
9. **Verschiedene gute Pläne zur Wahl** auch im normalen Modus (wie bei den Kompaktspieltagen): z. B. „wenigste
   Verstöße“, „gleichmäßigster Heim-/Auswärtswechsel“, „kürzeste Wochenspiel-Fahrten“, jeweils mit kurzer Begründung.
10. **Fahrtstrecken auch im normalen Modus:** Die Hallenadressen aus den Terminwünschen sind vorhanden – km je Mannschaft
    und Saison anzeigen, Wochenspiele und Auswärtskoppeln nach Entfernung bewerten.
11. **Robustheit des Plans:** Wie anfällig ist der Plan, wenn ein Termin ausfällt (gibt es für jedes Spiel einen
    Ausweichtermin ohne neuen Verstoß)? Anzeige je Spiel bzw. Kennzahl.
12. **Mehrere Staffeln:** Batch-Modus für mehrere Klassen nacheinander (über die Kommandozeile schon möglich) und
    langfristig gemeinsame Planung von Staffeln, die sich Hallen teilen.
13. **Geführte Einführung** in der Oberfläche (kurze Tour für Erstnutzer) – niedrige Priorität, die Anleitung gibt es.

## 11. Verbesserungen der Optimierung: Automodus (Stand 05.10.2026)

**Ausgangspunkt:** Jeder Suchplatz arbeitet wie im Original: besten Stand zurücksetzen, verändern (Neu würfeln, Termine füllen), bewerten und nur bei echter Verbesserung übernehmen. Vielfalt entsteht durch Inseln, Strategiemix, Neustarts und die Spezial-Insel. Gesucht war ein Verfahren, das einem Staffelleiter in 5, höchstens 10 Minuten einen besseren Plan liefert. Grundsatz: Erweiterungen ändern das Standardverhalten nicht; die Funktionsgleichheit mit dem Original (E7/E9) bleibt.

**Versuche (02.–04.10.2026, verworfen und vor dem Zusammenführen wieder entfernt):** Gemessen wurde mit einem eigenen Vergleichsbefehl der Kommandozeile auf vier Referenzstaffeln (mehrere Läufe à 20–180 s, einzelne Langläufe à 10 min) gegen das Original. Die Streuung zwischen Läufen derselben Variante ist groß; Unterschiede unter etwa 10 % sind nicht belastbar.

| Ansatz | Ergebnis |
|---|---|
| Annahmeregeln: gleich gute Stände (O1), Late Acceptance, Record-to-Record (O2) | keine Verbesserung, die wandernden Regeln deutlich schlechter |
| Neue Eingriffe: teure Mannschaften, Zeiträume, Heimtermine tauschen (O3/O4) | nach 20 s teils 5–10 % besser, im Langlauf nicht |
| Adaptive Strategiewahl und Kreuzung zweier Inseln (O5/O6) | im Rauschen |
| Gelenktes Füllen (zuerst Termine ohne Sperr-/Ausweichtermin) | nichts Messbares |
| Leitinseln nach Rangfolge, gezielte Reparatur teurer Begegnungen | etwas weniger A-Verstöße, aber langsamer und nicht billiger |
| Iterierte lokale Suche und Simulated Annealing mit Zeitbudget | nach 3 min 20–30 % billiger, aber teils mehr A-Verstöße |
| Gerüstbauer (Rundenturnier mit Zeitfenstern als Ausgangsplan) | leichte Verbesserung, kein Durchbruch |

Befund: Billigere Pläne nach der Kostenfunktion des Originals sind nicht automatisch bessere Pläne – die Standardgewichtung stellt z. B. viele parallele Spiele nicht über einige C-Kosten. Nicht weiterverfolgt: OR-Tools CP-SAT (O7) und automatische Parametersuche (O8).

**O7 neu: HiGHS als Ergänzung der Suche (Vorschlag 15.10.2026, nach dem Umzug teilweise angehen).** Alle bisherigen
Versuche waren Varianten der lokalen Suche; ein ganzzahliges Modell (wie bei den Kompaktspieltagen, HiGHS ist über
`IGanzzahlloeser` schon eingebunden) arbeitet grundsätzlich anders und kann Optimalität beweisen. Grundgerüst
x[Spiel, Termin] ∈ {0,1} mit einem Spiel je Mannschaft und Tag, Hallenkapazität, Sperrterminen, Pflichtspielwoche,
Vor-/Rückrunde ist gut modellierbar; folgeabhängige Kostenarten (Heim-/Auswärtswechsel, Spielverteilung, Doppelwochen,
Überlappung, Koppelungen) nur näherungsweise. Daher nicht als Ersatz, sondern als Ergänzung – nach Aufwand:
1. **Untere Schranke für Stufe A** (ggf. B): beweisen, wie viele Verstöße unvermeidbar sind; der Automodus meldet
   „Stufe A bestmöglich“ und man weiß, wann weiteres Rechnen nichts bringt.
2. **Startplan aus HiGHS** mit den wenigsten A-/B-Verstößen; die bisherige Suche verbessert C-Kriterien und Feinheiten.
3. **Gezielte Reparatur (Large Neighbourhood Search)** als zusätzlicher Suchplatz: Ausschnitt freigeben (z. B. zwei
   Wochen oder drei Mannschaften), Rest festhalten, Ausschnitt mit HiGHS optimal neu belegen, übernehmen nur bei
   Verbesserung nach der echten Kostenfunktion.
Erwartung: Gewinn eher bei A/B-Verstößen und beim „wann ist es fertig“ als bei der Kostensumme. Vorgehen: zuerst
Prototyp in Python (HiGHS) auf den anonymisierten Referenzstaffeln, Schranke und A/B-Optimum mit den Ergebnissen des
Automodus vergleichen (bewertet mit `andigen bewerten`); erst bei deutlichem Abstand in C# einbauen.

**O7 Schritt 1 umgesetzt (15.10.2026), gleich in C#** (die Kostenarten der Stufe A hängen an zu vielen Einzelheiten des
Kerns – Hallenvergleich, Fenster 1:29 h bzw. 3:59 h, weitergereichte Nachbarspiele, Regel für den Pflichtspieltag –, um
sie in Python nachzubauen): `Ligaschranke` (Engine, `Schranke/`) baut aus `KernDefinition` ein Modell
x[Spiel, Wunschtermin der Heimmannschaft] mit einem Spiel je Wunschtermin, je Mannschaft und Tag, Hin- und Rückspiel
in verschiedenen Runden, und minimiert lexikografisch A1 (Spiele ohne Termin), A2 Hallenbelegung, A3 parallele Spiele,
A4 Pflichtspieltage, A5 vereinsinterne Spiele am Anfang (ja/nein); jede Stufe wird für die nächste festgehalten. Das
Modell ist eine **Lockerung**: Es erlaubt mindestens alles, was ein gültiger Plan darf, und zählt nur sicher gezählte
Verstöße (parallele Spiele: alle festen Nachbarspiele samt Weiterreichung, von den Vereinsmannschaften im Plan nur die
direkten Fälle). Daher ist das Ergebnis eine beweisbare untere Schranke. Aufruf: `andigen schranke <xml> [--sekunden N]
[--plan DATEI]`; HiGHS über `ISchrankenloeser` (`Highsbruecke`, CLI) mit der Schranke des Lösers (`mip_dual_bound`).
Noch nicht: nur eine Runde planen, vorgegebene Spiele, A5 bei Doppelrunde; Koppeltermine nur gelockert (zwei Spiele am
Tag erlaubt).

Ergebnis auf den 27 Referenzstaffeln (Standardoptionen): Alle Stufen in 0,1–2 s bewiesen. Keine Schranke wird von
einem Plan der normalen Suche (60 s, `--leer`) unterschritten. Der **Plan des Modells** ist in 23 Fällen gültig und
erreicht dort die Schranke genau – Stufe A ist damit **beweisbar bestmöglich** gelöst. Ungültig sind nur die vier
Staffeln mit Koppelterminen (R16, R21, R22, R26). Abstand zur normalen Suche vor allem bei den parallelen Spielen
(Schranke → Suche): R3 2 → 4, R04 9 → 10, R11/R12 2 → 35, R14 4 → 14, R19 6 → 35, R24 4 → 38, R25 6 → 24, R26 5 → 20;
in 14 Staffeln sind 0 möglich, die Suche hatte davon in 10 Fällen 1–23. Hallenbelegung ist überall 0, Pflichtspieltage sind in R08 und
R13 je 2 unvermeidbar, und in R22 sind 80 Spiele zwangsläufig ohne Termin. Dafür hat der Modellplan mehr Sperrtermin-
Verstöße (Stufe B ist nicht im Modell). Bei R11/R12 kosten zwei statt 35 parallele Spiele die vereinsinternen Spiele
am Anfang (Rangfolge A3 vor A5). Der Vergleich lief mit der normalen Suche, nicht mit dem Automodus, der die Gewichte
nach der Rangfolge lenkt (die CLI kann ihn noch nicht).

**Versuch Startplan (Variante 1, 15./16.10.2026):** Eine von vier Inseln beginnt mit dem Plan des Modells
(`Optimierungseinstellungen.Startplan`/`StartplanInseln`, CLI `optimieren --start PLAN [--start-inseln N] [--auto]`).
Kostenmodus (12 Staffeln, 60 s, 2 Startwerte): Kosten insgesamt neutral (R24 klar besser, ≈ 790 T → 650 T, sonst
gemischt), kein Hängenbleiben – aber die Suche gibt den Vorsprung bei den parallelen Spielen wieder her (R11: Start 2,
Ende 36–42), weil die Standardgewichtung sie billig macht. Automodus (R3, R11, R14, R24; 120 s, 2 Startwerte): Parallele
Spiele leer → mit Startplan (Schranke): R3 2/2 → 2/2 (2), R14 4/5 → 5/4 (4), R11 4/8 → 7/5 (2), R24 11/7 → 10/10 (4);
kein klarer Gewinn durch den Startplan, er geht in der Basisoptimierung mit Standardgewichten unter. Wichtigster
Befund: Der **Automodus allein erreicht die Schranke bei R3 und fast bei R14**; bei R11 und R24 bleibt ein Abstand von
2–6 parallelen Spielen. Folgerung: Die Schranke zuerst als **Maßstab im Automodus anzeigen** (fertig, wenn erreicht);
den Startplan erst wieder versuchen, wenn Stufe B im Modell ist und der Automodus ihn nach der Basisoptimierung mit
festgehaltener Stufe A übernimmt.

**Stufe B im Modell (16.10.2026):** Sperr- und Ausweichtermine exakt (je Spiel und Tag), Heimkoppel als Soll minus
gekoppelte Paare belegter Koppeltermine (≤ 1 Tag, ohne Reihenfolge), Auswärtskoppel über die Zähler je Gegner (Σ max(0,
Zähler)/2) mit Paar-Variablen für gekoppelte Fahrten. Die Stufen folgen der Einteilung (A, dann B; auch nach A/B
geschobene C-Kriterien, sofern das Modell sie kennt, sonst übersprungen). Auf allen 27 Referenzstaffeln in 0–5 s je
Stufe bewiesen; bei allen gültigen Modellplänen zählt `bewerten` genau die Schranke (z. B. R19: 7 Sperrtermine
unvermeidbar bei 6 parallelen Spielen). Halbrunde/nur Vorrunde ebenfalls (je Paarung ein Spiel, Richtung frei). Anzeige im
Automodus: Spalte „Bestmöglich“ der Qualitätsansicht.

**Schritt 2 umgesetzt (16.10.2026):** Koppeltermine exakt (je Mannschaft und Tag: zwei Heimspiele nur auf Koppelterminen
≥ 3:30 h auseinander, zwei Auswärtsspiele nur mit passendem Auswärtskoppel-Wunsch, nie heim und auswärts, Zweitzeit nur
mit Partner) – alle Modellpläne gültig, auch R16/R21/R22/R26. C-Kriterien im Modell (auch als Schranke, wenn nach A/B
geschoben): gleiche Heimtermine, 2 Spiele/Woche, 3-Tage-Abstand, Ungleich H/A (alle in Stichproben exakt), Wechsel H/A
(exakt, aber für HiGHS zu schwer: als Schranke oft unbewiesen, im Feinschliff ohne Verbesserung in 20 s – bleibt dem
Automodus). Feinschliff nach A/B: Ansetzungen festlegen, Hilfsspalten ergänzen, lösen und mit diesem Startpunkt die
C-Kriterien gewichtet verbessern (R3: C-Kosten 322 Mio → 1,2 Mio). Automodus mit Startplan: alle Inseln beginnen damit,
keine Basisoptimierung, der Startplan ist sofort bester Plan nach Stufen; `AutoObergrenzen` halten die A/B-Werte fest
(Überschreitung zählt wie ein harter Fehler), weil `Stufenwert` innerhalb einer Stufe nur die Summe vergleicht. Ergebnis
(60 s, 2 Kerne): A/B bleiben exakt bestmöglich (parallele Spiele z. B. 34 → 7, 25 → 2, 27 → 6, 16 → 4), C teils besser
(3-Tage, 2/Woche), teils schlechter (Ungleich und Wechsel H/A) – der Preis der Rangfolge. Oberfläche: Start im Automodus
wartet auf die Schranke und nimmt den HiGHS-Plan (außer gemerkter/gesicherter Plan gewählt). CLI: `optimieren --highs`,
`schranke --stufen`.

**Umbau nach Peters Rückmeldung (16.10.2026):** Zwei getrennte Wege statt HiGHS-Start im Automodus. (1) Automodus wie
bisher (Basisoptimierung, A/B drängen, C glätten). (2) Drittes Verfahren **HiGHS**: A/B-optimaler Plan (Kacheln zeigen je
Stufe den Zwischenstand), angehalten zur Wahl; „Fortsetzen“ = Automodus mit `AutoTausch` (10, 5): sofort C glätten, bester
Plan nach Tauschwert 10·A + 5·B + C (A/B nur gegen deutlich besseres C), A/B-Gewichte zu Beginn „extrem hoch“, damit die
Suche in der Nähe des Optimums bleibt (ohne das lief sie mit den normalen Gewichten sofort weg – R11: 25 parallele Spiele –
und der beste Plan änderte sich nie). R11 nach 60 s: A/B unverändert, Wechsel H/A 101 → 73 (40 Mio → 167 T), gesamt
69 → 30 Mio; Peters Verbandsliga bewegte sich in 60 s auf 2 Kernen nicht. Stufe C (bei bestmöglichem A/B) in der Spalte
„Bestmöglich“; unabhängige HiGHS-Läufe parallel auf Modellkopien.

**Zusammengeführt (17.10.2026, Vorschlag Peter):** Das Verfahren HiGHS ist wieder entfallen; der Automodus nutzt beide
Techniken. HiGHS rechnet ab dem Start nebenher; `Inseloptimierer.HighsEinspielen` übernimmt (1) die bewiesenen Schranken
je A/B-Kriterium – das Drängen einer Stufe endet, sobald der beste Plan sie erreicht; ihre Gewichte gehen dann auf
„extrem hoch“ (Schutz), danach B bzw. C glätten; sind A und B bei der Schranke, wird nach C nicht wieder gedrängt – und
(2) den Plan, der nach dem Grundlauf geprüft wird (besser → bester Plan, die schlechtere Hälfte der Inseln startet mit ihm
neu). Tauschregel (10, 5) als Haken „A/B für C hergeben“ in der Qualitätsansicht statt eigenem Verfahren; `AutoObergrenzen`
entfällt. R11, 120 s, 2 Kerne: kombiniert A 3 · B 1 · C 169 (A/B bestmöglich ab 81 s, Wechsel H/A 101 → 80), klassisch
A 11 · B 2 · C 187 (noch beim Drängen von A). Danach (Peter): Tauschregel nur noch für B (`AutoTausch` = 5 C-Verstöße je
B-Verstoß; Vergleich Harte, A, dann 5·B + C) – A wird nie hergegeben; der Plan aus HiGHS geht schon während des Grundlaufs
an eine Insel. Nächster Schritt: Teilneuplanung mit HiGHS als Werkzeug einer Insel
(Schritt 3, LNS: Ausschnitt freigeben, A/B als Bedingung, C als Ziel – dort auch Wechsel H/A).

**O7 Schritt 3 – Teilneuplanung, Prototyp (17.10.2026, `andigen neuplanen`):** `Ligaschranke.Neuplanen` legt die
Ansetzungen des Plans je Spalte als Zeile fest, ergänzt die Hilfsspalten (alle Ziele minimiert) und hält jedes A-Kriterium
(ohne Tauschregel auch jedes B-Kriterium) bei seinem Wert im Plan fest. Dann je Schritt ein Ausschnitt frei – zwei von drei
Mal alle Spiele zweier Mannschaften auf allen Terminen, sonst die Spiele von sechs Wochen auf Terminen in diesen Wochen –,
HiGHS (5 s, mit dem Plan als Start) minimiert die Zahl der C-Verstöße (mit Wechsel H/A; mit Tauschregel 5 × B + C). Die echte
Bewertung entscheidet (harte Fehler und A nicht mehr, B nicht mehr, weniger C). Ergebnisse, 2 Kerne:
R11 vom Plan des Automodus (120 s, A 3 · B 1 · C 178): nach 120 s C 147 (Wechsel H/A 81 → 40, dafür 3-Tage 4 → 8,
2 Spiele/Woche 2 → 8), 9 von 154 Ausschnitten angenommen; Wochen-Ausschnitte bringen kaum etwas.
Peters Verbandsliga (nur Rückrunde) vom HiGHS-Plan (A 8 · B 42 · C 157): 180 s mit 2 Mannschaften C 153, 110 s mit
4 Mannschaften C 151 – bei bestmöglichem A/B ist dort wenig Spielraum (Koppel- und Sperrtermine).
**Abstand H/A genähert (17.10.2026):** nur in der Teilneuplanung (`Ziel(k, naeherung: true)`, nie für Schranken): Lage
jedes Spiels in seiner Halbrunde (0 … 1 zwischen erstem und letztem echten Datum) × Spiele je Halbrunde; je Paarung
z ≥ |Lage Rückspiel − Lage Hinspiel| − 0,5, je Mannschaft das größte z (gespiegelter Plan = 0; Vorrunde bei „nur
Rückrunde“ fest). Start R11: Modell 89, echt 87; Verbandsliga: Modell 71, echt 64. R11 120 s vom Plan des Automodus:
C 178 → **120** (Abstand H/A 87 → 49, Wechsel H/A 81 → 52; ohne Abstand im Modell: 147), 23 von 77 Ausschnitten
angenommen. Verbandsliga 120 s vom HiGHS-Plan: C 157 → 147 (vorher 153), nur 2 von 816 Ausschnitten.
**Im Automodus (17.10.2026):** Ausschnitte wachsen (2 Mannschaften; nach max(4, N/2) Schritten ohne Erfolg eine mehr bis N/2,
dann von vorn; Zeitgrenze mitwachsend); Wochen-Ausschnitte entfallen. `Teilneuplaner` (Engine, eigener Faden, gestartet vom
`Optimierungsdienst` bzw. `andigen optimieren --neuplanen`): nach dem Grundlauf Runden zu 30 s ab dem besten Plan, angenommen
nach dem Maßstab des Automodus (`Inseloptimierer.NachStufen`/`IstBesser`, also mit C-Ausreißern), Einspielen per
`Inseloptimierer.PlanEinspielen` (bester Plan, schlechteste Insel startet damit neu). Befund: Mit dem eigenen Maßstab (ohne
Ausreißer) fand sie in R11 Pläne mit C 146–152, die der Automodus wegen 3–4 C-Ausreißern ablehnte. Mit seinem Maßstab, R11
240 s, 2 Kerne: C **161** (ohne Teilneuplanung 171), danach fand sie nichts Ausreißerfreies mehr; die C-Kosten steigen
(4,8 Mio statt 0,55 Mio), weil nur Verstöße zählen. Bremse ist die Ausreißer-Regel – nächster Schritt: Ausreißer im Modell
(je Mannschaft und Kriterium die Grenze aus der Basis) oder die Regel überdenken.
**Setzliste genähert, Plan aus HiGHS sofort (17.10.2026):** Setzliste wie im Original (i-tes Spiel der Halbrunde gegen einen
a Plätze entfernten Gegner verletzt sie bei i > N − 1 − a), i geschätzt aus der Lage des Termins → feste Kosten je
Termin-Spalte (0 oder 2), ohne Hilfsspalten. R13 mit aktiver Setzliste (Kopie, Plan des Automodus, C 78: Setzliste 29,
Abstand 25; Modell 26 bzw. 29), je 120 s: nur Setzliste C 60/64 (Abstand wird schlechter: 27/35), nur Abstand C 40
(Setzliste 28), **beide C 32** (Abstand 6, Setzliste 14) – Peters Vorschlag (mit Setzliste Abstand weglassen) geprüft und
verworfen. Plan aus HiGHS: beendet den Grundlauf, sobald er vorliegt (frühestens nach 10 s), und wird sofort geprüft und
angezeigt; die eine Insel, die vorher schon damit rechnete, entfällt.
**Weitere C-Kriterien im Modell (17.10.2026):** 60-km-Regel genau (Auswärts-Termin-Spalte an einem Werktag bei einem Gegner
ohne Wochenspiel), Pausen der Spielverteilung genau wie `KernPlan.ZusatzZaehlen` (je Mannschaft und möglichem Spieltag a:
p ≥ Spiel an a − Spiele im Fenster danach mit zwei Spieltagen; Rundenbeginn/-ende anderthalb; ohne Koppel-Abzug) – Start
R11 Modell 9/echt 9, Verbandsliga Rheinhessen Rückrunde 7/7. 120 s Teilneuplanung: R11 C 227 → 184 (Pausen 9 → 6),
Verbandsliga Rheinhessen C 174 → 150 (Pausen 7 → 2). Länge/Überlappung der Spieltage hängen an der Reihenfolge aller Spiele
jeder Mannschaft – nicht modelliert. Leitstand: Karte „Teilneuplanung mit HiGHS“ (Erklärung, Zustand, Zähler, letzte
Schritte); Qualitätsansicht: Verstöße mit eigenem Bildlauf rechts (immer im Blick).

**Ein bester Plan (17.10.2026):** Die Teilneuplanung lief in Runden zu 30 s und bot ihren Plan erst am Ende der Runde an;
die nächste Runde begann beim besten Plan der Suche – Fortschritt von HiGHS ging so verloren oder kam spät. Jetzt fortlaufend:
jeder angenommene Ausschnitt sofort `PlanEinspielen` (Rückruf `Verbessert`); vor jedem Ausschnitt fragt `Ausgangsplan`, ob der
beste Plan des Automodus besser ist – dann wird er neuer Ausgangsplan (Ansetzungen festlegen, Hilfsspalten ergänzen,
Bedingungen neu). Auch die Zwischenpläne der Schranke (nach jedem Schritt) gehen sofort an `PlanEinspielen`. Kreisklasse
(7), 120 s: viermal sofort bester Plan, C 239 → 201. Leitstand: HiGHS im Schaubild oben rechts; Leiste „Ganzer Prozessor“ mit
gemessener Rechenzeit je Faden (`Rechenfaeden`: Windows `GetThreadTimes`, Linux `CLOCK_THREAD_CPUTIME_ID`) – HiGHS ist kein
zusätzlicher Kern, sondern ein Anteil am Prozessor.

**Schranke als Summe je Stufe (17.10.2026, Entscheidung Peter):** Die Kette war lexikografisch je Kriterium (A2, A3, … B4), der
Automodus vergleicht aber Summen je Stufe; die addierten Kettenwerte waren keine Schranke der Summe (Verbandsliga: Kette
parallele Spiele 0 → Pflichtspieltage 2, „A ≥ 2“, gefunden wurde A = 1 + 0). Jetzt: A1 → Summe A → Summe B → C. Vor jeder
Summe die Kriterien einzeln auf Kopien (A nach A1, B bei festem A); ihre Summe kommt als Bedingung ins Modell und macht den
Beweis meist sofort möglich. `Schrankenbericht.SchrankeA/SchrankeB`, Automodus `SchrankenSetzen(a, b)`, `AmZiel` über
`BesterWert.A/B`; Teilneuplanung hält die Summen. R11: A ≥ 3 in 9 s; die Summe B ist dort in 20 s nicht beweisbar (vorher
lexikografisch 3) – B bleibt dann offen. C nur noch, wenn die ganze Kette bewiesen ist.

**Eine Vergleichsregel (17.10.2026, Aufräumen Schritt 2):** `Stufenvergleich(Tausch)` ist die einzige Regel für „besser“
(bester Plan, Teilneuplanung, Stillstand der Suche, Zurückziehen beim Glätten mit `BSpielraumBeimGlaetten` = 1);
`Stufenwert.IstBesserAls` = `Stufenvergleich.Streng`. Der Automodus bewertet Pläne mit `Auswerten` → `Auswertung` (Wert,
Anzahl/Kosten je Kriterium, Verstöße je Mannschaft) statt über gemeinsame Felder – vorher hing z. B. der Beginn des Glättens
nach der Schranke an der zuletzt bewerteten Suche statt am besten Plan. Tausch-Faktor 5 = `Stufenvergleich.StandardTausch`,
Zeit je Schranken-Stufe = `Ligaschranke.StandardZeitJeStufe` (20 s, auch CLI).

**Rangfolge C vor Ausreißern (17.10.2026, Vorgabe Peter):** `Stufenwert.IstBesserAls` vergleicht (harte, A, B, C-Anzahl,
Ausreißer, C-Kosten) statt Ausreißer vor C – sonst konnte ein „besserer“ Plan mehr C-Verstöße haben (Teilneuplanung: C 146–152
abgelehnt, Inseln mit weniger Ausreißern und mehr C übernommen). Tauschwert = Tausch × B + C-Anzahl, Ausreißer danach. Pläne aus
HiGHS werden wie die der Inseln vollständig bewertet (`NachStufen`/`Einspielen` → `Pruefen`), nie mit der Näherung des Modells.
Offen: Gewichtung der C-Kriterien nach ihrer Reihenfolge (zählt jetzt jeder Verstoß
gleich – wie `Stufenwert.CAnzahl`); Kriterien ohne Modell (Abstand H/A, Spielverteilung) lehnt nur die echte Bewertung ab.

**Modell der Teilneuplanung genauer (19.10.2026):** `Spielzaehler` (Ligaschranke.Zaehler.cs) – je Mannschaft C(t, Tag) = Spiele
bis zum Tag (nur an eigenen möglichen Tagen, Gleichungskette), daraus die Stelle eines Spiels in der Liste der eigenen Spiele.
Darauf: **Spieltage** (Ligaschranke.Spieltage.cs) genau wie `KernPlan.Spieltage` – i-ter Spieltag zu lang, wenn eine Mannschaft
ihr i-tes Spiel an a hat (M(a) ≥ i) und eine andere bis a + K − 1 noch nicht (m(x) ≤ i − 1), überlappend mit m(a − 1) ≤ i − 2;
M/m je Tag mit Ja/Nein-Spalten nur für offene i (Schranken aus frühestem/spätestem Tag je Spiel). Geprüft gegen die Bewertung
auf allen Referenzstaffeln mit Plan (gleich, wenn alle Spiele auf Wunschterminen liegen; Spiele ohne Termin verschieben die
Stellen der Bewertung – Datum 0 sortiert vorn) und auf HiGHS-Plänen; Test `Reihenfolge_im_Modell_wie_in_der_Bewertung`.
Bezirksliga Süd: Modell 30 800 statt 22 300 Zeilen. **Pausen:** Rundenbeginn/-ende als ganze Tage (vorher mit Uhrzeit – am
Rundenbeginn fehlten Pausen); jetzt genau ohne Koppeltermine (mit Koppeln teilt das Original die Pause durch 1,5 – nicht
modelliert, das Modell zählt dort mehr). **Abstand H/A und Setzliste genau** (Ligaschranke.Reihenfolge.cs: Stelle je Spiel mit
Big-M an die Termin-Spalten gebunden; Abstand: n · z ≥ |n · d(j) − Σ d| − (⌈n/2⌉ − 1)) stimmen mit der Bewertung überein,
machen die Ausschnitte aber so schwer, dass HiGHS in 5 s kaum noch etwas findet: Bezirksliga Süd, 300 s, 1 Kern ab dem Plan aus
HiGHS – alles genau C 228/236, Setzliste genau 224/207/201, beides genähert 202/216/189 (Spieltage genau 200/210/198, ohne
Spieltage 204/203/196). Darum nur über `andigen neuplanen --abstand-genau/--setzliste-genau`. Die Streuung zwischen Startwerten
(±10) ist größer als die meisten Unterschiede. **Wahl der Ausschnitte:** Art × Größe nach eingesparten C-Verstößen je Sekunde,
Gedächtnis mit Halbwertszeit 60 s Rechenzeit, jedes fünfte Mal zufällig – rein gierig blieb sie an billigen Zeitfenstern
hängen (C 219 statt 192). Stand mit allem: C 184/201/216/192 (Mittel 198). Mit Inseln (`andigen optimieren --leer --highs
--neuplanen`, 600 s, 2 Kerne) war die Teilneuplanung so aber schlechter als vorher (C 215/209 statt 206/196): Die zufällige Wahl
nahm oft 3–5 Mannschaften (7,5–12,5 s, kein Erfolg), und der Vorschuss ließ große Ausschnitte immer wieder ausprobieren. Jetzt
wählt der Zufall nur die Art in kleinster Größe, Vorschuss 0,3 Erfolge auf zwei Zeitgrenzen: C 196/205 (vorher 206/196).
Abstand H/A genau zusätzlich vereinfacht: Spielt jede Mannschaft je Halbrunde einmal gegen jeden, ist Σ d = n · g/2 fest und
z ≥ |d(j) − n| (ohne die Summe in jeder Zeile) – trotzdem C 221/225, die Bindung der Stellen an die Termin-Spalten (Big-M) bleibt
für HiGHS zu schwach. Die Näherung zählt Abstand auf Plänen der Inseln deutlich zu hoch (72 echt, 84 genähert).

**Alle Kriterien im Modell der Schranke (19.10.2026):** `Ziel(k)` liefert für die Schranke die genauen Formen (Abstand H/A,
Setzliste, Spieltage über den `Spielzaehler`; sie zählen nur Spiele mit Termin und gelten erst, wenn A1 auf 0 festgehalten ist –
`genauMoeglich`, Ziele entstehen deshalb erst nach A1), für die Teilneuplanung weiter die Näherungen (`naeherung: true`). Pausen
jetzt genau auch mit Koppelterminen (gekoppeltes Paar am Rand der Lücke: Original teilt durch 1,5 → Lücke muss 3 bzw. 4,5
Spieltage lang sein; je Tag „spielt“ q, je möglichem nächsten Tag n eine Zeile mit den Paarspalten als Erlaubnis, Fenster
[E2, E3) eines, [E3, E4,5) beide (w ≤ beide), danach keines; je Mannschaft und Tag statt je Termin-Spalte – sonst 146 000
Zeilen); Test `Reihenfolge_im_Modell_wie_in_der_Bewertung` jetzt auch R21/R26 mit Pausen. Für die Doppelrunde kennt das Modell
Abstand, Setzliste und Vereinsintern nicht; `Ligaschranke.Unbekannt` listet das je Staffel (Schrankenbericht.Unbekannt nur für
A/B), die Qualitätsansicht lehnt dann A/B für das Kriterium ab (NurCGrund, beim Ziehen `Ablehnung` an der schwebenden Zeile),
Varianten heißen „Plan B1–B7 optimal“. Abstand/Setzliste genau machen das B-Modell für HiGHS schwer (Bezirksliga Süd, B mit
allen neun: in 20 s keine Variante, Schranke B 4 statt bewiesen 0 für B1–B7; Abstand/Setzliste allein auch in 120 s Schranke
0): Stufe B rechnet darum zweiphasig – erst „leicht“ (Kopie mit relaxierten schweren Zeilen; Varianten und Summe der übrigen
B-Kriterien), die Pläne im vollen Modell ergänzt (`Ergaenzen`) als Starts der schweren Varianten/Summe. Ergebnis (2 Kerne):
Varianten wieder da (Vorrang 2 Spiele/Woche: B1–B7 4, Abstand 76, Setzliste 64), der beste Plan für B bleibt Peters (102).
In der Teilneuplanung bleiben Abstand/Setzliste in A/B außen vor (genau: unlösbar schwer, genähert: verbietet echte
Verbesserungen) – die echte Bewertung entscheidet, wie vor dem 19.10. Im Feinschliff der Stufe C ebenfalls ausgelassen (Grenzen
werden berechnet). Versucht: Setzliste über Schwellen-Indikatoren auf den Zählern („bis zum Vortag mindestens k Spiele“, fest, wo die
Grenzen es entscheiden) statt Big-M-Stelle – exakt, Schranke allein 2 statt 0 (60 s), aber HiGHS findet damit schlechter
(Bezirksliga Süd: 45 bleibt 45, Big-M 45 → 35) – verworfen, Big-M bleibt. Offen: eine Formulierung, die beides kann.

Nächste Schritte: Wechsel H/A beim Glätten im Blick behalten (längere Läufe auf Peters Rechner); Modellplan
als Startplan der Suche (Schritt 2), die A festhält und B/C verbessert; Schranke im Automodus anzeigen („Stufe A
bestmöglich“).

**O9: Tabu-Suche mit voller Nachbarschaft (Vorschlag 15.10.2026).** Je Schritt alle möglichen Änderungen bewerten
(jedes Spiel auf jeden erlaubten Termin, Tausch zweier Spiele) und die beste nehmen – auch wenn sie kurz verschlechtert –,
kürzlich Geändertes ist eine Zeit lang tabu. Kommt aus Sackgassen heraus, in denen die zufällige lokale Suche hängen
bleibt. Voraussetzung: Kosten als Änderung je betroffener Mannschaft (Delta-Bewertung, auch für folgeabhängige
Kostenarten nur die Zeilen der zwei beteiligten Mannschaften). Pro Schritt einige tausend gleichartige Bewertungen –
gut für eine **GPU**.

**O10: Parallel Tempering (Vorschlag 15.10.2026).** Sehr viele Kopien des Plans mit unterschiedlicher „Temperatur“
(heiß = darf sich verschlechtern, kalt = verbessert nur), regelmäßiger Austausch benachbarter Kopien. Baut auf dem
Befund zu Simulated Annealing auf (billiger, aber mehr A-Verstöße) und ist besser steuerbar; viele kleine unabhängige
Suchen passen zur **GPU**, wenn der Plan als kompaktes Zahlenfeld vorliegt. Nebenanwendung: viele Was-wäre-wenn-
Varianten der Meldungen (Abschnitt 10, Punkt 5) auf einmal bewerten.

**GPU allgemein:** Die bestehende Suche auf die GPU zu bringen lohnt nicht (verzweigter, ungleichförmiger Ablauf;
mehr Tempo hat bisher keine besseren Pläne gebracht). Sinnvoll nur für O9/O10, und nur in zwei Stufen: (1) Prototyp
auf der CPU (Python/numpy oder vektorisiert in C#) auf den Referenzstaffeln gegen den Automodus, vor allem A/B-Verstöße;
(2) nur wenn das Verfahren besser, aber zu langsam ist, auf die GPU mit **ILGPU** (.NET, freizügige Lizenz,
GPL-verträglich, NVIDIA/AMD/Intel, CPU-Ausweichlösung). HiGHS' GPU-Löser (PDLP) bringt für unsere Modellgrößen nichts.

**Reihenfolge (Empfehlung 15.10.2026):** zuerst O7 Schritt 1–2 (untere Schranke und Startplan mit HiGHS) – kleiner
Aufwand, HiGHS ist schon eingebunden, und die Schranke ist der Maßstab für alles Weitere: Liegt der Automodus bei A/B
schon an der Schranke, lohnen O9/O10 dafür nicht. Parallel dazu der Datencheck (Abschnitt 10, Punkt 3). Danach je
nach Abstand O9 (CPU-Prototyp), dann O7 Schritt 3 bzw. O10.

**Automodus – Lenkung über die Gewichte** (Vorschlag Peter, Rest von E14; `Optimierungseinstellungen.Automodus`, `Automodus`): Der Automodus macht, was ein Staffelleiter von Hand tut – er ändert während der Rechnung Gewichte, bis die wichtigen Kriterien eingehalten sind. Ziel ist nicht der billigste Plan für eine feste Kostenfunktion, sondern möglichst wenige Verstöße in der Rangfolge, die der Staffelleiter festlegt.
- **Einteilung:** Der Staffelleiter teilt die Kriterien (16 Mannschafts-Kostenarten, vereinsinterne Spiele am Anfang, Länge und Überlappung der Spieltage) in die Stufen A, B und C ein und ordnet sie (`Stufeneinteilung`, in der Qualitätsansicht; gespeichert als Attribut `kriterienstufen` am Knoten `plan`, das der alte AndiGenerator übernimmt, ohne es zu beachten). Kriterien ohne Anzahl gehören immer zu C. Standard: A = vereinsinterne Spiele, Hallenbelegung, Pflichtspieltage, Auswärtskoppel; B = parallele Spiele, Heimkoppel, Sperr-, Ausweichtermine; C = die übrigen (bis 07.11.2026 parallele Spiele in A und Auswärtskoppel in B – getauscht nach Vorgabe Peter).
- **Bewertung nach Stufen** (`Stufenwert`, immer mit den Gewichtungen des Anwenders): harte Fehler, A-, B-Verstöße, C-Ausreißer (Mannschaften mit mehr als zwei Verstößen mehr als in der Basis je C-Kriterium), C-Verstöße, C-Kosten.
- **Basisoptimierung:** wie das Original, bis die Suche steht: mindestens 10 s, dann 10 s und 500.000 berechnete Pläne ohne Verbesserung um mindestens 1 %; höchstens 180 s. Ihr bester Plan ist der Maßstab. Entfällt beim Wechsel von der Kostenoptimierung in den Automodus.
- **Optimierung Stufe A, dann B:** die Gewichte der Mannschaften und Kriterien mit Verstößen der Stufe eine Stufe höher, bis nichts mehr anzuheben ist oder dreimal kein Fortschritt kommt; die A-Gewichte bleiben stehen.
- **Optimierung Stufe C:** in der Reihenfolge der C-Kriterien zuerst die Ausreißer, sonst die Mannschaften mit den meisten Verstößen anheben; steigen A oder B (B um mehr als 1), wird zurückgezogen, beim besten Plan neu begonnen und das nächste Kriterium genommen. Sind alle C-Kriterien durch, wieder A und B.
- **Ohne Zeitgrenzen:** Nächster Schritt, wenn sich die Verstöße der Suche 10 s und 500.000 berechnete Pläne lang nicht verbessert haben, frühestens 8 s nach der letzten Änderung (reine Rechenzeit ohne Pausen).
- **Änderung der Einteilung während des Laufs:** keine neue Basisoptimierung; sofort weiter beim wichtigsten geänderten Kriterium – in A/B zuerst nur dieses Kriterium, dann die ganze Stufe; in C ab diesem Kriterium.
- **Ergebnis:** der beste Plan nach Stufen, die angepassten Gewichtungen und die Liste der Änderungen (`Inseloptimierer.Lenkung`). Spezial-Insel im Automodus aus.
- *Beispiel (Verbandsoberliga, 3 min):* A 18 → 3, B 13 → 4 bei etwa gleich vielen C-Verstößen; Peter: „arbeitet sehr gut“.

### Nächster Schritt: Kriterien dynamisch einstufen (Peter, 27.10.2026)

Kriterien sind im Automodus nicht fest. Ein Kriterium kommt nach B (bzw. von B nach A), wenn es sich dort auf 0 oder fast 0
bringen lässt, ohne andere Kriterien zu kannibalisieren (B-Kriterien und C deutlich schlechter); sonst bleibt es in C bzw.
wandert zurück. Erster Fall: die Heim/Auswärts-Bilanz (Standard B5). Messung je 5 min Automodus mit HiGHS aus leerem Plan:
R3 Damen-BOL A·B·C 2·13·76 → 2·0·86 (Bilanz 13 → 0, Wechsel H/A 22 → 16, Ungleich H/A 4 → 0, Sperrtermine 0 → 0);
R21 Verbandsoberliga 1·127·261 → 1·63·321 (Bilanz ≈ 122 → ≈ 37, aber Sperrtermine 1 → 18, Ausweichtermine 4 → 8,
3-Tage-Abstand 11 → 35) – dort gehört sie wegen der vielen Koppelwünsche nach C. Offen: Maß für „kannibalisiert“, wann
geprüft wird (nach der Schranke von B?), Anzeige für den Anwender (einfacher Modus: „Offene Punkte im Verlauf“ neu denken).

### Offene Punkte der HiGHS-Modellierung (Stand 08.11.2026)

Die untere Schranke (`Ligaschranke`) ist eine Lockerung des echten Problems: Was das Modell nicht kennt oder nur gelockert zählt,
macht die Grenze schwächer, aber nicht falsch. Ein Kriterium, das es für eine Staffel gar nicht kennt, bleibt in C – ohne Grenze und
ohne B-Varianten (`Ligaschranke.Unbekannt`, Qualitätsansicht „HiGHS kennt es nicht“). Zuletzt geschlossen (08.11.2026): halbe
Doppelrunde, Vorgabespiele bei Halbrunde, Vor- und Rückrunde, vereinsinterne Spiele am Anfang bei der Doppelrunde.

**Kein Modell** (`Grund`, die Schranke nennt den Grund):

- Corona-Rückrunde.
- Vorgabespiele, die nicht auf einem Spieltermin der Planung liegen oder nicht zur Rundenplanung passen (mehr Vorgabespiele je
  Paarung oder Richtung, als die geplante Runde Spiele hat). Das ist ein Widerspruch in den Daten, kein Mangel des Modells.

**Kriterien, die das Modell nicht kennt:**

| Kriterium | fehlt bei | Ursache |
|---|---|---|
| Abstand Heim/Auswärts | Doppelrunde (auch halbe) | genaue Form nur für Hin- und Rückrunde bzw. nur Rückrunde ohne Doppelrunde; bei Halbrunde und Vorrunde ohne Doppelrunde zählt sie wie das Original 0 |
| Setzliste | Doppelrunde | genaue Form nur ohne Doppelrunde |
| Abstand H/A, Setzliste, Spieltage (Länge, Überlappung, letzter Spieltag) | Vorgabespiele; unvermeidbare Spiele ohne Termin (A1 > 0) | die genauen Formen zählen nur Spiele mit Termin (`genauMoeglich`); der Spielzähler fehlt bei Vorgabespielen |
| Abstand H/A, Setzliste, Spieltage | halbe Doppelrunde; ungleich viele Spiele je Mannschaft; feste Spiele ab dem ersten Spieltag | `Spielzaehler.Anlegen` liefert nichts (bei der halben Doppelrunde steht eine Paarung für zwei Spiele, die frühesten und spätesten Tage je Spiel bildet der Zähler nicht ab) |

**Nur gelockert gezählt** (Grenze gültig, aber schwächer; der Plan des Modells kann dort von der Bewertung abweichen):

- Wechsel H/A: Das Modell zählt die einfache Anzahl, nicht den steigenden Zuschlag des Automodus (seit 29.10.2026). In Stufe C rechnet
  HiGHS den Wechsel gar nicht (zu schwer).
- Parallele Spiele: nur die direkten Fälle, nicht die weitergereichten.
- Heimkoppel: jedes Paar belegter Koppeltermine höchstens einen Tag auseinander, ohne Reihenfolge und Ausschlüsse.
- Vereinsinterne Spiele am Anfang: gleichzeitige Spiele zählen nicht; fehlt einer Mannschaft in einer Runde ein Vereinsspiel ganz,
  zählt das Modell nur die fremden Spiele davor (das Original alle).
- Zweitzeiten von Koppelterminen sind auch ohne Partner erlaubt.
- Nur Rückrunde: Feste gekoppelte Fahrten der Vorrunde senken die Zähler schon vorab.
- Teilneuplanung: Abstand H/A, Setzliste und bei Koppelterminen die Pausen genähert (genau wären die Ausschnitte für HiGHS zu schwer).

**Rechenaufwand** (das Modell stimmt, aber die Grenze bleibt offen):

- Abstand H/A und Setzliste genau: HiGHS beweist selten mehr als 0.
- Schwere Klassen ohne feste Vorgaben: Die Summe B bleibt oft unbewiesen (Regionalliga aus `Downloads`, ohne Vorgabespiele: Grenze
  11, Plan von HiGHS 18 bis 23, die Suche 13). Die B-Pläne von HiGHS sind dort deutlich schlechter als die der Inseln.
- Stufe C: feste Zeit, meist unbewiesen.

**Vorschlag für die Reihenfolge:** 1. Spieltage, Abstand H/A und Setzliste mit Vorgabespielen (betrifft die Regionalliga); 2. Spielzähler
für die halbe Doppelrunde, dann auch dort die Spieltage; 3. Abstand H/A und Setzliste bei der Doppelrunde; 4. Wechsel H/A steigend im
Modell; 5. Corona-Rückrunde nur auf Nachfrage.

## 12. Kompaktspieltage (Turnierrunden der Jugend, Stand 12.10.2026)

**Name:** In Oberfläche und Anleitung heißt der Modus **Kompaktspieltage** (Peter, 12.10.2026: „Blockspieltage“ oder „Kompaktspieltage“ sind beide geläufig). Die Bezeichner im Code (`Turnier…`) und der Befehl `andigen turnier` bleiben vorerst.

**Anlass:** Die Jugend-Verbandsoberliga spielt nur an Turniertagen (Halbrunde, 6–10 Mannschaften). Die Vereine melden über eine Umfrage (Google Formulare, CSV) je Sonntag „möglicher Heimspieltag“ und/oder „möglicher Auswärtsspieltag“ oder „können nicht“, dazu Halle, ob zwei Spiele parallel möglich sind, und Bemerkungen (z. B. Zeitwünsche).

- **3er-Turnier:** 3 Mannschaften, Ausrichter – Gast 1, Gast 1 – Gast 2, Ausrichter – Gast 2 (10, 13, 16 Uhr).
- **4er-Turnier:** 4 Mannschaften in zwei Runden (11 und 14 Uhr): Ausrichter und eine zweite Mannschaft spielen je gegen die beiden übrigen. Die zweite „Heimmannschaft“ ist in Wahrheit Gast, ihr Spiel wird in click-TT in die Halle des Ausrichters verlegt. Die Halle muss zwei Spiele parallel erlauben.
- **Bedingungen:** jede Paarung genau einmal, höchstens ein Turnier je Mannschaft und Tag, Ausrichter kann zuhause, alle anderen auswärts. Es zählen nur die Meldungen der Umfrage, nicht die Sperrtermine und spielfreien Tage aus click-TT. **Vorrang** hat: jede Mannschaft richtet mindestens ein Turnier (mit zwei eigenen Begegnungen) aus – lieber ein Verstoß gegen eine Meldung als eine Mannschaft ohne Heimspieltag.
- **Wünsche als Freitext** (z. B. „erst ab 12 Uhr“, „Prio für Heimspieltag am 6.12.“): werden vorerst nur angezeigt. Besser als eine KI: feste Felder in der Umfrage (frühester Beginn, Wunschtermin für den Heimspieltag), der Freitext bleibt für Sonderfälle.
- **Rechnerische Grenze:** In beiden Formen spielt jede Mannschaft zwei Spiele je Turnier. Bei gerader Mannschaftszahl (6, 8, 10) hat jede Mannschaft eine ungerade Zahl von Gegnern – mit 3er und 4er allein geht der Plan dann nie ganz auf. Bisher bleibt dann für jede Mannschaft eine Paarung übrig, die als **Einzelbegegnung** mit möglichst kurzer Fahrt ausgetragen wird (Form `Einzel`; geprüft auf Heim/Auswärts, höchstens eine je Mannschaft, zählt nicht als ausgerichtetes Turnier).

**Stufen:**

- [x] **Prüfen** (`andigen turnier pruefen <xml> <csv>`): erkennt im Plan aus click-TT die Turniere (`Turniererkennung`), liest die Meldungen (`TurniermeldungenCsv`, repariert falsch kodierte Umlaute, letzte Meldung je Mannschaft gilt) und meldet alle Verstöße (`Turnierpruefung`); Bemerkungen werden zum Selbstprüfen ausgegeben. Für Turniere mit Befund schlägt die Prüfung passende Ausweichtage vor (Beispiel 2026: das Turnier in Trier-Olewig, nachträglich vom 08.11. auf den 01.11. verlegt).
- [ ] **Planen:** selbst einen Plan aus 3er- und 4er-Turnieren (und Einzelbegegnungen) suchen. Versuch 12.10.2026 (Plan 2026, nur 4er, exakte Überdeckung): über 120.000 gültige Pläne nach 5 Minuten, Suche nicht beendet – die Aufgabe ist also die Auswahl. Ziele nach Peter (12.10.2026):
  - *Voraussetzungen:* Meldungen, Wunschtermine und Zeitwünsche, jede Paarung genau einmal, jede Mannschaft mindestens ein Heimspieltag (3er oder 4er).
  - *1. Fahrtstrecken* möglichst kurz (Hallen brauchen Postleitzahl bzw. Adresse; zuerst Luftlinie, später Routenplaner).
  - *2. Gleichmäßiger Stand:* zu jedem Zeitpunkt haben alle Mannschaften etwa gleich viele Spiele; keine ist fast fertig, während eine andere kaum angefangen hat.
  - *3. Gemeinsamer Spieltag:* mindestens ein Tag, an dem möglichst alle Mannschaften spielen.
  - *Abwägung im Programm statt fester Gewichte* (Peter, 12.10.2026): Der Planer legt mehrere gute Varianten vor (kürzeste Strecke, gleichmäßigster Stand, mit gemeinsamem Spieltag und Kompromisse dazwischen); Karte mit Hallen und Fahrten je Variante, km je Mannschaft. Einzelne Turniere festhalten und den Rest neu rechnen (13.10.2026 gestrichen: es wird das Optimum gesucht, nicht iteriert).
  - *Versuch 12.10.2026* (Luftlinie × 1,3, Plan 2026): Peters Plan ca. 5.570 km, kürzester gefundener Plan ca. 4.160 km – aber dauerhaft ein Turnier Abstand im Stand und kein gemeinsamer Spieltag. Die Kriterien ziehen gegeneinander.
  - *Vergleich Bericht „Terminwünsche“ (PDF) mit der click-TT-XML* (Verbandsoberliga, 12.10.2026): Heimtermine mit Uhrzeit, Halle, max. Heimspiele (`maxParallelGames`), Heimkoppel (unbedingt/möglich = `coupleGame` hard/soft), Sperrtermine, Auswärtskoppeln mit Übernachtung (`onSameDay`), 60-km-Liste (`noWeekGame`) und Doppelspieltage (`noDoubleDays`) stehen auch in der XML. **Nur im PDF:** Adressen der Spiellokale 1–3, Bemerkung des Vereins (Freitext-Wünsche, bei 4 von 12 Mannschaften), Ball. Eine Abweichung: Bei SV Windhagen stehen Sperrtermine der Rückrunde nur in der (älteren) XML.
  - *Region und Name* (Peter, 12.10.2026): Das Programm wird deutschlandweit eingesetzt – Karte und Entfernungen ohne Annahmen über eine Region, nur aus den Planungsdateien (Adressen der Spiellokale); Einschränkung höchstens auf Deutschland. Entfernungen sind für die Planung nur im Turniermodus nötig (der noch einen besseren Namen braucht); für normale Staffeln dienen sie der **Prüfung der 60-km-Regel** (nächster Schritt).
  - *Zusätzliche Importe als erster Schritt der Einrichtung einer Staffel* (Peter, 12.10.2026): Nach der click-TT-XML fragt die Einrichtung nach weiteren Dateien – Bericht „Terminwünsche“ (PDF: Hallenadressen, Bemerkungen), „Mannschaftsaufstellungen“ (CSV: QTTR → Vorschlag für die Setzliste; Schnitt der besten 4 bzw. 6 Stammspieler ohne Reservespieler) und bei Turnierrunden die Umfrage (CSV). Gilt auch für die Jugend-Verbandsoberliga („Turniersystem“).
  - *Hallen der Nachbarmannschaften* (umgesetzt 12.10.2026, Korrektur `HallenNachNamen`): Der Hallenname aus click-TT (`courtHall`) wird an Heimterminen und Nachbarspielen übernommen (Attribut `courthall`, nie in der Änderungsdatei); die Hallenbelegung zählt bei bekannten Hallen nur dieselbe Halle. Verbandsoberliga: bei Mülheim-Urmitz 10 von 19, bei Simmern 9 von 17 Heimspielen der Nachbarmannschaften in einer anderen Halle. Nachweis im Original (13.11.2026): `TMannschaft.GetHallenBelegung` vergleicht nur `Location` (Spiellokal-Nummer), `courtHall` wird nie gelesen; ohne Nummern ist „leer = leer“, jedes Heimspiel einer Vereinsmannschaft ±1:29 h belegt die Halle. Testdaten, Original → nach Namen: R09 6 → 0, R12 14 → 1, R19 4 → 1; R11 0 → 5 (Spiellokal 1/2 von Hand bei den Nachbarn, die eigenen Termine ohne Nummer – laut click-TT dieselbe Halle, höchstens ein Spiel). Ergänzt (13.11.2026): Heimspiele ohne Hallennamen (R21: 30 von 136 Heimspielen der Nachbarn, Jugend) bekommen beim Laden die häufigste Halle der übrigen Heimspiele ihrer Mannschaft (`RefMannschaft.Ersatzhalle`); vorher hing das Ergebnis dort an der PDF (ohne Nummern zählte jedes Spiel, mit Nummern keins). Zeitfenster ±1:29 h unverändert.
  - *Änderungsprotokoll von click-TT* (geprüft 12.10.2026, **verworfen**): nur per Kopieren/Bildschirmfoto; Verlegungen auf Sperrterminen sind ohnehin klar, die übrigen haben kurzfristige Gründe (Hallenbelegung, Spieler verhindert, Nominierungen) – keine Information für die nächste Saison (Peter).
  - *Hallenadressen:* aus dem click-TT-Bericht „Terminwünsche“ (PDF, nu.Dokument 019; Zuordnung über die Vereinsnummer, Halle aus der Umfrage). Nebennutzen für normale Staffeln: Entfernungen könnten die 60-km-Regel vorschlagen.
  - *Prüfung der 60-km-Regel* (umgesetzt 12.10.2026): Die Wettspielordnung des RTTVR kennt **kein** Maß; die Liste „gesperrte Auswärtsspiele unter der Woche“ (`noWeekGame`) ist ein Vereinswunsch (§ 5.2: Sa/So verbindlich, je nach Ebene auch Freitag bzw. Mo–Fr 19:30–20:30). In der Verbandsoberliga sperren 5 von 12 Mannschaften pauschal alle Gegner. Deshalb nur **Hinweise**: Luftlinie zwischen den Hallen (Postleitzahl und Ort → Koordinaten aus GeoNames, CC BY 4.0, eingebettet als `plz-de.csv.gz`, erzeugt mit `tools/geonames/plz_tabelle.py`; deutschlandweit, ohne Netz), Grenze einstellbar (Vorgabe 60 km), geprüft nur bei Gastgebern mit Heimterminen unter der Woche **und** am Wochenende (Peter, 12.10.2026: nur dann entscheidet die Sperre; unter der Woche = Mo–Do, Freitag nur, wenn er laut Einstellung `friday-is-part-of-weekend` nicht zum Wochenende zählt; `Datenbearbeitung.FreitagZaehltZumWochenende` aus den Optionen der Sitzung). Ohne solche Gastgeber (z. B. Verbandsoberliga: nur Sa/So) sagt die Seite ausdrücklich, dass es nichts zu prüfen gibt. **Fehlende Sperren setzen…** (Peter, 12.10.2026): eine Rückfrage für alle Treffer, setzt nur fehlende (`WochenspielSperrenSetzen`), Protokoll auf der Seite (Zeitpunkt, Grenze, je Sperre Gast/Gastgeber/km); „Standard“ nimmt sie zurück (`WochenspielSperrenEntfernen`). Unnötige Sperren werden nicht automatisch entfernt. Adresszeilen mit Anhang nach „PLZ Ort“ (SV Windhagen: „…, 53578 Windhagen, Fax: GPS:50.63599°N 7.35227 °E“) wurden zunächst nicht erkannt; jetzt zählt der letzte Teil „PLZ Ort“, eine GPS-Angabe wird als genauere Lage übernommen (`Spiellokaladresse.Lage`). „Sperre fehlt vermutlich“ (weiter, keine Sperre) und „Sperre vermutlich unnötig“ (Sperre, höchstens so weit); wer alle Gegner sperrt, wird nicht bewertet. Anzeige auf der Einrichtungsseite „Daten aus click-TT“ und je Gegner auf der Seite „Wochenende (60-km-Regel)“ (Entfernung und Marke „weit“/„nah“). Spiellokal der Mannschaft: Nummer an der Mannschaft, sonst die häufigste der Heimtermine, sonst 1.
  - *Erfassung in click-TT statt Umfrage* (Peter, 12.10.2026): Peter erfasst die Meldungen selbst in den Terminwünschen der Mannschaften (Anleitung `Doku/KOMPAKTSPIELTAGE.md`): Sonntag mit Uhrzeit = Heim möglich (früheste Beginnzeit), mit `*` = Ausweichtermin, leer = auswärts möglich, `frei` = Sperrtermin, max. Heimspiele 2 = 4er-Spieltag möglich. „Nur Heim“ über eine Zeile `Nur Heim: TT.MM., …` in den Bemerkungen (aus dem PDF). Das Bemerkungsfeld der Gruppe kommt nicht in die XML; erkannt wird der Modus deshalb über eine Frage in der Einrichtung (Vorschlag „ja“, wenn alle Heimtermine sonntags liegen). Der CSV-Import der Umfrage entfällt damit (bleibt nur für die Prüfung mit `andigen turnier pruefen`).
  - *Entscheidungen zur Oberfläche* (Peter, 12.10.2026):
    - **Einschalten:** Nur bei einer Halbrunde (Voraussetzung) bekommt die Einrichtung eine zusätzliche Seite **„Klasse mit Kompaktspieltagen“**: Erklärung, was Kompaktspieltage sind, und ein Schalter. Die Seite steht nach der Rundenplanung (dort wird die Halbrunde gewählt) bzw. vorn, wenn die Halbrunde schon eingestellt ist. Wer sie irrtümlich eingeschaltet hat, bekommt sie beim nächsten Öffnen noch einmal zum Zurücknehmen; danach liegt der Schalter in den Einstellungen.
    - **Erkennung** (Peter, 12.10.2026): An den Stammdaten der XML ist eine Halbrunde nicht zu erkennen (die Jugend-VOL läuft von August bis Mai). Der Verband kennzeichnet solche Klassen im Namen mit „(HR)“ (Hinrunde/Herbstrunde) bzw. „(FR)“ (Finalrunde/Frühlingsrunde) – `Halbrundenname.Kennzeichen`. Für sie ist die Rundenplanung ohne Rückfrage fest: „(HR)“ → `NurVorrunde`, „(FR)“ → `NurRueckrunde` (`Plansitzung.VorgegebeneRundenplanung`, gilt auch für gespeicherte und Standardoptionen; keine Meldung als abweichende Einstellung). Gefragt wird nach Kompaktspieltagen, wenn die Termine (Terminwünsche und Plan) überwiegend am Wochenende liegen: mindestens doppelt so viele Wochenendtage wie Werktage, bis zu drei Werktage für einzelne Spiele stören nicht (`Kompaktplanung.InFrage`, `WochenendeUeberwiegt`). Offen: Planen einer „(FR)“-Klasse mit `NurRueckrunde` ohne Spiele der Vorrunde ist noch nicht erprobt.
    - **Entfernungen:** Luftlinie genügt; in Oberfläche und Anleitung deutlich sagen, dass nach Luftlinie optimiert wird.
    - **Karte:** Umriss von Deutschland und den Bundesländern, wenige wichtige Städte, die Spielorte eingezeichnet; der Ausschnitt zoomt auf den Bereich, in dem alle Spielorte liegen. Ohne Internet (Umrisse und Städte eingebettet).
    - **click-TT beim 4er-Spieltag:** Peter trägt jedes Spiel normal ein (linke Mannschaft = Heimmannschaft) und verlegt beim Spiel der zweiten „Heimmannschaft“ die Halle, mit dem Text der Halle des Ausrichters. Das Programm exportiert entsprechend und listet die Spiele, deren Halle zu verlegen ist.
    - **Einzelbegegnungen** (Peter, 12.10.2026): so wählen, dass die Fahrten nicht zu weit sind; die Heimmannschaft so, dass die Zahl der echten Heimspiele über alle Mannschaften gleichmäßig verteilt ist.
  - *Einbindung:* Eingabe in den Spielplandaten (CSV-Import der Umfrage auf Sperrtermine und Heimspieltermine), eigener Turnierplaner statt des Optimierers, Ergebnis als normaler Plan (Ansichten, Druck, click-TT-CSV).
- [x] **Oberfläche, Teil 1** (12.10.2026): Punkt „Klasse mit Kompaktspieltagen“ in der Einrichtung (nur bei Halbrunde; Attribut `kompaktspieltage` am Knoten `plan`: `ein`, `bestaetigt`, `aus`), Ansicht „Kompaktspieltage“ (`KompaktspieltageAnsichtViewModel`, `Kompaktplanung.Auswerten`): Meldungen aus der XML (Sonntag mit Heimtermin = Heim, ohne = auswärts, Sperrtermin = kann nicht, max. Heimspiele ≥ 2 = 4er möglich, „Nur Heim:“ aus der Bemerkung), Prüfung mit `Turnierpruefung`, Karte (`Kartenbau`, `Kompaktkarte`; Umrisse Natural Earth, `tools/karte/umrisse.py`), km in Luftlinie hin und zurück.
- [x] **Planen in der Oberfläche** (12.10.2026): `Kompaktplaner` (Engine) – randomisierte Tiefensuche über alle möglichen Spieltage (Dreier, Vierer, bei gerader Zahl Einzel; je Sonntag), Paarung mit den wenigsten Möglichkeiten zuerst, die ersten vier nach km mit Zufallsstreuung; jede Mannschaft höchstens einmal am Tag, mindestens einen Spieltag ausrichten (rechnerische Untergrenze bei 5/6 Mannschaften), höchstens eine Einzelbegegnung. Ohne Lösung schrittweise Verstöße, erst danach Mannschaften ohne Heimspieltag. Danach Sonntage verlegen (Stand, gemeinsamer Spieltag) und Heimrecht der Einzel tauschen (echte Heimspiele gleichmäßig); Pareto-Front über km, Stand, gemeinsamer Tag, Heimspiele; Varianten ausgewogen (10 % km ≈ ein Spieltag Rückstand ≈ ein fehlender gemeinsamer Tag), kürzeste Fahrten, gleichmäßiger Stand, gemeinsamer Spieltag. Prototyp in Python mit dem Plan 2026: ca. 2.900–3.450 km statt 4.040 km (Luftlinie, hin und zurück), Stand bis 1 Spieltag, alle 9 an einem Tag möglich. Festhalten (`kompaktfest`) und die anfangs vorgesehenen Fahrtwünsche hat Peter am 13.10.2026 gestrichen. Kompaktmodus des Hauptfensters (Peter, 12.10.2026): Kompaktansicht als Hauptansicht oben in der Navigation, ohne Kosten/Qualität/Meldungen und Verfahren, eigene Kacheln, ▶ berechnet Varianten; Ansicht nur, wenn die Klasse in Frage kommt.
- [x] **Vollständige Suche nur aus 4er-Spieltagen** (Peter, 13.10.2026: gültig sind in der Jugend-VOL nur reine 4er-Pläne; 3er nur zeigen, wenn kürzer): `Viererbaum` – Branch and Bound bei 9 bzw. 10 Mannschaften (jede richtet genau einen 4er aus), nur Spieltage ohne Verstoß mit möglichem Sonntag, Verzweigung über die engste Paarung, kürzeste zuerst, Schranke max(je Gast die nächsten freien Gastgeber, je Gastgeber die nächsten Gäste), Sonntage erst am vollständigen Plan; erste Ebene parallel. Abschätzung (Knuth-Stichproben, Python, Daten 2026): ohne Schranke ca. 8·10⁸ Knoten, mit Schranke ab einem Plan von 3.108 km ca. 10⁶. Danach zufällige Suche für Varianten und kürzere 3er-Pläne.
- [ ] **Offen:** Zeitwünsche aus den Bemerkungen, Routenplaner statt Luftlinie. *(Erledigt: Einzelbegegnungen unter der Woche bis 60 km; Druck als Übersicht für die Vereine, 14.10.2026.)*
- [ ] **Später, erst auf Nachfrage – einstellbare Gewichte der Kompaktplanung** (Peter, 14.10.2026): Die Punkte stehen fest im Code (10 je Verstoß gegen die Meldungen, 15 je Mannschaft ohne 3er-/4er-Heimspieltag, 2 ganz ohne Heimspiel, 3 je Dreier, wenn ein reiner 4er-Plan möglich ist, 3 je fehlendem Spitzen- bzw. Abstiegsspieltag (+0,5 früh), km-Punkte 10 · km/Bezug, Einzel-km doppelt; `Kompaktgesamt`, `Kompaktpunkte`). Solange Peter der einzige Nutzer ist, reicht das. Für andere Staffelleiter wären einstellbare Gewichte wie im normalen Modus konsequent – umsetzen erst, wenn jemand danach fragt.

## 13. Ideen aus dem Meinl-Generator (Stand 26.10.2026)

Der **clickTT-Spielplangenerator** („Meinl-Generator“, Thorsten Meinl, Java, Version 1.10.1) ist in vielen Landesverbänden
verlinkt (u. a. BTTV, HTTV, BaTTV, TTVWH, DTTB). Untersucht wurde nur die Dokumentation (Foliensatz, Stand 12.06.2024) und
das Verhalten beim Ausführen; der Code nicht (keine Lizenz angegeben, Dekompilieren nur mit Erlaubnis des Autors). Ideen
werden übernommen, Code nicht.

**Qualitätsvergleich** (Peter, 26.10.2026; Meinl-Pläne mit `andigen bewerten` nach A · B · C eingestuft):

| Klasse | Meinl | AndiGenerator.NET |
|---|---|---|
| Verbandsoberliga (12 Mannschaften) | 4–6 harte Fehler, A 89–91, B 59, C ≈ 345 | – |
| Verbandsliga Rheinland Süd-West (lange gerechnet, Konfiguration HTTV) | 6 harte Fehler, A 32–41, B 37–39, C 183–189 | A 0, B 27, C 49 |
| Kreisoberliga (Einteilung Peters, B mit Abständen und Spielverteilung) | A 17–19, B 10–13, C 138–150 | A 0, B 0, C 126 (läuft) |

Meinl erkennt zwei Spiele einer Mannschaft zur selben Uhrzeit (gewünschte Auswärtskoppel) nicht als Fehler und kennt
parallele Spiele mit Nachbarmannschaften anderer Klassen nicht („Termine aus anderen Ligen ignorieren“).

**ToDos, nach Nutzen geordnet:**

- [ ] **M1 – Mindestspiele je Monat schnell eingeben:** In den Pflichtspieltagen ein Knopf „Für jeden Monat (bzw. jeden
  Zwei-Monats-Block) mindestens N Spiele“, der die Pflichtzeiträume anlegt. Bei Meinl „Minimalspiele“; in HTTV, DTTB und
  BaTTV eine schwere Verletzung („fehlende Pflichtspiele“). Unsere Pflichtspieltage können das schon, nur einzeln.
- [ ] **M2 – Prüfung der Meldungen gegen Mindestspiele:** Vor dem Start warnen, wenn eine Mannschaft in einem
  Pflichtzeitraum weniger nutzbare Heim- und Auswärtstermine gemeldet hat, als Spiele verlangt sind (Meinl warnt beim
  Laden). Passt zum Datencheck aus Abschnitt 10, Punkt 3.
- [ ] **M3 – Verbandsprofile:** Beim Einrichten der Staffel den Landesverband wählen; das setzt Voreinstellungen
  (Mindestspiele je Monat, Wochenende für die 60-km-Regel, Regeln für Koppeltermine, Hallenkapazität, Stufeneinteilung).
  Werte der Verbände bei Thorsten Meinl bzw. den Verbänden erfragen. Wichtig für Tests in anderen Verbänden.
- [ ] **M4 – Mindestabstand Hin-/Rückspiel in Tagen:** Kriterium „Hin- und Rückspiel zu eng beisammen“ (Meinl: weniger als
  90 Tage). Unser „Abstand H/A“ misst die Reihenfolge der Gegner, keine feste Tageszahl.
- [ ] **M5 – Einstellbarer Mindestabstand zwischen zwei Spielen:** Meinl: „dicht gedrängte Spiele“ unter N Tagen
  (Standard 5) oder kein Wochenende dazwischen. Unser 3-Tage-Abstand ist fest.
- [ ] **M6 – Höchstlänge einer Spielpause in Tagen** (Meinl: Standard 14 Tage) als Ergänzung zur Spielverteilung, die
  relativ zu den gemeldeten Terminen misst (Ferien zählen dort zu Recht nicht als Pause).
- [ ] **M7 – Grenze für Heim-/Auswärtsserien einstellbar:** z. B. „HAAH“ noch erlaubt, „HAAAH“ ein Verstoß (Meinl
  unterscheidet leicht und schwer). Bei uns nur Kosten bzw. Serien ab drei im Diagramm.
- [ ] **M8 – Samstag + Sonntag als eigenes Kriterium** („unerwünschte Doppelspieltage“, TTVWH); heute nur über den
  3-Tage-Abstand.
- [ ] **M9 – Koppeltermine ganz verbieten**, auch wenn sie gewünscht sind (statt nur Gewicht „aus“).
- [ ] **M10 – Mindestpause zwischen zwei Spielen am selben Tag** einstellbar (Heim- und Auswärtsspiel bzw. Auswärtskoppel);
  unterschreitet sie, ist es ein harter Fehler.
- [ ] **M11 – Rundenbeginn und -ende vorübergehend verschieben**, um kleine Ligen kompakter zu planen (bei Meinl nur für
  den Lauf, die Daten aus click-TT bleiben unverändert). Bei uns bisher nur für die Viertelrunden der Doppelrunde.

**Nicht übernommen:** Online-Version, „hohe Optimierung“ (bei uns Automodus mit HiGHS), automatischer Neustart für
Nachtläufe (Inseln beginnen ohnehin neu), Gerechtigkeitsstrafe (bei uns quadratische Kosten je Mannschaft).

## 14. Einfacher Modus: Schnellplaner (Stand 28.10.2026)

Vorgabe Peter: Der Expertenmodus bleibt (Kompaktspieltage, Kostenoptimierung, Automodus). Neu kommt der einfache Modus für
normale Klassenleiter: sofort mit HiGHS an A, dann an optimalem B, keine Ausflüge zu B-Varianten. Danach sucht er an der
**Grenze des Machbaren** und lässt den Klassenleiter sie ausloten. Erst der Algorithmus (Engine `Einfach/`, Kommandozeile
`andigen einfach`), dann die Oberfläche.

**Leitgedanken (Peter, 28.10.2026)**
- Nicht „der beste Plan“, sondern der beste für die gewählten Kriterien. An der Grenze führt jede Verbesserung eines
  Kriteriums zur Verschlechterung eines anderen; dort muss der Klassenleiter einschätzen, was ihm wichtiger ist.
- Bild der **Wippe**: Drücke ich ein Kriterium und keines geht hoch, war ich noch nicht an der Grenze. Der Algorithmus soll
  immer an der Grenze suchen und es dem Planer ermöglichen, sie verständlich auszuloten.
- Bewertet wird nach **Gruppen**, nicht nach A, B, C. Mehr feste Stufen (A–E) wären hinderlich (unten bleibt keine Freiheit,
  jede Stufe kostet einen HiGHS-Schritt, zu starr für Abwägungen) – stattdessen zwei feste Stufen, ein wählbarer Fokus und
  eine gewichtete Güte.
- Auffälligkeit zählt: Mehrfach hintereinander zu Hause fällt mehr auf als eine etwas schlechtere Verteilung.
- Präzisiert (Peter, 28.10.2026): Es geht primär um das **schnelle Finden eines sehr guten Plans**. Der Anwender sieht, welche
  Kriterien optimal und bewiesen sind; zwischen den übrigen liegt irgendwo das Optimum. Er kann den einfachen Modus **allein
  durchlaufen lassen** (Ergebnis: ein ausgewogenes Optimum) oder **mitbestimmen**: Dann bekommt er in mehreren **Stufen**
  Vorschläge angezeigt (wie im Kompaktmodus, aber unterschiedliche Zwischenstände), wählt einen Plan und einen **Hebel**
  („Heim/Auswärts-Wechsel verbessern“, „Spieltage nicht so weit auseinanderfächern“) oder beendet die Planung. Je Stufe
  werden die Pläne ähnlicher. Die Vorschläge müssen sich wesentlich unterscheiden, und man muss schnell sehen, wodurch.
  Die Grenze als Fläche/3D-Objekt ist verworfen (schwer verständlich, zu wenige Punkte).

**Maßstab (`Massstab`, `Planguete`)** – der Reihe nach: Pflicht (harte Fehler, Summe A), **Wünsche der Vereine**
(Heim-/Auswärtskoppel, Sperr-, Ausweichtermine – nie geopfert), dann der **Fokus** (eine Gruppe, die der Klassenleiter
verbessern will, strikt), dann die **Güte**: Σ Gewicht × Gruppe. Eine Gruppe ist der Mittelwert ihrer Kriterien, jedes bezogen
auf seinen Wert im Grundplan (mindestens die Zahl der Mannschaften) – so beherrscht kein Kriterium seine Gruppe mit großen
Zahlen. Gruppen und Startgewichte nach Auffälligkeit: Heim/Auswärts (Ungleich, Wechsel, Abstand H/A) 3, Abstände
(3 Tage, 2 je Woche) 2, Spielverteilung 1, Spieltage 1, 60-km-Regel 1, Setzliste 1, gleiche Heimtermine 1. Der Wechsel H/A
zählt steigend (zwei in Folge 1, drei 3, vier 6; seit 29.10.2026 – vorher gab es dafür die inzwischen entfernte H/A-Bilanz).

**Steuerung (`Schnellsteuerung`)** – auch während der Rechnung: `Fokus(gruppe)` („Verbessern“ stark) und `Gewicht(gruppe, w)`
(„Verbessern“ leicht). Der Schnellplaner liest den Maßstab vor jeder Runde; die C-Reihenfolge der Kandidaten folgt den
Gewichten, die Teilneuplanung rechnet mit Gewichten je C-Kriterium (`Neuplanungseinstellungen.CGewicht`) wie die Güte.

**Beweisstand (`Kriteriumsstatus`, `Beweisstand`)** – je Kriterium des besten Plans: *optimal* (kein Verstoß), *bewiesen*
(Pflicht bzw. Wünsche: HiGHS hat die Summe der Stufe bewiesen und der Plan erreicht sie), *allein bewiesen* (das Kriterium
allein kann nicht tiefer, aus der Schranke je Kriterium bzw. den Proben), sonst *offen* – nur dort gibt es Hebel.

**Vorschläge (`Vorschlagsauswahl`, `Vorschlag`, `Unterschied`)** – höchstens vier: die **Empfehlung** (der beste nach dem
Maßstab; mit Hebel der beste für den Hebel), mit Hebel auch der **ausgewogene**, je offener Gruppe der Plan, der sie am besten
erfüllt, und die **bisherige Wahl** zum Vergleich – aber nur gute Pläne (ausgewogen höchstens doppelt so schlecht wie der
beste) und nur, wenn er von allen schon gewählten mindestens die Schwelle entfernt ist (Σ Gewicht × |Gruppenunterschied|, Einheit der Güte; Stufe 1: 0,4, jede Stufe halb so viel). Jeder Vorschlag nennt bis zu
vier Kriterien, in denen er sich deutlich (≥ 1 und ≥ 10 %) von der Empfehlung unterscheidet – erst was besser wird, dann was
es kostet, je die wirksamsten zuerst („Wechsel Heim/Auswärts 14 → 9“); benannt ist er nach den Gruppen, in denen er am meisten
gewinnt („Besser bei Abstände“). Bleibt nur die Empfehlung: Die Alternativen unterscheiden sich kaum.

**Stufen und Hebel (`Schnellsteuerung.Waehlen(plan, hebel)`)** – ohne Wahl rechnet der einfache Modus allein weiter
(Stufe 1, ausgewogen). Eine Wahl beginnt die nächste Stufe: Alle Kandidaten beginnen beim gewählten Plan; jedes Kriterium der
Gruppen darf höchstens um die **Toleranz** schlechter werden (Stufe 2: 30 %, jede weitere halb so viel, mindestens ein
Verstoß; was im gewählten Plan besser ist als in der bisherigen Empfehlung, gar nicht – sonst führte das Verfeinern in R3 zur
alten Empfehlung zurück – als Obergrenzen im Automodus, `Inseloptimierer.Festlegen`, also echt bewertet); die Grenze der Stufe beginnt mit
dem gewählten Plan und den bekannten Plänen in dieser Nähe. Mit Hebel ist dessen Gruppe der Fokus (strikt), ohne Hebel wird
ausgewogen verfeinert. Jede Gruppe hat einen Hebel, auch die Spieltage.

**Grenze (`Paretofront`)** – alle Pläne mit bester Pflicht und besten Wünschen, die in keiner Gruppe von einem anderen
übertroffen werden, ohne in einer anderen schlechter zu sein (höchstens 60). `Senken(aktuell, gruppe)` liefert die Wippe: der
Plan an der Grenze mit dieser Gruppe niedriger und dem kleinsten gewichteten Anstieg der übrigen, mit der Änderung je Gruppe;
`null` = an der Grenze ist dafür nichts bekannt.

**Ablauf (`Schnellplaner`)**
1. *Pflicht und Wünsche:* Inseln sofort (Automodus, Grundeinteilung: B nur die Wünsche), gleichzeitig `Ligaschranke.Schnell`:
   Kette A1 → Summe A → Summe B (Kriterien einzeln und B-Varianten intern als Startpläne – ohne sie fand HiGHS in R21 B 10–18
   statt 8), ohne „A und B zusammen“ und ohne Stufe C.
2. *Glätten:* Die Grundeinteilung glättet 45 s mit allen Kernen; ihr Plan ist der Bezug der Gruppen. Danach sind Pflicht und
   Wünsche je Kriterium festgelegt (`Inseloptimierer.Festlegen`, Obergrenzen der Teilneuplanung).
3. *Rennen an der Grenze:* Kandidaten sind die Grundeinteilung und je Gruppe mit Verstößen eine **Richtung** (die Gruppe mit
   dreifachem Gewicht in der Güte – sie neigt nur, damit ihre Pläne als Vorschläge taugen; strikt, die Kriterien in B, rechnete
   sie Pläne mit sechsfacher Güte). Wählt der Klassenleiter einen Hebel, kommt ein **strikter** Kandidat dazu (die Gruppe im
   Fokus, ihre Kriterien in B, sonst – Spieltage – dreifaches Gewicht vorn in C). Je Kandidat Inseln (1 Kern) und Teilneuplanung (1 Kern). Jeder
   beginnt eine Runde beim besten Plan der Grenze **für seine Richtung** (so nutzt jeder, was die anderen fanden – vorher ging
   in R21 ein besserer Plan eines ausgeschiedenen Kandidaten verloren). Je Kandidat 30 s in seiner ersten Runde der Stufe, dann doppelt, höchstens 4 min; in jeder Stufe rechnet erst jeder einmal. Reichen
   die Kerne nicht für alle, bekommen die mit den meisten Erfolgen je Sekunde die Zeit (Pläne an der Grenze, ein neuer bester
   doppelt, ältere zählen je Runde 0,7-mal; jeder fünfte Platz zufällig; der Fokus immer) – keiner scheidet für immer aus
   (vorher Successive Halving). Der „beste Plan“ ist der beste der Grenze für den Maßstab.

**Verworfen:** Proben mit HiGHS über die ganze Saison („wie weit lässt sich ein C-Kriterium bei festem A und B allein
senken?“, `Kriteriumsprobe`, noch abrufbar mit `andigen einfach --probe N`) – in 15 s je Kriterium fand HiGHS in R3 nirgends
eine Verbesserung. Einzelne C-Kriterien als Kandidaten (statt Gruppen) – zu viele, und sie entsprechen nicht dem, was der
Klassenleiter steuert.

**Messung (Container mit 2 logischen Prozessoren, also 1 Kern für den Schnellplaner, 10 min; Vergleich: Automodus mit HiGHS
5 min, 2 Threads; Maßstab vor der Umstellung auf Gewichte und Bezug):**

| Staffel | Automodus | Einfacher Modus | A und B fertig |
|---|---|---|---|
| R3 Damen-BOL | 0·2 · 0 · Güte 3,06 | 0·2 · 0 · **Güte 2,35** | nach 3 s |
| R21 Verbandsoberliga | 0·1 · 8 · Güte 7,92 | 0·1 · 8 · Güte 8,09 | nach 108 s (Wünsche 8 = Optimum) |

**Messung mit Maßstab (Gewichte 3/2/1, Bezug Grundplan, steigende Bilanz; gleicher Container, 10 min):**

| Lauf | Güte nach A/B | Güte bester Plan | Pläne an der Grenze | Wippe (Beispiel) |
|---|---|---|---|---|
| R3, ohne Fokus | 21,81 | **3,00** (Bilanz 151 → 3, Wechsel 56 → 14) | 4 (Güte 3,0 … 19,4) | Abstände senken (−0,13) hebt Heim/Auswärts um +5,38 |
| R21, ohne Fokus | 8,40 | **5,83** | 5 (Güte 5,83 … 6,37) | Heim/Auswärts −0,03 kostet Abstände +0,08 |
| R21, Fokus Heim/Auswärts ab 300 s | 7,19 | 5,84 (Heim/Auswärts 0,89 = kleinster Wert der Grenze) | 5 | – |

Befunde: In R3 ist die Grenze weit (echte Zielkonflikte), in R21 eng – die Koppelwünsche legen fast alles fest. Ein
Fokus-Kandidat fand in R21 einen Plan mit besserer Güte (5,42) als die Grundeinteilung; das Halbieren nach wenigen Runden
ist also verrauscht. Die Grenze entsteht nur nebenbei (4–5 Punkte) – für eine Darstellung als Fläche muss sie gezielt
abgetastet werden (siehe Offen).

**Messung mitbestimmen (gleicher Container, 1 Kern, 10 min):**

| Lauf | Güte nach A/B | Güte am Ende | Beobachtung |
|---|---|---|---|
| R3 allein | 16,0 | **2,91** | Vorschläge: Empfehlung und „Besser bei Abstände“ (3,43: Drei Tage 5 → 4, dafür Wechsel H/A 12 → 19) |
| R3 mitbestimmt: 250 s Empfehlung ohne Hebel, 420 s Hebel Heim/Auswärts | 16,9 | 3,65 | Hebel: Heim/Auswärts 0,42 → 0,37 (Bilanz 3 → 2, Wechsel 12 → 10), Abstände 0,58 → 0,60; Güte 3,74 → 3,65 |
| R21 allein | 9,25 | 6,10 | Pflicht und Wünsche bewiesen (Wünsche 8); Grenze eng – ein Vorschlag „Besser bei Heim/Auswärts“ (6,50) |

Auf einem Kern teilen sich fünf Kandidaten die Zeit; vorher (Successive Halving) rechnete fast nur die Grundeinteilung (R21
5,83). Mit vielen Kernen rechnen alle gleichzeitig – dort ist die Verteilung nach Erfolg gleichgültig. Noch auf Peters Rechner
zu messen.

**Reihenmessung (`andigen einfachreihe`, `einfachreihe.cmd`)** – Vorgabe Peter (28.10.2026): Ein Klassenleiter lässt eine
Planung höchstens etwa 5 Minuten laufen, oft auf einem Rechner mit 4 Kernen (im Original hat Peter an der Verbandsoberliga
zwei Stunden gearbeitet). Je Klasse ein eigener Prozess `andigen einfach` mit Zwischenständen, auf Wunsch (`--vergleich`) der
Automodus mit HiGHS wie in der Oberfläche gleich lang; alle Pläne werden danach gleich bewertet (Pflicht, Wünsche, Güte nach
dem Standard-Maßstab je Mannschaft) und landen in `einfachreihe.csv` im Zielordner (Standard: Unterordner `einfachreihe`
neben den Eingaben – bei `Referenz/eingabe` also privat). Standard seit der ersten Reihe: **120 s mit allen Kernen**,
Zwischenstand nach 60 s (Peter: „Eine bis zwei Minuten müssen ausreichen“).

**Erste Reihe (Peters Rechner, 28 Klassen aus `Referenz/eingabe`, je 300 s auf 4 Kernen):** einfacher Modus gegen Automodus
23 besser, 4 schlechter, 1 gleich; Pflicht und Wünsche nie schlechter, die Wünsche in 4 Klassen besser – Verbandsoberliga
8 (nach 39 s) gegen 46, R14 2 gegen 3, R26 5 gegen 6, Bezirksliga Süd 0 gegen 1. Güte bei gleichen Wünschen im Median 11 %
besser (R20 15,3 gegen 23,9; R05 4,9 gegen 8,4; R3 5,3 gegen 8,2). Nach 120 s schon in 18 Klassen besser als der Automodus
nach 300 s; nach 60 s noch grob. Pflicht und Wünsche meist nach 1–11 s fertig, die 4. Kreisklassen nach 69 s. Schwächer in
R15, R06 (R13, R17 knapp) – jeweils in der Gruppe Heim/Auswärts (R15 2,77 gegen 1,75). Peters Deutung: Viele Wünsche sind nur
auf Kosten des Heim/Auswärts-Wechsels erfüllbar; steht er nicht in B, hat er keinen Vorrang. Versuch: Beim Glätten die
Bilanz ans Ende von B (`Schnellplaner.Glaetteinteilung`, `--bilanz-in-b`; die Wünsche sind dann schon je Kriterium
festgelegt). **Ergebnis (Container, 1 Kern, 120 s, R06, R13, R14, R15, R17, R21, R3): in allen 7 Klassen schlechter**
(R15 15,0 gegen 11,8; R06 17,2 gegen 13,0; R13 5,4 gegen 3,3) – und auch die Gruppe Heim/Auswärts wurde nicht besser
(R15 3,09 gegen 2,75): Die Bilanz ist für Wechsel und Abstand H/A ein schwacher Stellvertreter, mit Vorrang verdrängt sie
Abstände und Spielverteilung. (Die Bilanz ist inzwischen ganz entfernt, siehe unten.) In 6 Klassen änderte sich zwischen 180 und 300 s nichts mehr
(lokales Optimum).

**Versuch Fenster mit 2 Spielen (`--bilanz-spiele 2`, Peters Rechner, 120 s, alle Kerne):** Wechsel H/A kaum anders (R15
30 → 29, R17 34 → 38, R21 77 → 83), Abstand H/A und Spielverteilung besser, Güte etwas schlechter; R06 nicht vergleichbar
(erster Lauf langsam angelaufen). Standard bleibt das Fenster mit 3 Spielen. Befund dazu: Die Bilanz ist ein schwacher
Stellvertreter für den Wechsel – H H A A H H ist ohne Verstoß; der Automodus bringt die Bilanz in 2 min auf 0, ohne dass der
Wechsel verlässlich besser wird.

**Versuch CP-SAT (28.10.2026, wieder entfernt):** CP-SAT aus Google OR-Tools (Apache-2.0, NuGet `Google.OrTools`) über
dieselbe Schnittstelle `ISchrankenloeser` wie HiGHS, nur in der Kommandozeile: dasselbe Modell 1:1 (gebrochene Faktoren ×1000),
Startplan als Hinweis, 4 Arbeiter je Lauf. Stolperstein: OR-Tools bringt unter Windows ein eigenes, älteres `highs.dll` mit,
das unseres im selben Ordner überschrieb („Prozedureinsprungpunkt nicht gefunden“) – eigener Ordner nötig. Ergebnis auf
Peters Rechner (5 Klassen, 120 s, alle Kerne, je zwei Läufe), Güte nach 120 s:

| Klasse | HiGHS | CP-SAT | CP-SAT, ganzer Plan je Schritt (20 s) |
|---|---|---|---|
| R11 | 19,5 / 19,4 | 20,9 / 21,4 | 21,2 |
| R15 | 12,1 / 9,4 | 10,1 / 9,7 | 15,8 |
| R17 | 10,6 / 11,6 | 11,9 / 9,3 | 12,1 |
| R21 Verbandsoberliga | 26,1 / 27,4 | 26,6 / 24,8 | 25,3 |
| R3 | 7,4 / 6,4 | 7,9 / 6,4 | 8,3 |

Im Mittel gleichauf (Summe 74,9 gegen 74,4; zwei Läufe desselben Lösers streuen um bis zu 2,6), der ganze Plan je Schritt
schlechter. CP-SAT hatte Pflicht und Wünsche in R15, R17 und R21 schneller (R21 70 s gegen 80–96 s), in R3 langsamer. Den
Wechsel H/A kennt die Teilneuplanung bei beiden Lösern genau (`Ligaschranke.WechselHeimAuswaerts`, Zustandskette je
Spieltag). **Entscheidung Peter:** CP-SAT raus (90 MB native Bibliotheken je Plattform, zweiter Löser, kein Gewinn). Wert des
Vergleichs: Zwei grundverschiedene Löser landen im selben Bereich – der einfache Modus ist in 2 Minuten nahe an dem, was mit
diesem Modell erreichbar ist.

**CP-SAT erneut (22.12.2026, Entscheidung Peter: Versuch auf dem Branch):** In der Verbandsoberliga (Profil DTTB) blieb der normale
Modus mit HiGHS bei 18 bis 20 offenen Wünschen stehen. CP-SAT kam mit demselben Modell auf 3 (Schranke 2, 400 s, zwei Kerne),
im Programm auf 5 nach 108 s. Beim Wechsel im Fenster ist er dagegen kaum besser als die eigene Suche. Er löst deshalb nur die
Stufen A und B (`ISchrankenloeser.Faeden` > 1: gleich die Summen, ohne Einzelkriterien, Varianten und Stufe C). Arbeitsspeicher wie
HiGHS (245 gegen 265 MB). `highs.dll` unter Windows: nur das von OR-Tools bleibt (`Directory.Build.targets`). **Offen vor einem
Release:** eigener Bau nur mit CP-SAT – das fertige Paket enthält Cbc und Clp unter EPL-2.0 (nicht GPL-verträglich, gegen E11).

**Bilanz raus, Wechsel steigend? (29.10.2026)** – Befund: Die Heim/Auswärts-Bilanz bringt keinen eigenen Nutzen (kein
Stellvertreter für den Wechsel, in B schädlich, ihr Zweck – etwas für HiGHS Leichtes – entfällt, weil die Teilneuplanung den
Wechsel genau kennt; lange Serien zählt schon der Wechsel, den Ausgleich Ungleich H/A). Vorschlag (Peter: „ja, perfekt“):
Wechsel H/A zählt steigend – Heim–Heim 1, drei in Folge 3, vier 6 –, nur in der Anzahl (Automodus, einfacher Modus), die
Kosten des Originals bleiben (dort zählt die Folge schon mit Länge hoch 4). Nebenbefund: Bei gerader Mannschaftszahl hat ein
Plan „jeder gegen jeden“ mindestens N − 2 Brüche (Heim–Heim bzw. Auswärts–Auswärts) je Runde – einzelne Doppel sind
unvermeidbar, Serien ab 3 nicht. Versuch zuerst als Schalter (`Versuchsschalter.WechselSteigend`, `OhneBilanz`;
`--wechsel-steigend --ohne-bilanz`; HiGHS zählt den Wechsel weiter einfach, die echte Bewertung steigend), gemessen mit
`serientest.cmd` (6 Klassen, 120 s; die Reihe zählt je Plan Doppel, Serien ab 3 und die längste Serie). Hält es, wird die
Bilanz ganz entfernt (auch aus dem Automodus).

**Ergebnis (Peters Rechner, 120 s, alle Kerne):** steigend ohne Bilanz in allen 6 Klassen besser, Pflicht und Wünsche gleich –
Güte ohne Bilanz R06 13,4 → 11,4; R11 18,9 → 13,6; R15 13,7 → 8,1; R17 12,8 → 10,0; R21 20,8 → 20,0; R3 7,6 → 4,9 (Summe
87,2 → 68,0, −22 %); Wechsel H/A (einfach gezählt) 292 → 237, Serien ab 3 42 → 34, Abstand H/A 336 → 271. Nicht getrennt
gemessen, wie viel davon das Weglassen der Bilanz bringt. **Umgesetzt (29.10.2026):** Bilanz entfernt (Kriterium, Zählung,
HiGHS-Modell, Fenster; gespeicherte Einteilungen, die sie nennen, werden überlesen – `Stufeneinteilung.Entfernt`); der
Wechsel H/A zählt steigend über den Zuschlag `Zusatzverstoesse.Wechselzuschlag` (Automodus, einfacher Modus,
Qualitätsansicht; Kostentabelle und Kosten wie im Original; HiGHS zählt in der Teilneuplanung weiter jedes Doppel einmal).

**Für später vorgemerkt – Oberfläche (Peter):** Leiste „bewiesen“ (Häkchen), darunter die Vorschläge als Karten mit ihren
Unterschieden in Worten und kleinen Balken je offener Gruppe; je Karte die Hebel der offenen Gruppen. Wahl „allein rechnen“
oder „mitbestimmen“. Die Wippe ist der Hebel: Herunterdrücken einer Gruppe hebt andere (Rückmeldung als neue Karte, auch aus
`Paretofront.Senken`). Dazu die Diagramme schnell einblendbar (Heim/Auswärts → Wechsel,
Abstände und Spielverteilung → Spielverteilung, Spieltage → Spieltage). Ergebnisseite nach dem Mockup mit allen Diagrammen;
die Verlaufsgrafik zeigt Pflicht, Wünsche und Güte statt fester Stufen.

**Umgesetzt (29.10.2026) – normaler Modus in der Oberfläche (Entwurf „Einfacher Modus“, Seiten 1, 2D und 3):** Der
einfache Modus heißt in der Oberfläche **normaler Modus**; `Programmeinstellungen.Expertenmodus` („modus=experte|normal“)
hält die Wahl über den Neustart. `Normalplanung` (Application) startet den `Schnellplaner` mit HiGHS im Hintergrund und hält
den besten Plan als gemerkten Plan „Bester Plan (normaler Modus)“ – ersetzt nur durch einen besseren (`Planguete.IstBesserAls`).
`Planprobleme` macht aus einer Bewertung Sätze je Kriterium mit den am stärksten betroffenen Mannschaften (Muss, Soll,
Feinschliff). `NormalmodusViewModel` (Presentation) fragt den neuesten `Schnellstand` jede Sekunde ab; `Schnellstand` und
`Schnellergebnis` tragen dafür die bewiesenen Schranken A und B. Die Balken (`Grenzbalken`, UI) zeigen den bewiesenen Teil
schraffiert, den offenen farbig und den gespeicherten Plan eines früheren Laufs als Strich – keine Verlaufskurven. Planung
endet mit „Fertig“ oder nach 180 s ohne Verbesserung. Die Einrichtung übernimmt der normale Modus mit den Vorschlägen; „Einrichtung
prüfen“ zeigt die Seite des Expertenmodus. Noch offen: Kompaktspieltage im normalen Modus, Mitbestimmen (Vorschläge und Hebel)
in der Oberfläche. Die N−2-Grenze für Wechsel H/A wird nicht als bewiesen gezeigt (gilt mit freien Terminen nicht sicher).

**Umgesetzt (30.10.2026) – Wichtigkeit je Kriterium und Reiter während der Planung:** `Massstab.Faktoren` (je
Kostenkriterium, 1 = normal) multiplizieren das Kriteriumsgewicht und den Gruppenwert; `Schnellsteuerung.Wichtigkeit`
setzt sie während der Suche (CLI: `--faktor K=F,…`). Der normale Modus bildet ↓ / ◎ / = auf 0,15 / 6 / 1 ab; der Faktor
gilt auch beim Vergleich des besten Plans (`Massstab.IstBesser`, `Normalplanung.Uebernehmen`) und blendet Kriterien
unter 0,5 aus den Problemlisten aus. Eine Messung (R15 Bezirksliga Süd, 80 s, 2 Kerne, Wechsel H/A 0,1 / 1 / 8: 42 / 58 / 41
Verstöße) zeigte keinen eindeutigen Effekt – die kurze Rechenzeit und die Zufallsschwankung überdecken ihn; Wirkung mit
mehr Rechenzeit prüfen, ggf. die Faktoren stärker wählen. Reiter Übersicht | Terminplan | Diagramme auch auf der Planungsseite
(speichert den besten Plan bei Verbesserung und lädt die Ansichten neu).

**Umgesetzt (10.11.2026) – normaler Modus neu, geführt mit dem Automodus (Peter):** Der normale Modus nutzt nicht mehr
`Normalplanung`/`Schnellplaner`, sondern den Automodus des Hauptfensters (`HauptfensterViewModel.NormalStarten`/`NormalBeenden`,
ohne Rückfrage „Plan sichern“; `LaufenderStand`). Nach dem Öffnen übernimmt `EinrichtungViewModel.VorschlaegeUebernehmenAsync`
alle offenen Entscheidungen mit ihrem Vorschlag, und die Planung startet sofort (nur im normalen Modus, nicht bei
Kompaktspieltagen oder unter zwei Mannschaften); `EinrichtungNeuAnzeigen` zeigt die Einrichtung für „Einstellungen
durchgehen“ erneut (sonst die Spielplandaten). `NormalmodusViewModel` liest jede Sekunde den besten Plan und den
`Schrankenbericht`: Stufen (`Normalstufe`) mit Zeilen (`Normalkriterium`, bleiben dieselben, damit die Auswahl hält), Schritte
(`Normalschritt`), Rat in Sätzen. Bestmöglich wie in der Qualitätsansicht (Summe der Stufe ≤ bewiesene Schranke); Untergrenze je
Kriterium aus `Schrankenstufe.Schranke` (C nur bei bestmöglichem A und B). „Verbessern“ setzt eine Grenze je Kriterium
(`GrenzeSetzenAsync`): ⌈¼⌉ weniger als min(Anzahl, Ziel), nicht unter die Untergrenze, bei B nicht unter den Wert der Variante
mit Vorrang (`AlternativenHolen`). Der Stand vor der Entscheidung bleibt als Strich (`Vorher`). `Kriteriumserklaerung` erklärt
jedes Kriterium und ordnet ihm ein Diagramm zu. „Fertig“ behält den Plan als „Bester Plan (normaler Modus)“, wenn er in der
Rangfolge (harte + Überschreitungen der Ziele, A, B, Zahl C) besser ist; `PlanSichernAsync` fragt im normalen Modus nicht,
sondern ruft `LaufSichernAsync`. Entfernt: `Normalbalken`, `Normalgruppe`, `Kriterienwichtigkeit(en)`, `Gueteschritt`,
`Suchraumbild`, Verlauf und Wichtigkeit des alten normalen Modus. `Normalplanung`/`Schnellplaner` bleiben für `andigen einfach`.
UI-Tests, die den Expertenmodus prüfen, wechseln vor dem Öffnen dorthin (der normale Modus plante sonst sofort). Offen: ob
3–5 Minuten bei großen Klassen reichen (HiGHS-Linien brauchen dort länger), Messung mit Klassenleitern.

**Umgesetzt (12.11.2026) – Heimkoppel „unbedingt“ und „wenn möglich“ getrennt (Peter):** click-TT `coupleGame="hard"`/`"soft"`
wird beim Import `coupleprio` 2/1 (hohe/normale Priorität). Die Kostenart Heimkoppel des Originals bleibt unverändert (hart 1,
weich ¼ im Wert, Anzahl = Soll − Erreicht über beide; Kostentabelle bitgleich). Neu `Kostenkriterium.HeimkoppelWennMoeglich`
(am Ende der Aufzählung, `HatAnzahl`, Standard C nach den gleichen Heimterminen); `Kostenkriterium.Heimkoppel` zählt im
Automodus nur „unbedingt“. `KernPlan.KoppelZaehlen` rechnet je Mannschaft Soll und Erreicht je Art (gleiche Deckelung je
Runde wie das Original); `KoppelHart`/`KoppelWeich` je Mannschaft = max(0, Soll − Erreicht) der Art. `Zusatzverstoesse.Koppeln`
(`Koppelstand`) trägt das in die Bewertung (Qualitätsansicht, `Stufeneinteilung.Anzahlen`, Planprobleme, Teilneuplanung).
`StufenAnzahl` bei Heimkoppel nur hart; der Automodus führt „wenn möglich“ je Mannschaft hinter `StufenAnzahl` und steuert
es über das Gewicht von Heimkoppel (`Automodus.Art`, `Schluessel`, `Stelle`). HiGHS: `Heimkoppel(hart)` – Soll je Art, ein Paar
zählt für „unbedingt“, wenn einer der beiden Wunschtermine hart ist, für „wenn möglich“, wenn nicht beide (Lockerung je Art).
Einfacher Modus: eigene Gruppe „Heimkoppel wenn möglich“ im Feinschliff.

**Umgesetzt (15.11.2026) – normaler Modus mit Varianten zur Wahl (Peter):** Der Ablauf Pflicht → Wünsche → Feinschliff
entfällt („Es geht mehr darum festzustellen, wie gut eine Lösung ist“). Messungen mit `andigen szenarien` (R21, Regionalliga,
R16, R09, R12; Referenz/eingabe/szenarien) ergaben: HiGHS ist für Basis und „A + Kriterium“ in 5–70 s fertig; B nach A bringt
kaum etwas (nur Tausch zwischen parallelen Spielen und Sperrterminen); eine harte Grenze drückt B nach oben; eine **weiche
Grenze** (`Stufenwert.Weich`, nach B und vor C; `Automodus.WeicheGrenzenSetzen`) in Schritten von 5 % (`Herausforderung`,
Engine) senkt Wünsche aus C ohne Nachteil für A und B; einzelne Läufe streuen stark, parallele Läufe helfen schon für sich.
Umsetzung: `Variantensuche` (Application) – Phase 1 HiGHS parallel (Basis, je B-Kriterium „A + k“; „frei“ nach A, sonst Tausch),
Phase 2 bis zu 6 Läufe des Automodus mit Teilneuplanung und den Grenzen aus HiGHS (Basis, 1 Tausch, je Wunschkandidat
Wechsel/Ungleich/3-Tage/2-Woche ein Lauf „weniger“; 2-Woche entfällt, wenn gleich 3-Tage); `Weiterrechnen` für einen Lauf vom
gewählten Plan aus (weniger, Grenze weich/hart, verschieben, länger). Oberfläche nach der Klickattrappe (Peter: Tabelle statt
Karten; Knopftexte „Weniger Wechselverletzungen“ statt „herausfordern“, `Kriteriumserklaerung.Weniger`): Rechnen, Varianten,
Weiterarbeiten mit Ständen. Offen: Messung der Zeiten auf Peters Rechner im Programm; ob Grenzen und Einteilung eines
gewählten Stands mit der Staffel gespeichert werden sollen; Diagramme größer und zoombar (Peter: erst entscheiden, was links
steht).

**Offen:** Obergrenzen der Stufe auch im Modell der Teilneuplanung (heute nur im Automodus; das Modell zählt manche
Kriterien genähert, eine zu enge Zeile machte es unlösbar); Messung auf einem Rechner mit vielen Kernen; Feinabstimmung der Gewichte; steigende Zählung auch für lange Pausen
und lange Spieltage.

## Plan für die Woche ab 02.11.2026 (Peter, 31.10.2026)

Reihenfolge nach Abhängigkeit; Punkt 5 ändert die Richtung des normalen Modus und kommt vor 6.

1. **Geplante Runde oben zentral anzeigen** (normaler und Expertenmodus): „Gesamte Runde“, „Hinrunde“ oder „Rückrunde“
   (`Optionen.Rundenplanung`) in der Kopfzeile, damit man sieht, was geplant wird und was feststeht.
2. **Einheitlicher Umschalter Normal | Experte:** Heute sieht er in beiden Oberflächen völlig anders aus. Ein gemeinsames
   Steuerelement, an derselben Stelle, mit gleichem Aussehen.
3. **Feste Begegnungen (aus click-TT geladen) – gelten als gesetzt:**
   - Im Dialog, in dem die festen Begegnungen bearbeitet werden, eine Funktion „alle löschen“ für die **gesamte Runde**,
     die **Hinrunde** oder die **Rückrunde** (ein Klick statt einzeln).
   - In den **Diagrammen** (Spieltage, Wechsel H/A, Spielverteilung, …) sichtbar machen, welche Begegnungen fest sind und
     welche geplant werden (wenn möglich; z. B. abgetönt/Rahmen und Legende).
   - Dazu: das Diagramm Wechsel H/A erklärt, dass nur die geplante Runde zählt (siehe Punkt 4).
4. **Zählung Wechsel Heim/Auswärts korrigieren.** Befund (30.10.): Gezählt wird nur die geplante Runde; dazu die
   Eigenheit des Originals: Beginnt die geplante Runde mit einem Auswärtsspiel, zählt schon das erste Spiel als Bruch
   (Vorbelegung „Auswärts“), und der Übergang vom letzten festen zum ersten geplanten Spiel wird nicht verglichen.
   Ziele: (a) Vorbelegung und Rundenübergang richtig behandeln; (b) **nur zählen, was wirklich besser gehen kann** – in
   einer perfekten Runde kann nicht jede Mannschaft ein perfektes Schachbrett haben (bei ungerader Spielzahl je Runde
   oder gemeinsamen Hallen usw.); die Zählung soll den unvermeidbaren Anteil abziehen (z. B. Mindestbrüche je
   Mannschaft/Runde aus der Spielzahl und den festen Spielen); (c) das **HiGHS-Modell muss realistisch rechenbar
   bleiben** (heute ist der Wechsel dort genähert; die Änderung darf die Ausschnitte nicht schwerer machen). Vorher
   klären, ob die Abweichung vom Original gewollt ist (Automodus, Qualitätsansicht, Probleme im normalen Modus und die
   Kostenoptimierung sind betroffen; die Kostentabelle bleibt wie im Original).
5. **Normaler Modus neu ausrichten.** Der bisherige normale Modus (Dateien → Planung mit Balken/Suchraum → Ergebnis,
   `Schnellplaner`, Wichtigkeits-Symbole) war eine Fehlentwicklung. Der **einfache Modus** (Schnellplaner mit
   Gruppen, Fokus, Vorschlägen und Hebeln) wird **zurückgebaut**; der **normale Modus wird nur ein anderes Frontend für den
   Automodus** (`Optimierungsdienst`/Stufen A, B, C). Zu klären/umzusetzen: was von `Normalplanung`, `Planprobleme`,
   Kopf-/Seitenstruktur, Pause/Weiter/Neu starten, Reitern (Terminplan/Diagramme während der Planung) und dem Export
   erhalten bleibt (Frontend ja, Schnellplaner/Massstab-Faktoren/`andigen einfach` zurück); die **Animation „Suchraum“
   sagt nichts aus** und wird ersetzt durch eine Anzeige, die den Automodus wirklich abbildet (z. B. Stufen A/B/C mit
   Schranken, Verbesserungen je Stufe).
6. **Kriterien-Experimente im Automodus (Kernstück des normalen Modus).** Start mit der Standardaufteilung der Kriterien
   auf A, B, C. Hat die Optimierung einen guten Stand, probiert der Modus selbst: Lässt sich z. B. „2 Spiele pro Woche“
   nach B oder A verschieben und dann auf 0 oder deutlich senken? Beobachten, was mit den anderen Kriterien geschieht –
   **immer etwas warten, bis sich der Zustand eingependelt hat** – und daraus die **Abhängigkeiten zwischen den
   Kriterien** ableiten. Die Experimente laufen **parallel auf allen CPUs** (mehrere Zuordnungen gleichzeitig), damit
   die Aussagen schnell kommen. Der Anwender sieht Sätze wie „Spieltage lassen sich um 4 verbessern, dafür kommen 3
   Wechsel H/A dazu“ und **entscheidet**, ob er dafür Verletzungen anderer Kriterien in Kauf nimmt; die Wahl ändert die
   Einteilung und die Planung läuft von dort weiter. Offene Fragen vorab: Wartekriterium „eingependelt“ (z. B. keine
   Verbesserung in N Sekunden), wie viele Experimente gleichzeitig (Kerne), Umgang mit dem Plan beim Umbau der
   Einteilung (bester Plan bleibt erhalten und zählt nach der alten Einteilung weiter), Darstellung der Abhängigkeiten.

## Änderungsprotokoll
| Datum | Änderung |
|---|---|
| 27.09.2026 | Erstfassung nach vollständiger Code-Analyse; alle Entscheidungen offen bzw. vorgeschlagen |
| 27.09.2026 | E1 entschieden: Desktop in Release 1, Architektur tablettauglich |
| 27.09.2026 | E2 entschieden: Avalonia 12; TreeDataGrid ausgeschlossen (kommerzielle Lizenz) |
| 27.09.2026 | E3 entschieden: AXAML-Views + C#-ViewModels, kompilierte Bindings |
| 27.09.2026 | E4 entschieden: .NET 10 LTS, ReadyToRun self-contained, AOT-kompatibel |
| 27.09.2026 | E5 entschieden: Schichtenarchitektur wie vorgeschlagen |
| 27.09.2026 | E6 entschieden: skalierendes Inselmodell, Kerne−1, optionaler Seed |
| 27.09.2026 | E7 entschieden: datenorientiertes Engine-Modell, exakte Kostenparität |
| 27.09.2026 | E8 entschieden: Originalformate lesen + schreiben, Optionen iso-8859-15, CSV Windows-1252 |
| 27.09.2026 | E9 entschieden: nach Klassen; Limits aufgehoben; rpCorona bleibt |
| 27.09.2026 | E10 entschieden: PDF-Export + Tabellenexport (CSV/xlsx) |
| 27.09.2026 | E11 entschieden: öffentlich unter GPL v3, Kontakt zum Autor besteht |
| 27.09.2026 | E12 entschieden: GitHub Releases + Velopack; Signierung vor Freigabe entscheiden |
| 27.09.2026 | E13 entschieden: deutsche Fach-Bezeichner, .resx (nur Deutsch), Dev-Tools nur in Benchmarks/CLI |
| 27.09.2026 | Fragen 9, 10, 13 beantwortet; Abschnitt 8 auf nächste Schritte aktualisiert |
| 27.09.2026 | Testdaten analysiert (TESTDATEN.md); Frage 12 teilweise beantwortet; Befund #30 ergänzt |
| 27.09.2026 | E7 angepasst: Parität gegen Original-Exe – Anzahlen exakt, Kosten gleich nach Anzeige-Formatierung |
| 27.09.2026 | Referenzwerte R1–R3 abgelesen (Referenz/); Befund #31 (Druckerwechsel) ergänzt |
| 27.09.2026 | 25 Referenzfälle vollständig; Frage 12 beantwortet (click-TT akzeptiert Delphi-CSV); Befund #32 (Namen trimmen) |
| 27.09.2026 | Version 26.7.1.0 als Referenz (Abschnitt 1.5, nur Stabilitätskorrekturen); N4 präzisiert (keine Technik mit deutlich schlechterer Grundleistung) |
| 27.09.2026 | E14 vorgemerkt: automatische Gewichtungsanpassung (Ziel: weniger Verstöße), Architektur-Vorkehrungen festgelegt |
| 27.09.2026 | E14: Rangfolge „besserer Plan“ nach Peter festgelegt (A: Muss, B: Sperr-/Ausweichtermine, C: Rest) |
| 27.09.2026 | E14/A5: letzter Pflichtspieltag; Regel für ungerade Mannschaftszahl (spielfreie Mannschaft am vorletzten Spieltag); Befund #33 |
| 27.09.2026 | E14 entschieden: vollautomatische Sonderfunktion nach Herstellung der Originalfunktion (Phase 10) |
| 27.09.2026 | Abnahme Phase 3/10 präzisiert: Performance (kurze Läufe) und Optimierungsqualität (bis zur Konvergenz, komplexitätsabhängig) getrennt |
| 27.09.2026 | Phase 2: Optimierungsschritte (Füllen, Neu-Würfeln, Raster) im Referenzmodell, 273/273 Tests |
| 27.09.2026 | Phase 2 begonnen: Referenzmodell der Kostenrechnung, Parität 25/25 Referenzfälle, 266/266 Tests |
| 27.09.2026 | Phase 1 abgeschlossen: typisiertes Fachmodell (Stammdaten) und Abbildung Datenbaum ↔ Fachmodell, 73 Round-Trips inhaltsgleich, 241/241 Tests |
| 27.09.2026 | StyleCop- und Sonar-Analyzer eingeführt, 0 Warnungen, 212/212 Tests |
| 27.09.2026 | Phase 1: Spiellokale im CSV-Export, 17/17 byte-gleich, 212/212 Tests |
| 27.09.2026 | Phase 1: gemerkte Pläne und Staffelordner (gegen Originaldatei geprüft), Befund #35, 182/182 Tests |
| 27.09.2026 | Phase 1: Optionsdatei (`AndiGenerator.options`) lesen/schreiben, 26/26 byte-gleich, 163/163 Tests |
| 27.09.2026 | Phase 1: `.modifications` (Datenbaum, Merge/Diff, Lesen/Schreiben) fertig, 149/149 Tests |
| 27.09.2026 | Phase 1 begonnen: Solution-Gerüst, click-TT-Import, CSV-Export (Build per `bauen.cmd` auf Windows); XSD nicht verfügbar; Performance M1/M2 gemessen |
| 28.09.2026 | E15 entschieden: Andock-Layout (Dock.Avalonia), mehrere Ansichten gleichzeitig, Planquelle je Ansicht |
| 28.09.2026 | Kommandozeile `andigen bewerten` (fremde Pläne mit dem Kostenmodell des Originals vergleichen) und `--rundenplanung`; Abschnitt 10: Ideen aus der TT-Spielplan Engine, CP-SAT als zu prüfendes Verfahren |
| 28.09.2026 | Phase 4 abgeschlossen (Öffnen-Ablauf, Einstellungen, Startplan, eigener Datenordner), Phase 5 begonnen (Kosten/Qualität), Benchmark Verbandsoberliga 91 Mio, 675/675 Tests |
| 28.09.2026 | Phase 5 abgeschlossen: Terminwünsche, Nachbarmannschaften, Terminplan, Diagramme; 688/688 Tests |
| 29.09.2026 | Phase 7 begonnen: Druckauswahl und PDF-Ausdruck (Text- und Tabellenabschnitte, Seitenumbruch zwischen Zeilen, Tabellenkopf je Seite), Tippfehler des Originals in Überschriften korrigiert („letzter“, „Nachbarmannschaften“) |
| 29.09.2026 | Phase 7b: Terminwunschraster und Diagramme im Ausdruck, gemeinsame Zeichenroutine für Bildschirm und PDF |
| 29.09.2026 | Dialog „Über“ (Original Andreas Hofmann, Portierung Peter Buchmann, GPL-3.0 §5d), Doku/ENTSTEHUNG.md, Urheberangaben in LIZENZ.md und Directory.Build.props |
| 29.09.2026 | E16: Programmname AndiGenerator.NET (Titel, Über, Programmdatei, Dateiköpfe, Datenordner mit Übernahme aus AndiGeneratorNeu) |
| 29.09.2026 | Dateiköpfe auf SPDX/REUSE umgestellt (beide Urheber je Datei, Prüfung durch StyleCop) |
| 29.09.2026 | Nachtrag Phase 4: „Neu…“ (Original „Neue Datei zur komplett manuellen Eingabe erstellen…“, `MenuNewClick`) – leere Plandatei anlegen, öffnen, Spielplandaten-Dialog zeigen |
| 29.09.2026 | Nachtrag Phase 5: Zoom der Ausgabeansichten (Original: gemeinsame Zoomstufe 25–200 % im Hauptfenster; hier je Ansicht 25–300 %, Schieberegler in 5-%-Schritten mit Prozentknopf (Klick = 100 %), Stufen wie im Browser für Tasten und Mausrad, Strg + Mausrad bzw. Zwei-Finger-Zoom auf dem Touchpad, Strg + Plus/Minus/0 wie im Browser für die aktive Ansicht) |
| 29.09.2026 | Phase 7: Excel-Export „Nach Excel…“ in den Planansichten (`Persistence.Tabellen.XlsxDatei`, ohne Fremdbibliothek; Blätter Übersicht, Spielplan, Mannschaftspläne, Kosten) |
| 29.09.2026 | Kostenansicht: bedingte Plan-Kostenarten wie im Original nur bei Kosten > 0; neue Dock-Ansicht „Meldungen“ (Original: Meldungen je Mannschaft unter der Kostentabelle), mit Auswahl einer Mannschaft |
| 29.09.2026 | Neue Oberfläche nach Entwurf (Touch, Symbole, Struktur): Navigation links mit Symbolen (bei schmalem Fenster nur Symbole), Kopf mit Staffel und einem Knopf Start/Pause/Fortsetzen, Kacheln mit dem Stand der Generierung, Startseite mit „Zuletzt geöffnet“ (neu), Bedienflächen ≥ 44 px, eigenes Farb- und Schriftkonzept (`Stil.axaml`), Symbole ohne Fremdbibliothek (`Symbol`) |
| 29.09.2026 | Ansichten: zu Beginn nur „Kosten“; ein Klick links holt die Ansicht nach vorn oder öffnet sie (je Art eine); Planansichten ohne Plan, Terminwünsche/Nachbarmannschaften ohne Staffel deaktiviert; vorn liegende Ansicht links hervorgehoben |
| 29.09.2026 | Programmsymbol `AndiGenerator.NET.ico` (Schläger mit Ball auf Blau, 16–256 px) für die .exe, alle Fenster und die Taskleiste |
| 29.09.2026 | Anpassung an die Fenstergröße: Kacheln 2 × 2 unter 1000 px Breite, Kopf und Kacheln kompakt unter 820 px Höhe; Start-Zoom der Ansichten nach verfügbarem Platz (75–175 %); Programm startet maximiert |
| 30.09.2026 | Einrichtungsseite nach dem Öffnen einer Staffel statt der Dialogkette (Benutzereinstellungen, Rundenplanung, Erststart-Hinweise): Checkliste links, Bearbeitung rechts, „Übernehmen“/„Überspringen“ je Schritt, „Abschließen“ bzw. „Abschließen und generieren“; kein eigener Navigationspunkt. Erststartdialog entfernt |
| 30.09.2026 | Einrichtung: Erklärtext, Details und Bearbeitungsseite scrollen gemeinsam, damit die Seite (z. B. Setzliste per Ziehen) den ganzen Platz bekommt |
| 30.09.2026 | Einrichtung: eingebettete Seiten im Stil der Anwendung (große Knöpfe mit Symbolen, Listen und Auswahlfelder ≥ 44 px, Abschnittsüberschriften, Zeilen mit Trennlinien, doppelte Erklärung der Setzliste ausgeblendet); Grundformen auch im Datendialog |
| 30.09.2026 | Kostenkachel: Nach einer Änderung von Gewichten, Optionen oder Spielplandaten während der Generierung bezieht sich die prozentuale Verbesserung auf den ersten gültigen Plan nach der Änderung („seit der letzten Kostenanpassung“) |
| 30.09.2026 | Kacheln Kosten und Pflichtregeln: „Details ›“ rechts oben neben dem Titel; der Hinweistext darunter nutzt die volle Breite und bricht bei Bedarf in eine zweite Zeile um |
| 30.09.2026 | Kopf: „Plan merken“ direkt neben der Startplan-Auswahl; neuer Knopf „Schließen“ (nicht im Original) beendet die Generierung (mit Rückfrage, wenn schon ein Plan vorliegt), schließt alle Ansichten und zeigt wieder die Startseite |
| 30.09.2026 | Navigation: ohne geöffnete Staffel ist keine Ansicht hervorgehoben (nach „Schließen“ war „Kosten“ noch markiert) |
| 30.09.2026 | Dialoge im Stil der Anwendung (Klasse „dialog“): weiße Fläche, 15 pt, Felder ≥ 40 px, Fußleiste mit Trennlinie; „Abbrechen“/„Nein“ links daneben, Bestätigung (OK, Ja, PDF erzeugen, Schließen) als blauer Knopf ganz rechts. Betrifft Meldung/Frage/Texteingabe, Gewichtung, Spielplandaten und alle Bearbeitungsdialoge |
| 30.09.2026 | Dialoge öffnen erst, wenn der auslösende Klick vollständig verarbeitet ist (sonst Windows-Fehlerton und blinkender Dialog, z. B. bei Drucken und Über) |
| 30.09.2026 | Während der Einrichtung sind links Spielplandaten, Einstellungen, alle Ansichten und Drucken gesperrt, und keine Ansicht ist hervorgehoben; Öffnen und Neu bleiben möglich |
| 30.09.2026 | Einstellungen im Stil der Anwendung: Titel mit „Standard wiederherstellen…“, Bereiche als Karten (nebeneinander, soweit Platz ist), Gewichtungen als Zeilen mit Trennlinie, Auswahlfelder ≥ 44 px |
| 30.09.2026 | Spielplandaten im Stil der Anwendung: Seitenliste links wie die Navigation, Seiten mit großen Bedienelementen, Knöpfen mit Symbolen, Spaltenköpfen und Trennlinien; Dialog 1360 × 820 (an kleinere Bildschirme angepasst); Wunschtermine mit schmaleren Tagesfeldern (88 px), damit die ganze Woche sichtbar ist |
| 30.09.2026 | Wunschtermine: Datumsbereich der Woche bricht in zwei Zeilen um statt abgeschnitten zu werden |
| 30.09.2026 | Spielfreie Tage wieder untereinander (die Spalten liefen im waagerecht scrollbaren Dialog in eine einzige Zeile) |
| 30.09.2026 | Restliche Ansichten angeglichen: Terminwünsche mit Leiste (Zoom) und Legende als Karte; Kosten-Legende als Karte; Farben der Qualitäts-/Pflichtanzeige, Terminplanzeilen, Terminwunschtexte, Gewichtungsmarken und Terminwunschdiagramm (Bildschirm und PDF) in den Tönen der Gestaltung statt reinem Rot/Grün/Blau |
| 30.09.2026 | Startseite: Einträge der Liste „Zuletzt geöffnet“ lassen sich mit × entfernen (nur aus der Liste, die Datei bleibt erhalten) |
| 30.09.2026 | Generierung startet nur mit mindestens zwei Mannschaften (sonst Hinweis auf „Spielplandaten“); Staffel ohne Namen zeigt im Kopf den Dateinamen |
| 30.09.2026 | Öffnen einer anderen Staffel beendet eine laufende oder angehaltene Generierung auch in der Anzeige (vorher blieb „Fortsetzen“ stehen) |
| 30.09.2026 | „Start mit“ nur vor dem Start wählbar (ausgegraut, solange eine Generierung läuft oder angehalten ist; Tooltip erklärt „erst Beenden“) |
| 30.09.2026 | Start mit gemerktem Plan (und nach Datenänderung): der Ausgangsplan wird sofort als bester Plan gemeldet – Ansichten und Pflichtregeln sind nicht mehr leer, bis er übertroffen wird |
| 30.09.2026 | Kostenansicht: Legende „So liest man die Tabelle“ als aufklappbare Karte (Info-Symbol, Akzentfarbe), anfangs zugeklappt; Excel-Export ohne Legende auf dem Blatt „Kosten“ |
| 30.09.2026 | Reiter der Ansichten im Stil der Anwendung: transparent auf dem Grund, gewählter Reiter weiß mit abgerundeten oberen Ecken und halbfett, aktive Gruppe mit Akzentlinie und Akzentschrift statt vollflächigem Blau |
| 30.09.2026 | Qualitätsansicht im Stil der Anwendung: Zusammenfassung als Karte mit Symbol, Tabelle als Karte mit Spaltenköpfen in Großbuchstaben, Zeilen mit Trennlinie (≥ 44 px), Stufe als Marke, Zustand als farbiger Kreis; ohne Plan nur der Hinweis |
| 30.09.2026 | Bildlaufleisten systemweit neben dem Inhalt statt darüber (AllowAutoHide aus für ScrollViewer, ListBox, TextBox, TreeView) |
| 30.09.2026 | Qualitätsansicht: ein gemeinsamer Bildlauf für die Tabelle (Leiste rechts neben der Karte statt über der Kostenspalte) |
| 30.09.2026 | Kostenansicht: Kennzahlen als Kacheln (Name klein, Wert groß; Gesamtkosten hervorgehoben; Gewichtungsmarke und Klick zum Ändern wie bisher) statt als Textraster |
| 30.09.2026 | Kostenansicht neu gestaltet (Entwurf „Kostensteuerung“): Matrix Mannschaften × Kostenarten, beide nach Kosten sortiert; senkrechte Spaltenköpfe; Kostenarten ohne Kosten ausblendbar; Zellen wahlweise Kosten oder Verstöße, eingefärbt nach Anteil; Balken „Wo stecken die Kosten?“; rechts Details (Werte, Meldungen) mit Gewichtung zum direkten Ändern statt Gewichtungsdialog. Ausdruck und Excel behalten die klassische Tabelle |
| 30.09.2026 | Kostenansicht: Details rechts nur nach einem Klick, mit × schließbar; Umschalter Kosten/Verstöße in die Matrixkarte (Leiste wieder schmal genug für den Zoom); Kostenarten ohne Kosten über eine schmale Spalte direkt hinter den Kostenarten ein- und ausblenden |
| 30.09.2026 | Schrift anwendungsweit kleiner: Grundschrift 13 statt 14/15 (Fenster und Fluent-Steuerelemente), alle festen Schriftgrößen der Oberfläche um 1–2 Punkte reduziert (15→13, 14→13, 13→12, Überschriften −2); Bedienflächen bleiben ≥ 44 px; PDF-Ausdruck unverändert |
| 30.09.2026 | Meldungsansicht als Kacheln: je Mannschaft eine Karte mit Name, Anzahl und den Meldungen, nebeneinander umbrechend, Mannschaften mit den meisten Meldungen zuerst |
| 30.09.2026 | Terminplanansicht neu gestaltet: Umschalter Spielplan / Mannschaftspläne / mit Nachbarmannschaften; Spiele ohne Termin gesammelt oben; Spielplan als Wochenkarten mit Rundenüberschriften, Datumsmarke und Hinweis-Chips (rot Verstoß, ocker beachten, blau Info, grau Spiellokal); Mannschaftspläne als Kacheln mit Heim/Auswärts-Folge, H/A-Marke und eingerückten Nachbarspielen; Details eines Spiels rechts (schließbar). Ausdruck, Excel und die Textzeilen bleiben unverändert |
| 30.09.2026 | Diagrammansicht: Auswahlleiste mit einer Taste je Diagramm und „Alle“; standardmäßig ein Diagramm in einer Karte mit einem erklärenden Satz statt aller untereinander (Zeichnung unverändert, PDF unverändert) |
| 30.09.2026 | Diagramme: „Alle“ entfällt, immer ein Diagramm; Zeichnung in den Farben der Gestaltung (Bildschirm und PDF): Heimspiel Akzentblau gefüllt, Auswärtsspiel hohl/grau, Überlappungen der Spieltage als Rotton, ruhige Zeilenbänder und Rasterlinien, Beschriftungen grau, Setzliste grün–ocker–orange–rot in Designtönen; in der Ansicht ohne doppelten Titel |
| 30.09.2026 | Terminwünsche: Umschalter Übersicht / Je Mannschaft; Übersicht mit dem Raster in einer Karte und den allgemeinen Hinweisen als Hinweiskarte; je Mannschaft eine Karte mit Statusmarke (Probleme / Halle belegt / genügend Termine), Abschnitten nach den Zwischenüberschriften des Originals und farbig hinterlegten Hervorhebungen; Mannschaften mit Problemen zuerst |
| 30.09.2026 | Nachbarmannschaften: je Mannschaft eine Karte mit Bilanz („12 Spiele an 8 Tagen“) und Marke für direkte Nachbarn, darin je Tag Datumsmarke und die Spiele mit Uhrzeit, Begegnung und Spiellokal; direkte Nachbarn akzentblau hervorgehoben; Legende als Karte in der Leiste |
| 30.09.2026 | Schrift IBM Plex Sans eingebettet (Regular, Medium, SemiBold, Bold unter Assets/Fonts mit OFL.txt; übrige Schnitte entfernt), Segoe UI als Ersatz; Eintrag in THIRD-PARTY-NOTICES und im Über-Dialog. IBM Plex Mono liegt nicht vor, Zahlen weiter in Consolas |
| 30.09.2026 | Auch IBM Plex Mono eingebettet (Regular, Medium, SemiBold, Bold; übrige Schnitte entfernt) für Zahlen in Kacheln und Tabellen, Consolas als Ersatz |
| 30.09.2026 | Über-Dialog: Andreas Hofmann ausführlicher gewürdigt (Optimierung mit Inseln, Kostenfunktion, click-TT-Import, Terminwunsch- und Nachbarauswertung, Diagramme, Dateiformate); die Bedienung wird nicht mehr ihm zugeschrieben, sondern als neu gestaltet genannt |
| 30.09.2026 | PDF-Ausdruck im Design der Oberfläche: IBM Plex Sans eingebettet (einmal je Dokument), Farben der Gestaltung (`Farbe` mit den Tönen aus `Stil.axaml`), Titel fett mit Akzentstrich, Spaltenköpfe grau; Kennzahlen als Kacheln; Kostentabelle als Matrix mit senkrechten Spaltenköpfen, zentrierten Werten, Zeilenlinien und der Einfärbung der Kostenansicht (auch im Excel-Export, dort mit weißer Schrift auf kräftigem Rot); Hinweise im Terminplan rot/ocker/grau wie die Chips; Terminwunschtexte und -raster in den Designtönen |
| 30.09.2026 | Kostenansicht kompakter, damit mehr Matrix sichtbar ist: Reiter aller Ansichten flacher (34 statt 44 px), Kennzahlen als flache Chips in der Leiste, Umschalter Kosten/Verstöße in die Leiste, Verteilung „Wo stecken die Kosten?“ als eigene Karte neben der Matrix (bei zu wenig Breite darunter, alle Anteile mit Prozent in der Legende), Matrixzeilen 28 statt 40 px, Spaltenköpfe senkrecht mit Höhe nach dem längsten Namen statt fest 170 px (schräge Köpfe ausprobiert und verworfen) |
| 30.09.2026 | Anleitung neu: `Doku/ANLEITUNG.md` (13 Kapitel; Bedienung neu für die neue Oberfläche, Fachteil nach der Originalanleitung in eigenen Worten und aktualisiert), 17 Bilder aus anonymisierten Testdaten, PDF mit IBM Plex über pandoc und Chromium (`tools/anleitung`), wird mit dem Programm ausgeliefert und über „Anleitung“ in der Seitenleiste geöffnet; Hilfe für Bildschirmfotos: Strg+Umschalt+F12 speichert das aktive Fenster als PNG |
| 30.09.2026 | Öffentliches Repository github.com/PBuchmann/AndiGenerator.NET: README, LICENSE (GPL-3.0-Volltext, dazu `LICENSES/GPL-3.0-only.txt` für REUSE; `COPYING.txt` entfällt), `.gitattributes` (Testdaten byte-genau), `.gitignore` zusammengeführt, CI-Workflow „Build und Tests“ (Windows, .NET 10); vor dem ersten Commit alle Dateien gegen die private Zuordnung der Klarnamen geprüft: keine Treffer |
| 30.09.2026 | Phase 8 begonnen: Velopack 0.0.1298 (MIT) für Installation und Updates über GitHub Releases – `VelopackApp` im Programmstart, Updateprüfung nach dem Start (nur installiert; lädt im Hintergrund, fragt „jetzt neu starten“, sonst beim Beenden), Workflow `release.yml` (Tag `v*` → bauen, testen, win-x64 eigenständig veröffentlichen, `vpk pack` mit Setup, Portable-ZIP und Delta, `vpk upload github`), Version aus dem Tag (Standard 0.9.0). Signierung (E12): zunächst ohne, Antrag bei SignPath Foundation (kostenlos für Open Source) parallel; Anleitung und README beschreiben Installation, Warnhinweis und Updates |
| 30.09.2026 | Release 0.9.0: Das Setup bot nur „Reparieren“ an, weil Velopack nach `%LOCALAPPDATA%\<packId>` installiert und die Paket-ID `AndiGenerator.NET` mit dem Datenordner `%LOCALAPPDATA%\AndiGenerator.NET` (Optionen, gemerkte Pläne, Build-Ausgaben) zusammenfiel – eine Reparatur oder Deinstallation hätte diesen Ordner ersetzt bzw. gelöscht. Paket-ID jetzt `AndiGeneratorNET` (Programm in `%LOCALAPPDATA%\AndiGeneratorNET`, Dateien `AndiGeneratorNET-win-Setup.exe`/`-Portable.zip`); Release 0.9.0 zurückgezogen |
| 01.10.2026 | E11 präzisiert: Lizenzregel (MIT/Apache/BSD/LGPL) gilt für ausgelieferte und als Bibliothek verwendete Pakete; reine Build-Werkzeuge (Analyzer) sind ausgenommen, werden aber mit Lizenz geführt – Anlass SonarAnalyzer.CSharp (Sonar Source-Available License). SECURITY.md: Bibliotheksversionen mit bekannter Lücke, die AndiGenerator.NET ausliefert oder unsicher verwendet, werden hier gemeldet |
| 01.10.2026 | Vorbereitung SignPath: `CODE_SIGNING.md` (Signierung, Ablauf, Rollen, Datenschutz, englische Kurzfassung; aus README und SECURITY.md verlinkt); Programmeinstellung „Beim Start nach neuen Versionen suchen“ im Dialog „Über“ (Standard an, `programm-einstellungen.txt` im eigenen Ordner), die Update-Suche richtet sich danach; Anleitung ergänzt |
| 01.10.2026 | Architekturtests als eigenes Testprojekt `AndiGenerator.Architektur.Tests`: liest die gebauten DLLs mit System.Reflection.Metadata (ohne sie zu laden) und prüft (1) Schichten verwenden nur tieferliegende Schichten (transitive Hülle der erlaubten Verweise), (2) Domain, Engine, Persistence, Rendering und Application nur .NET selbst, (3) Avalonia, Skia, Dock.Avalonia und Velopack nur in UI und Desktop, (4) Rechenkern (Domain, Engine, Rendering) ohne Datei-, Netz-, Prozess- und Konsolenzugriff, (5) Namensräume folgen dem Projekt, (6) ViewModels nur in der Presentation, (7) jede Quelldatei mit SPDX-Kopf; die bisherigen Prüfungen der Projektdateien (`SchichtenTests`) sind als `ProjektverweisTests` dorthin umgezogen |
| 01.10.2026 | Weitere Qualitätsmaßnahmen: Dependabot für Versions-Updates (NuGet und GitHub Actions, monatlich, gebündelt; Velopack ausgenommen, weil es mit `vpk` zusammen aktualisiert wird); Testabdeckung im CI (Microsoft Code Coverage, Zusammenfassung je Schicht über `tools/abdeckung/zusammenfassen.ps1` in der Zusammenfassung des Laufs, Berichte als Artefakt); Release mit Stückliste (SBOM, SPDX) und GitHub-Herkunftsnachweisen für Setup, ZIP und Pakete |
| 01.10.2026 | Oberflächentests als eigenes Testprojekt `AndiGenerator.UI.Tests` mit Avalonia.Headless (MIT, nur für Tests): echte Anwendung mit Stilen und Skia-Zeichnung ohne Bildschirm; Rauchtest des Hauptfensters (Staffel öffnen, Einrichtung, alle Ansichten mit dem click-TT-Plan zeigen und zeichnen), der einfachen Dialoge und aller Seiten von „Spielplandaten bearbeiten“; Regressionstest Doppelklick auf einen Wunschtermin; Avalonia-Fehlermeldungen (Protokoll) lassen die Tests scheitern. `THIRD-PARTY-NOTICES.md` ohne Versionsnummern (maßgeblich sind `Directory.Packages.props` und die Workflows) |
| 01.10.2026 | Testabdeckung ohne Testprojekte: `.runsettings` im Lösungsordner misst nur die Programmschichten – Visual Studio erkennt die Datei selbst, `abdeckung.cmd` und CI geben sie mit `--settings` an |
| 01.10.2026 | Schnellerer Testlauf: die Geschwindigkeitsmessungen (`Messungen`, rund 20 s, laufen allein und halten alle anderen Tests auf) tragen die Kategorie `Messung` und laufen nicht mehr in `bauen.cmd`, `abdeckung.cmd`, CI und Release, sondern mit dem neuen `messen.cmd`; der Test der Spezial-Insel rechnet in Schritten von 10 000 Durchläufen nur noch so lange, bis die Spezial-Insel eine Insel neu gestartet hat (vorher fest 200 000, rund 14 s) |
| 02.–04.10.2026 | Abschnitt 11: Versuche zur Optimierung (Annahmeregeln, neue Eingriffe, adaptive Strategiewahl, Kreuzung, gelenktes Füllen, Leitinseln/Reparatur, ILS/SA, Gerüstbauer) mit eigenem Vergleichsbefehl gemessen – verworfen und vor dem Zusammenführen entfernt; Ergebnisse zusammengefasst in Abschnitt 11 |
| 04.10.2026 | Abschnitt 11: Automodus – Lenkung über die Gewichte je Mannschaft und Kriterium nach der Basisoptimierung, Bewertung nach Stufen A/B/C (`Automodus`, `Stufenwert`, `Stufeneinteilung`) |
| 04.10.2026 | Einrichtungsseite: nur noch „Abschließen“; „Abschließen und generieren“ entfernt (Vorgabe Peter) – gestartet wird im Hauptfenster, wo Ausgangsplan und Verfahren gewählt werden |
| 04.10.2026 | Verfahren am Startknopf statt eigener Auswahl (Vorgabe Peter: Kopfleiste überladen, Staffelname abgeschnitten): Pfeil rechts am Startknopf mit „Kostenoptimierung“ / „Automodus“ – vor dem Start starten, während der Generierung (auch pausiert) zum anderen Verfahren wechseln, ab dem besten Plan |
| 04.10.2026 | Eine Kachel für den Stand der Optimierung (Vorgabe Peter): oben Verfahren (Kostenoptimierung bzw. Automodus mit Phase), in der Mitte Gesamtkosten bzw. Verstöße A, B, C (`Stufeneinteilung.Zaehlen` aus der Bewertung des besten Plans), unten die Veränderung seit dem ersten gültigen Plan; zusätzliche Automodus-Kachel und Verlauf-Tooltip entfernt |
| 04.10.2026 | Automodus in der Oberfläche: Phasen heißen „Basisoptimierung“ (Grundlauf), „Optimierung Stufe A“, „Optimierung Stufe B“ und „Optimierung Stufe C“ (Glätten, ohne Kriterium); Drängen jetzt **nacheinander** (Entscheidung Peter): erst nur A-Gewichte, bis bei A nichts mehr geht (spätestens 35 % des Budgets), dann nur B-Gewichte bei stehenden A-Gewichten (spätestens 60 %), dann C; vorher wurden A und B gleichzeitig angehoben, und „Stufe B“ war kaum je zu sehen |
| 04.10.2026 | Automodus ohne Zeitgrenzen (Vorgabe Peter: er reagiert nicht auf Zeitpunkte, sondern beobachtet, ob Gewichtsänderungen die Verstöße ändern): Grundlauf endet, wenn die Basisoptimierung 5 s keine Verbesserung findet (mindestens 10 s, keine Obergrenze); nächster Schritt erst, wenn sich die Verstöße im Plan der Suche (harte Fehler, A, B, C-Ausreißer, C-Anzahl) 5 s nicht mehr verbessert haben (mindestens 3 s nach der letzten Änderung); Höchstabstand und Budget-Grenzen der Stufen (35 %, 60 %) entfallen. Vergleichsläufe behalten ihre Dauer |
| 04.10.2026 | Automodus: den Änderungen mehr Zeit geben (Vorgabe Peter) – Beobachtungsfenster 10 s statt 5 s ohne Verbesserung der Verstöße (bzw. der Kosten in der Basisoptimierung), frühestens 8 s statt 3 s nach der letzten Gewichtsänderung |
| 04.10.2026 | Automodus in der Oberfläche (Vorgabe Peter): Ergebniskachel mit „Automodus · …“ in der Überschrift, Klick öffnet die Qualitätsansicht; Kachel „Pflichtregeln (Stufe A)“ im Automodus ausgeblendet (drei Kacheln) |
| 04.10.2026 | Qualitätsansicht (Vorgabe Peter): Einteilung der Kriterien durch den Staffelleiter – Stufe A/B/C je Zeile wählen, Reihenfolge innerhalb der Stufe mit Pfeilen; Nummerierung A2 …, B1 …, C1 … nach der Reihenfolge, A1 (harte Fehler) fest, Spieltagslänge/-überlappung nur C. Gespeichert als Attribut `kriterienstufen` am Knoten `plan` der `.modifications` bzw. Plandatei – das Original übernimmt unbekannte Attribute beim Merge und schreibt sie beim Speichern wieder, beachtet sie aber nicht (unbekannte *Knoten* würden dort eine Ausnahme auslösen). Automodus, Kacheln und Qualitätsansicht verwenden diese Einteilung; keine festen Einstufungen mehr im Code (`Planqualitaet`), der Standard (E14 mit Koppeln in B) gilt nur, solange nichts gewählt ist. Kostenspalte nur bei der Kostenoptimierung; Ansicht schmaler |
| 04.10.2026 | Qualitätsansicht: Einteilung nur im Automodus änderbar (Vorgabe Peter); A/B/C als Schaltergruppe und Pfeile als größere Knöpfe; Ziehen und Ablegen am Griff mit Vorschau (die gezogene Zeile bleibt als hervorgehobene Zeile sichtbar, die Tabelle zeigt Stufe und Nummer nach dem Ablegen; obere Zeilenhälfte = davor, untere = dahinter; Esc bricht ab; `Stufeneinteilung.Platzieren`) |
| 04.10.2026 | Qualitätsansicht: Umstufen nach unten setzt an die erste Stelle der neuen Stufe, nach oben ans Ende (`Stufeneinteilung.Einstufen`); Pfeile am Stufenrand wechseln in die Nachbarstufe; beim Ziehen hängt die Zeile am Mauszeiger (Ebene über der Tabelle), die Tabelle zeigt an der Ablagestelle eine Lücke und nummeriert schon um |
| 04.10.2026 | Spalte Einstufung breiter und links abgesetzt; Auswahlmenü des Startknopfs gestaltet (Titel, Erklärung, Haken). Start/Wechsel zum Automodus aktiviert die Qualitäts-, zur Kostenoptimierung die Kostenansicht. Kacheln: Pflichtregeln an Position 2; im Automodus nimmt die Ergebniskachel deren Platz ein (Grid statt UniformGrid, im engen Fenster 2 × 2). Ergebniskachel im Automodus: Verstöße seit der Basisoptimierung („A 14 → 3“) und Phase mit den Kriterien, an denen gearbeitet wird (`Lenkungsstand.Kriterien`: Drängen = zuletzt angehobene, Glätten = aktuelles C-Kriterium). Geänderte Einteilung während des Automodus ohne Neustart (`Inseloptimierer.EinteilungAendern`): Basis und bester Plan neu nach Stufen bewertet, weiter beim wichtigsten geänderten Kriterium (Drängen A/B bzw. Glätten ab dem C-Kriterium), sofern der Automodus nicht noch davor steht. Danach sofort (ohne Warten auf Stillstand) und in A/B zuerst nur das wichtigste geänderte Kriterium (Fokus), bis dort nichts mehr geht, dann die ganze Stufe. Kriterien in der Ergebniskachel unten als „In Arbeit: …“, alle mit Namen (oben war zu wenig Platz). Wechsel Kostenoptimierung → Automodus ohne Basisoptimierung (`Optimierungseinstellungen.AutoOhneGrundlauf`): bester Plan sofort Basis, erste Gewichtsänderung der Stufe A ohne Warten. „Start mit“: gewählter vorhandener Plan wird vor dem Start in allen (auch später geöffneten) Ansichten und den Kacheln gezeigt (`Generierungsanzeige.PlanZeigen`). Löschen gemerkter Pläne aus den Ansichten entfernt; stattdessen „Plan löschen“ oben an der Stelle von „Plan merken“, wenn vor dem Start ein gemerkter Plan gewählt ist. „Nach Excel“ aus den Ansichten in die linke Leiste (Ausgabe) mit Planmenü (`Exportziel`); Abschnitte der linken Leiste klappbar (in der schmalen Leiste immer offen). „Für click-TT exportieren“ ebenfalls mit Planmenü: auch gemerkte Pläne und der click-TT-Plan lassen sich als CSV exportieren. Excel-Export ausgebaut (Entscheidung Peter: zu ähnlich zum click-TT-Export): `Persistence.Tabellen` (Xlsx), `Tabellenexport`, Menü und Tests entfernt; „Für click-TT exportieren“ in der Leiste farblich hervorgehoben. Der Export nimmt ohne Menü den angezeigten Plan (aktive Ansicht, sonst Generierung bzw. Ausgangsplan) und ist ohne Plan deaktiviert und nicht hervorgehoben. Untere Zeile der Ergebniskachel im Automodus: statt „… seit dem ersten gültigen Plan“ (zweiter, widersprüchlicher Bezug) nur noch Zustandshinweise (angehalten, harte Fehler). Einrichtung: Punkt „Gespeicherte Kriterienreihenfolge“ (nur bei eigener Einteilung) mit Wahl „verwenden“ / „Standardreihenfolge nur für diese Sitzung“ (`Plansitzung.StandardKriterienstufenFuerDieseSitzung`, analog zu den gespeicherten Einstellungen). Einrichtung: Wahlkacheln fest unten bei den Knöpfen; „Abschließen“ übernimmt angeklickte, noch offene Entscheidungen (`Einrichtungsschritt.IstGewaehlt`). Qualitätsansicht: Klick auf eine Zeile zeigt rechts die Verstöße je Mannschaft (`Referenzbewertung.MeldungenJeMannschaft`, A1: harte Fehler); ohne Verstöße bleibt die Liste zu |
| 05.10.2026 | Release: zusätzlich Linux-Pakete für Chromebooks (Linux-Entwicklungsumgebung) – eigenständig veröffentlicht für linux-x64 und linux-arm64, je Debian-Paket (`/opt/andigenerator-net`, Eintrag im Launcher) und portables tar.gz (`src/AndiGenerator.Desktop/Linux/paket-bauen.sh`, Job `linux` im Release-Workflow); ohne Selbst-Update |
| 05.10.2026 | Bildschirmfotos der Anleitung automatisch: `bildschirmfotos.cmd` startet den UI-Test `Bildschirmfotos` (Avalonia.Headless mit Skia, 1400 × 860, 150 %), der mit der anonymisierten Staffel R2_4 Startseite, Einrichtung, Kostenoptimierung mit allen Ansichten, Automodus (neues Bild 18-automodus: Ergebniskachel) und die Dialoge aufnimmt; ohne Umgebungsvariable `ANDIGEN_BILDER` tut der Test nichts. |
| 05.10.2026 | Anleitung: eigener Abschnitt 5.1 „Der Automodus“ (Phasen, Wertung des besten Plans, Eingreifen, Wahl des Verfahrens); Abschnitt 3.5 verweist darauf. Nach dem Start zeigen Ansichten, die „Start mit“ auf den Ausgangsplan gestellt hatte, wieder die laufende Generierung (vorher blieb dort der unveränderte Ausgangsplan stehen). Bildschirmfotos von Teilen des Fensters: ganzes Fenster zeichnen und zuschneiden (beim Zeichnen nur eines Teils zerfiel die Schrift). |
| 10.10.2026 | macOS (Weg zu 1.0, Vorgabe Peter): Release-Job `macos` baut für osx-arm64 und osx-x64 ein App-Paket (`src/AndiGenerator.Desktop/macOS`: Info.plist, Symbol .icns, `paket-bauen.sh`), signiert es ad hoc (ohne Apple-Entwicklerkonto keine Notarisierung, erster Start über „Dennoch öffnen“) und hängt je ein .dmg an das Release; ohne Selbst-Update wie unter Linux. CI baut, testet und startet die App zusätzlich auf macOS (Rauchtest mit Bildschirmfoto), da kein Test-Mac vorhanden ist. Oberfläche: Zoom auch mit ⌘ (Tasten und Mausrad), Programmmenü des Macs mit „Über“ und „Anleitung“. Anleitung: Abschnitt Mac; Chromebook-Installation per Terminal (`sudo apt install`), da ChromeOS .deb-Dateien nicht mehr per Doppelklick installiert. |
| 10.10.2026 | Windows auf ARM (Snapdragon-Laptops): Release veröffentlicht zusätzlich win-arm64 und packt es als eigenen Velopack-Kanal `win-arm64` (eigenes Setup und Portable-ZIP, Updates nur in diesem Kanal), hochgeladen mit `--merge` ins selbe Release. CI testet zusätzlich auf `windows-11-arm`. Anleitung und README nennen die ARM-Dateien. |
| 10.10.2026 | Automodus, Übergang aus der Basisoptimierung (Befund Peter: hing lange fest, weil alle ~9 s eine winzige Verbesserung die 10-s-Uhr zurücksetzte): Nur Verbesserungen um mindestens `AutoDeutlich` (1 %) gegenüber der letzten deutlichen zählen; Stillstand verlangt neben 10 s auch `AutoStillstandPlaene` (500.000) berechnete Pläne (gleich viel Suche auf langsamen Rechnern, auch beim Drängen und Glätten); Basisoptimierung höchstens `AutoMaxGrundlauf` (180 s). Tests in `InseloptimiererTests`. |
| 10.10.2026 | Automodus-Anzeige (Befund Peter): Nach der Basisoptimierung folgt die erste Anhebung sofort (vorher wartete Stufe A noch einen Stillstand ab und zeigte lange kein Kriterium unter „In Arbeit“). Ein verschobenes Kriterium bleibt 5 s (Rechenzeit) vorn unter „In Arbeit“, auch wenn der Automodus mangels Verbesserungsmöglichkeit schon weiter ist. |
| 10.10.2026 | Maschinenraum (Wunsch Peter): `Inseloptimierer.Maschinenraum` liefert Pläne je Rechen-Thread und den Stand jeder Insel (Kosten, Pläne ohne Verbesserung bis zum Neustart, Neustarts, Suchstrategien) samt Spezial-Insel; `Optimierungsstand.Maschinenraum`. Kachel „Berechnete Pläne“ zeigt je Kern einen Lastbalken (Höhe nach Plänen/s im Verhältnis zum schnellsten Kern, sanft animiert) und öffnet per Klick die neue Ansicht „Maschinenraum“ (Kerne, Inseln, Spezial-Insel, Protokoll des Automodus). Bildschirmfoto 19, Anleitung Abschnitt 4. |
| 10.10.2026 | Maschinenraum im Automodus (Vorgabe Peter): Inseln zeigen die Verstöße A/B/C ihres besten Plans (`Inselstand.Verstoesse`, aus `Automodus.Pruefen`) statt der Kosten; beste Insel nach Stufenwert. Statt des Protokolls die aktuell geänderten Gewichte (`Lenkungsstand.Gewichte`, `Gewichtsanhebung`) je Kriterium in der Reihenfolge der Einteilung, als Skala mit Ring (Gewichtung des Anwenders), Punkt (aktuelle) und Linie dazwischen – eine gefüllte Stufenleiste sah aus wie mehrere gleichzeitig gewählte Werte (Befund Peter). |
| 10.10.2026 | Maschinenraum: Statt der Suchstrategie-Kürzel (für Anwender unverständlich, Befund Peter) zeigt jede Insel die drei größten Kostenverursacher ihres besten Plans mit Anteil und Balken (`Inselstand.Kostentreiber`, bewertet mit den aktuellen Gewichten), im Automodus die Kriterien mit den meisten Verstößen (`Automodus.Verursacher`); die Kürzel bleiben als Hinweis beim Darüberfahren. |
| 11.10.2026 | Maschinenraum für viele Kerne und mit Verlauf (Vorgabe Peter): Kachel höchstens 16 Säulen (Gruppen benachbarter Kerne, Durchschnitt), Ansicht bis 32 Kerne Säulen über die verfügbare Breite, darüber ein Raster aus Kästchen (Deckkraft = Last). Neu `Suchverlauf` (Punkte im Takt der Statusabfrage, Zeit ohne Pausen, ab 800 Punkten auf halbe Auflösung verdichtet) und `Verlaufsdiagramm`: kleine Diagramme mit gemeinsamer Zeitachse (keine zweite y-Achse) – Kosten bzw. Verstöße A/B/C, darunter Pläne/s –, im Automodus Phasenbänder und Striche bei Anhebungen; Fadenkreuz mit Werten unter der Maus. |
| 11.10.2026 | Verlauf als eigene Ansicht „Verlauf“ (formatfüllend, Klick auf die Kachel *Verbesserungen*) und klein in dieser Kachel (`Verlaufsdiagramm.Kompakt`). Im Maschinenraum stattdessen das Schaubild der Maschine (`Maschinenschaubild`, Zustand `Schaubild`): Kerne → Suchplätze → Inseln → Koordinator → bester Plan, Spezial-Insel bzw. Automodus als Steuerpult; fließende Punkte während der Rechnung; Ereignisse (Verbesserung, Neustart, Übergabe, besserer bester Plan, Anhebung) aus dem Vergleich zweier Stände, die kurz aufleuchten (Takt 40 ms). |
| 11.10.2026 | Schaubild richtiggestellt (Befund Peter: sah aus, als fänden die Inseln die Verbesserungen): Suchplätze als Punkte in ihren Inseln, Verbesserung beginnt beim Suchplatz (`Insel.Erfolge`/`ErfolgPlatz`, `Inselstand.Erfolge`/`ErfolgPlatz`), Welle durch die Insel für das Verteilen an alle Suchplätze, im Automodus Linie vom Steuerpult zum besten Plan (er wählt nach A/B/C). |
| 11.10.2026 | Schaubild ohne Rechenkerne (Vorgabe Peter: stehen links daneben, für die Übersicht des Algorithmus unerheblich); die Inseln nehmen die linke Hälfte ein, ihre Suchplätze flackern leicht, solange gerechnet wird. |
| 11.10.2026 | Schaubild: Suchplatz-Punkte zeigen ihre Trefferquote als Farbstärke (`Insel.Treffer`, im `Schaubild` mit 20 s Zeitkonstante verblassend, relativ zum erfolgreichsten Suchplatz) und ihre Suchstrategie als Größe (`Tauschstrategie.Umfang`, logarithmisch). Die Qualität je Suchplatz wird bewusst nicht gezeigt: nach jedem Abgleich (200 ms) stehen alle Suchplätze einer Insel auf ihrem Plan. |
| 11.10.2026 | Hebel im Maschinenraum (Wunsch Peter): Inseln (1–32) und Suchplätze je Insel (14–64; 14 feste Strategien, der Rest anpassbar) einstellbar, gespeichert in den Programmeinstellungen (`inseln`, `suchplaetze-je-insel`). `Optimierungsdienst.MaschineAendern` setzt eine laufende Suche mit dem besten Plan neu auf (Automodus ohne Basisoptimierung). CLI: `andigen optimieren --inseln N`; `inselvergleich.cmd` vergleicht 2/4/8/16 Inseln je 5 Minuten. |
| 11.10.2026 | Hebel im Maschinenraum wieder entfernt (Vorgabe Peter: für Staffelleiter uninteressant); die Zahl der Inseln bleibt nur für Messungen über `andigen optimieren --inseln N` bzw. `inselvergleich.cmd` einstellbar. |
| 11.10.2026 | Schaubild beruhigt (Vorgabe Peter: zu ausführlich und zu unruhig): keine Suchplatz-Punkte, kein Flackern, keine Welle mehr; je Insel nur ihr Wert, grob ihre Tätigkeit (`Inselzustand`: kommt voran / sucht / steckt fest – bald Neustart / beginnt neu) und ein schmaler Balken bis zum Neustart. Ein grüner Punkt wandert nur noch, wenn der beste Plan besser wird (von seiner Insel über den Koordinator); der Takt zeichnet nur, solange ein Ereignis läuft. `Insel.Treffer`/`ErfolgPlatz` und `Tauschstrategie.Umfang` entfallen, `Insel.Erfolge` bleibt. |
| 11.10.2026 | Maschinenraum: Nach einer Verbesserung des besten Plans steht unter *Bester Plan* einige Sekunden, was sich geändert hat (Wunsch Peter). `Maschinenraum.BesterPlan` liefert die Kriterien des besten Plans (`Kriterienwert`: Kosten je Kriterium, im Automodus nach dem Grundlauf Verstöße je Kriterium mit Stufe, `Automodus.BesteKriterien`), neu berechnet nur, wenn sich der beste Plan geändert hat. `Schaubild.Vergleichen` zeigt höchstens vier Änderungen: Kosten nach Betrag der Differenz, Verstöße nach Stufe, dann Betrag; Verbesserungen grün, Verschlechterungen rot. |
| 11.10.2026 | Grüner Punkt und Änderungen passten nicht immer zusammen (Befund Peter): Der Punkt hing an `Optimierungsstand.Verbesserungen` (eigene Abfrage, im Automodus samt Kostenverbesserungen, die den besten Plan nach Stufen nicht ändern), die Änderungen an `Maschinenraum.BesterPlan`. Jetzt beruhen beide auf `Maschinenraum.BesterPlanNummer`, die zusammen mit `BesterPlan` ermittelt wird und nur weiterzählt, wenn sich der geltende beste Plan ändert; kleine Kostenänderungen (ab 0,005) zählen mit, ohne sichtbare Änderung steht „Feinschliff“. Die Änderungen stehen auffälliger in einem eigenen Kasten *Verbesserung* direkt unter dem besten Plan; das Schaubild ist mindestens 300 Pixel hoch. |
| 11.10.2026 | Kasten *Verbesserung* blieb bei häufigen Verbesserungen fast nie sichtbar (Befund Peter): Er erschien erst nach der Wanderzeit des grünen Punkts (1,4 s), und jede neue Verbesserung blendete ihn für diese Zeit wieder aus. Jetzt erscheint er sofort, wird bei jeder Verbesserung aktualisiert und verschwindet 10 s nach der letzten (Vorgabe Peter). |
| 11.10.2026 | Kasten *Verbesserung* zeigt eine Änderung erst, wenn ihr grüner Punkt beim besten Plan ankommt (Vorgabe Peter; `Schaubild.Wanderzeit` 1,4 s gilt für Punkt und Kasten). Solange ein neuer Punkt wandert, bleibt die vorige Änderung stehen (`AngekommeneAenderungen`); kommt währenddessen noch eine Verbesserung, fasst die Änderung beide zusammen. |
| 11.10.2026 | Zusammenfassen wieder entfernt (Befund Peter: angekommene Punkte ohne Anzeige): Jeder grüne Punkt trägt seine eigene `Verbesserungsmeldung` (Änderungen gegenüber dem vorigen besten Plan, Zeitstempel = Start des Punkts). Der Kasten zeigt die Meldung des zuletzt angekommenen Punkts, also bei jeder Ankunft sofort die passende Änderung, und verschwindet `Schaubild.Anzeigedauer` (10 s) nach der letzten Ankunft. |
| 11.10.2026 | Kachel *Verbesserungen*, Verlauf und Maschinenraum zählen dieselben Verbesserungen (Befund Peter: Kachel zählte mehr). Bisher zählte `Inseloptimierer` jede Insel, die im Optimierer-Schritt den besten Plan unterbot (mehrere je Schritt), und im Automodus zusätzlich die Kostensenkungen, die den besten Plan nach Stufen nicht ändern; außerdem holte der Stand Plan und Maschinenraum mit getrennten Sperren. Jetzt: `planVerbesserungen` zählt höchstens eine je Schritt, nur für den geltenden besten Plan (Kosten bzw. nach dem Grundlauf Stufen; der Wechsel zählt nicht); `Optimierungsergebnis.Verbesserungen` und `Maschinenraum.BesterPlanNummer` sind diese Zahl; `Inseloptimierer.Momentaufnahme` liefert Plan, Lenkung und Maschinenraum unter einer Sperre; der Dienst meldet genau bei einer neuen Verbesserung. Der Kasten im Schaubild nennt die Nummer(n) wie die Kachel. Hinweis: Die Zahl der Verbesserungen in `andigen optimieren` ist dadurch kleiner als bisher. |
| 11.10.2026 | Inselkarten: „147 T von 100 T Plänen ohne Verbesserung“ war unverständlich (Befund Peter). Kein Fehler: Wie im Original beginnt nur die schlechteste Insel neu, und nur über der Grenze; die anderen rechnen weiter. `Inselstand.Schlechteste` (wie beim Neustart: höchste Kosten) macht das sichtbar: Der Text sagt „Neustart frühestens nach 100 T“, „beginnt gleich neu (schlechteste Insel)“ oder „rechnet weiter, neu beginnt nur die schlechteste Insel“; im Schaubild entsprechend *findet lange nichts*, *beginnt gleich neu*, *steckt fest, rechnet weiter*. |
| 11.10.2026 | Maschinenraum heißt für den Anwender jetzt **Leitstand** (Wahl Peter; intern bleiben die Namen `Maschinenraum…`). Erster Eingriff im Leitstand: Die Gewichte des Automodus stehen oberhalb der Inseln, und je Gewicht nimmt **−** eine Stufe zurück, bis „sehr wenig“, auch unter die Gewichtung des Anwenders (`Inseloptimierer.GewichtSenken` → `Automodus.Senken`, die Inseln rechnen mit den neuen Gewichten weiter). Das Gewicht ist danach `Automodus.HandGesenkt` = 10 s reine Rechenzeit gesperrt (Pausen zählen nicht; unabhängig vom Tempo des Rechners): `Ziele`/`ZieleC` heben es so lange nicht an; `Gewichtsanhebung.Gesperrt` zeigt die Restzeit („von Hand gesenkt · noch 7 s“). `Niedriger` hebt ein Gewicht unter der Gewichtung des Anwenders beim Zurückziehen nicht mehr an. |
| 11.10.2026 | Eingriff an den Gewichten wieder entfernt (Vorgabe Peter: der Automodus macht das gut, der Standard reicht). Es bleiben der Name **Leitstand** und die Gewichte oberhalb der Inseln; `Automodus.Senken`, die Sperre `HandGesenkt`, `GewichtSenken` in Optimierer, Dienst und Hauptfenster sowie `Gewichtsanhebung.Schluessel`/`Gesperrt` entfallen. |
| 11.10.2026 | Steuerung verständlicher (Befund Peter): **Generierung beenden** und **Staffel schließen** statt „Beenden“/„Schließen“; *Staffel schließen* steht bei der Staffel, getrennt von der Generierung. Das Verfahren wählt ein sichtbarer Umschalter **Kostenoptimierung \| Automodus** mit einer Zeile Erklärung (`VerfahrenErklaerung`) statt des Pfeilmenüs am Startknopf; vor dem Start wählt er nur, während der Generierung wechselt er (`KostenoptimierungText`/`AutomodusText` entfallen). **Gesicherter Plan** (nicht im Original): je Staffel einer (`Gesicherter Plan.sicherung` im Staffelordner, Format eines gemerkten Plans, die Endung hält ihn aus den gemerkten Plänen und dem Original heraus). Bevor ein Plan verworfen würde (neuer Start, Staffel schließen, andere Staffel öffnen, Programm beenden), wird er gesichert: ohne gesicherten Plan automatisch mit Meldung, sonst mit Rückfrage und `Planvergleich` (Verstöße A/B/C, Kosten, Kriterien mit Unterschieden; Urteil wie der Automodus) im `Sicherungsdialog`: ersetzen, behalten oder abbrechen. Über einen Plan wird nur einmal entschieden; während der Frage ruht die Generierung. |
| 11.10.2026 | Kopf entlastet (Befund Peter: überladen, Staffelname nicht lesbar): *Generierung beenden* ist jetzt **Stopp** auf dem Startknopf während der Generierung (`GenerierungCommand` startet bzw. stoppt); Pausieren/Fortsetzen als kleiner Symbolknopf daneben (`PauseCommand`, `PauseText`), nur während der Generierung; *Staffel schließen* als Kreuz links vor dem Namen; *Verfahren* als zwei Optionsfelder untereinander, die Erklärung im Tooltip statt einer eigenen Zeile. |
| 11.10.2026 | Kopf nach Wunsch Peter: nur Symbolknöpfe – vor dem Start **▶** (Start) und **✕** (Staffel schließen), während der Generierung **⏸** bzw. in der Pause **▶** (Pausieren/Fortsetzen, `GenerierungCommand`) und **■** (Stopp, `StoppenCommand`); `GenerierungText` ist nur noch Tooltip. *Verfahren* als echte Optionsfelder (`RadioButton.segment`, gestaltet wie die Umschalter der Ansichten, genau eines gewählt; vorher ließen sich beide Umschalter abwählen). |
| 11.10.2026 | Spielplandaten intuitiver, Pakete 1 und 2 (Wunsch Peter): **Setzliste** wird wie die Qualitätsansicht am Griff gezogen (Zeile am Mauszeiger, Lücke mit den neuen Plätzen, Escape; `SetzlistenSeiteViewModel.ZiehenBeginnen/ZiehenUeber/ZiehenBeenden`, `Setzlistenzeile`); ausgeschaltet ist die Liste ausgegraut. **Wunschtermine** als farbige Kärtchen statt Textfeldern mit Kürzeln (Heimspiel, Ausweichtermin, Sperrtermin, leer; Zusätze klein darunter; Legende; Tooltip ausgeschrieben); Klick öffnet den Dialog, Ziehen verschiebt einen Termin auf einen anderen Tag (Strg kopiert, belegt = tauschen; `WunschterminDetailViewModel.Verschieben`). Die Kurzschreibweise des Originals bleibt intern (`Heimtagtext`). |
| 11.10.2026 | Spielplandaten, Paket 3: einheitliche Bedienung der Listen (`Listenbedienung`: Doppelklick/Eingabetaste bearbeiten, Entf löschen) auf den Seiten Mannschaften, Pflichtspieltage, Manuell festgelegte Begegnungen, Auswärtskoppeltermine und Nachbarmannschaften; bei den Begegnungen stehen die Knöpfe jetzt rechts wie überall. Seitenliste mit Marke (`DatenSeiteViewModel.Marke`: Zahl der Einträge bzw. an/aus) und Punkt für „in diesem Dialog geändert“ (`Bearbeitet`). Seitennamen ohne „(Kompakt…)“: *Spiellokale*, *Heimkoppel und Doppelspieltage*, *Wochenende (60-km-Regel)*. |
| 11.10.2026 | Spielplandaten, Paket 4: **Spielfreie Tage** als Monatskalender statt einer langen Liste von Häkchen (`SpielfreieTageSeiteViewModel.Monate`, `Kalendermonat`, `Kalendertag`); wählbar wie bisher nur die Tage mit Heimspielwünschen (`MoeglicheSpieltage`), ein Klick schaltet spielfrei (rot) an/aus. Ferien und Feiertage kennt das Programm nicht; sie sind deshalb nicht markiert. |
| 11.10.2026 | Spielplandaten, Paket 5: *Allgemein* mit Hinweisen neben den Feldern (statt „*“-Fußnote) und Prüfung schon beim Eingeben (`LigadatenSeiteViewModel.Pruefhinweis`); *Spiellokale* mit „nur eines“/„Standard“/„Spiellokal n“ statt leer/Nummer (`Konverter.Standardlokal`/`Spiellokal`; Namen der Hallen liefert click-TT nicht); *Heimkoppel und Doppelspieltage* mit Erklärung von Koppel- und Doppelspieltag; *Auswärtskoppeltermine*: Vorschlag als Platzhalter (`ZweitzeitZeile.Platzhalter`), Knöpfe „Vorschläge für alle eintragen“/„Alle Zeiten leeren“; *Heimrecht* mit Umschalter Vorrunde/egal/Rückrunde (`HeimrechtZeile.IstVorrunde/IstEgal/IstRueckrunde`, `RadioButton.segment`). Die Art bleibt ein Feld mit Vorschlägen (auch eigene Arten möglich). |
| 11.10.2026 | Spielfreie Tage (Befund Peter): Die Monate brechen um (Breite folgt dem sichtbaren Bereich, weil der Dialog waagrecht scrollt). Graue Tage sind nicht gesperrt, sondern haben keine Heimspielwünsche; Tooltip und Legende sagen das, außerhalb der Saison bzw. als spielfrei eingetragen ohne Heimspielwünsche (`Datenbearbeitung.EingetrageneSpielfreieTage`, rot unterstrichen) wird eigens genannt. |
| 11.10.2026 | Wunschtermine (Befund Peter: Klick auf einen leeren Tag zeigte nur „kein Heimspiel“, Uhrzeit und Halle waren nicht zu sehen): Im Dialog „Wunschtermin“ ist die Art ein Umschalter Heimspiel / kein Heimspiel / Sperrtermin statt einer Auswahlliste (`ArtHeimspiel`, `ArtKeinHeimspiel`, `ArtSperrtermin`); ein leerer Tag wird gleich als Heimspiel zur üblichen Uhrzeit der Mannschaft vorgeschlagen (`WunschterminDetailViewModel.UeblicheUhrzeit`: häufigste Zeit am selben Wochentag, sonst insgesamt, sonst 18:00). Der Hinweis über der Seite beschreibt die Kärtchen statt der Texteingabe des Originals. |
| 11.10.2026 | Knöpfe neben den Listen in „Spielplandaten bearbeiten“ (Befund Peter: unscheinbar, je nach Seite und Fensterbreite verschieden weit rechts, Text teils abgeschnitten): einheitliche Stile `StackPanel.seitenknoepfe` (220 breit) und `Button.seitenknopf` (hellblau, halbfett, 40 hoch) in `Stil.axaml`; Listen haben feste Breiten und stehen mit den Knöpfen in einem linksbündigen `DockPanel`, Erklärtexte darüber sind auf 700 begrenzt (der Dialog scrollt waagrecht, sonst bestimmt die längste Textzeile die Breite). Betrifft Mannschaften, Setzliste, Pflichtspieltage, festgelegte Begegnungen, Auswärtskoppel- und Nachbarmannschaften |
| 11.10.2026 | Wunschtermine (Befund Peter: oberer Text zu lang und doppelt): Der Kopftext der Seite entfällt, Legende und Bedienzeile über dem Kalender sagen dasselbe; der Hinweis auf den Vorschlag für leere Tage steht jetzt in der Bedienzeile. Kopftexte der Mehr-Mannschaften-Seiten sind auf 900 breit begrenzt (der Dialog scrollt waagrecht) |
| 11.10.2026 | Zeit- und Datumsauswahl (Befund Peter): Leere Felder zeigen „Stunde“/„Minute“ bzw. „Tag“/„Monat“/„Jahr“ statt der fest englischen Avalonia-Platzhalter (`Platzhalterdeutsch`, beim Start in `App` angemeldet) |
| 11.10.2026 | Rückfrage „nur Rückrunde“ (Befund Peter: im neuen Programm nicht gesehen): ist seit dem Einrichtungs-Umbau ein Schritt **Rundenplanung** der Einrichtungsseite nach dem Öffnen (gleiche Bedingung wie `OpenFile`: höchstens 60 Tage vor oder nach `mid`, Rundenplanung weder „nur Rückrunde“ noch Corona). Die Frage nennt jetzt den Beginn der Rückrunde, weil das Original schon vor dem Ende der Vorrunde fragt (`RueckrundenFrage`) |
| 11.10.2026 | Checkliste für Version 1.0 in Abschnitt 8 (Muss/Sollte/Abrundung) |
| 11.10.2026 | Anleitung erweitert: eigene Abschnitte 4.1 *Der Leitstand* (Aufbau, Tabelle der Inselzustände nach `Schaubild.Zustand`, Automodus-Gewichte) und 4.2 *Der Verlauf*; neue Bildschirmfotos 20-leitstand-kosten, 21-verlauf, 22-sicherung (Vergleich beim zweiten Sichern), 23-spielfreie-tage, 24-setzliste, 25-wunschtermine (`Bildschirmfotos.cs`) |
| 11.10.2026 | Nach Durchsicht der Bildschirmfotos: deutsche Platzhalter schon in `App.Initialize` (galten sonst nicht ohne Bildschirm), Koordinator und Automodus-Pult im Leitstand breiter (Text war abgeschnitten), Legende der Wunschtermine bricht um (Seite war breiter als der Dialog), Verlauf zeigt nach Wechsel von der Kostenoptimierung in den Automodus zusätzlich die Kosten (Zeit davor war leer) |
| 11.10.2026 | Leitstand: Schaubild und Inselkarte widersprachen sich („kommt voran“ gegenüber „beginnt gleich neu“). Jetzt geht im Schaubild „beginnt gleich neu“ vor (schlechteste Insel über der Neustart-Grenze, auch nach frischer Verbesserung), wie auf der Karte; Test `Die_schlechteste_Insel_ueber_der_Grenze_beginnt_gleich_neu_auch_wenn_sie_eben_verbessert_hat` |
| 11.10.2026 | Absturzschutz: unerwartete Fehler (Oberfläche, Programm, Hintergrundaufgaben, Abbruch eines Rechenthreads der Generierung) kommen in `fehlerprotokoll.txt` im Datenordner (ab 1 MB beginnt ein neues, das alte bleibt als `fehlerprotokoll.alt.txt`); bei Fehlern auf der Oberfläche und Abbrüchen wird der Plan als gemerkter Plan „Notfallsicherung“ abgelegt und einmal eine Meldung gezeigt, das Programm läuft weiter. Kultur der Anwendung fest de-DE (`Program.Main`) |
| 11.10.2026 | Klasse-3-Befunde entschieden (E9): #3, #4, #5, #6 werden korrigiert (`Domain.Optionen.Korrekturen`, Standard `Alle`, in Kern- und Referenzmodell gleich, damit die Differenztests greifen), #33 als Einstellung „Bei ungerader Mannschaftszahl darf am Pflichtspieltag eine Mannschaft spielfrei sein“ (Standard an). `Berechnungsoptionen.Original` rechnet wie das Original (Paritätstests); `andigen optimieren --original` zum Vergleich. Mit der Regel hängt der Kostenwert Pflichtspieltage jeder Mannschaft von allen ab; der Cache rechnet diese Kostenart dann bei jeder Änderung für alle Mannschaften |
| 11.10.2026 | Messung der Korrekturen (`korrekturvergleich.cmd`: drei Staffeln mit ungerader Mannschaftszahl, je Variante 2 × 120 s Kostenoptimierung aus leerem Plan, alle Pläne in beiden Kostenmodellen bewertet; Mittel im neuen Kostenmodell). **R3** (9 Mannschaften, Pflichtspieltage): neu 50 T, Original 98 T – das Original weicht der Pflichtspieltag-Strafe aus, indem eine Mannschaft zwei Spiele in einer Woche bekommt (je 40 T), mit der Regel spielt sie stattdessen in der Woche davor. **R19** (11): neu 481 T, Original 532 T. **3. Kreisklasse** (13): neu 438 T, Original 377 T. Die Streuung innerhalb einer Variante (z. B. 524 T / 352 T) ist größer als die Unterschiede; für die Suchkorrekturen #3, #5, #6 ist damit weder ein Vorteil noch ein Nachteil belegt. Die summierte Überlappung des letzten Spieltags (#4) änderte bei keinem der zwölf Pläne den Wert. Geschwindigkeit: bei R3 mit der Pflichtspieltag-Regel rund 3 % weniger Pläne/s (Kostenart wird für alle Mannschaften neu gerechnet), sonst gleich |
| 11.10.2026 | E12 Signierung: SignPath Foundation hat abgelehnt; 1.0 erscheint unsigniert (kostenfrei), `CODE_SIGNING.md` angepasst. Release-Workflow übernimmt den Abschnitt der Version aus `CHANGELOG.md` als Release Notes |
| 12.10.2026 | Testabdeckung: neue Oberflächentests `BedienungTests` (fünf Abläufe mit Maus und laufender Generierung). Abdeckung UI 85,3 %, gesamt 93,6 %. Beim Ziehen eines Wunschtermins setzt das Anfassen den Fokus und kann den Bildlauf verschieben; der Test bestimmt den Zieltag deshalb nach dem Anfassen neu |
| 12.10.2026 | Download vereinfacht (Befund Peter: zu viele Dateien im Release): Der Release-Text beginnt mit einem Wegweiser „Welche Datei brauche ich?“ (je System eine Datei), README und Anleitung haben dieselbe Tabelle mit Links `releases/latest/download/…`. Dafür heißen die Mac- und Linux-Pakete ohne Versionsnummer (`AndiGeneratorNET-macos-arm64.dmg`, `andigenerator-net_amd64.deb`, `AndiGeneratorNET-linux-x64.tar.gz` …); die Windows-Dateien waren schon versionsfrei. Die festen Links auf Mac und Linux greifen ab dem nächsten Release |
| 12.10.2026 | Abschnitt 12 Turnierrunden (Jugend): Stufe Prüfen umgesetzt (`andigen turnier pruefen`) |
| 12.10.2026 | Einrichtung: erster Punkt „Daten aus click-TT ergänzen“ (Mannschaftsmeldung → Vorschlag für die Setzliste; Vermerk `mannschaftsmeldung` am Knoten `plan`, danach als erledigt markiert); **Abbrechen** schließt die Staffel; Öffnen und Neu sind während der Einrichtung gesperrt (ersetzt die Regel vom 30.09.2026) |
| 12.10.2026 | Bericht „Terminwünsche“ (PDF) in der Einrichtung: neuer Baustein `AndiGenerator.Import` mit PdfPig (Apache-2.0, E11), Auswertung der Textzeilen in `Persistence.Terminwuensche`; setzt Spiellokal-Nummern aus dem Hallennamen, merkt Adressen (`spiellokal1`–`3`) und Bemerkung (`bemerkung`) am Knoten `team`, zeigt Unterschiede. Prüfung an 8 echten Berichten: Termine, Hallen, max. Heimspiele, Heimkoppel und Sperren stimmen mit der XML überein |
| 12.10.2026 | Prüfung der 60-km-Regel (`Datenbearbeitung.WochenspielePruefen`, `Hallenentfernungen`; `Koordinate`, `Postleitzahlen` mit GeoNames-Tabelle): Hinweise auf der Seite „Daten aus click-TT“, Entfernungen und Marken auf der Seite „Wochenende (60-km-Regel)“ (siehe Abschnitt 12). Turniermodus heißt in Oberfläche und Anleitung **Kompaktspieltage**. |
| 12.10.2026 | Setzliste mit TTR-Werten: `Datenbearbeitung.MannschaftsstaerkenSpeichern`/`Mannschaftsstaerken` (Attribute `ttrschnitt` und `stammspieler` am Knoten `team`, nicht im Original), Anzeige „Ø“ je Zeile und Befehl „Nach TTR ordnen“. Leitstand: Säulen der Rechenkerne als `Lastsaeule` über die volle Höhe mit Spur für 100 %. |
| 12.10.2026 | Kompaktspieltage, Oberfläche Teil 1: Einrichtungspunkt „Klasse mit Kompaktspieltagen“, Ansicht mit Raster, Karte (Bundesländer aus Natural Earth, Städte aus der Postleitzahlen-Tabelle), Kennzahlen, Spieltagen und Hinweisen; Meldungen aus den Terminwünschen der XML. |
| 12.10.2026 | Halbrunden am Klassennamen: „(HR)“ → nur Hinrunde, „(FR)“ → nur Rückrunde, ohne Rückfrage; Frage nach Kompaktspieltagen nur bei überwiegend Spieltagen am Wochenende. |
| 12.10.2026 | Kompaktplaner und Kompaktmodus: Varianten, Kacheln; Kosten/Qualität/Meldungen und Verfahren im Kompaktmodus ausgeblendet. |
| 23.10.2026 | Diagramm Spieltage als Zeitleiste (Entwurf B): eine Zeile je Spieltag (n-tes Spiel jeder Mannschaft) mit Terminen und Anzahl Mannschaften, Spanne, Überschneidungen (rot) und „gleichzeitig“ je Woche; Spieltage am selben Termin (Kompakt-, Doppelspieltage) mit Klammer, nicht als Überschneidung. Ersetzt Zickzacklinien und graue Überlappungsflächen des Originals. |
| 24.10.2026 | Diagramm Abstand Hin-/Rückspiel als Streifen je Mannschaft (Entwurf J): x = Abstand in Spielen zwischen den Spielen gegen denselben Gegner, grünes Band = Ideal (Spiele je Runde) ± 2, darin zusammengefasste Punkte mit Anzahl; außerhalb orange, ab der Hälfte des Ideals daneben rot (symmetrisch: bei 9 bis 4 und ab 14); Gegner und Termine nur im Hinweis. Ersetzt die rot-grünen Linien des Originals (`Abstandsfarbe` entfällt, `Abstandslinie` trägt Gegner, Abstand und Ideal). |
| 24.10.2026 | Diagramm Wechsel Heim/Auswärts als Kacheln (Entwurf K statt Serienbalken): gleich breite Kachel je Spiel mit runden Ecken (`Rundrechteck`, Vieleck), Serien ab drei rot unterstrichen, Lücke vor der Rückrunde, Brüche als grauer Balken, Hinweis je Kachel. Ausrichter und Spielorte: Karten mit runden Ecken, beim Überfahren Rahmen um die Karten des Spieltags (`Diagrammmarke` mit Breite/Höhe) statt Pfeilen. |
| 24.10.2026 | Diagramm Spiele pro Woche als Raster (Entwurf N): Punkt je Spiel statt „Woche / gesamt“, ab drei Spielen rosa, Abstand erste–letzte als Säulen (grün ≤ 2, orange 3–4, rot ≥ 5), Hinweis mit Spielen der Woche (Kompakt: Halle) und Stand; Titel „Spiele pro Woche“. Verlauf: `Basisband` stürzte ab, wenn kein Punkt nach dem letzten der Basisoptimierung lag (gleiche Sekunde) – Ursache des sporadischen Fehlschlags von `Leitstand_und_Verlauf_zeigen_die_laufende_Generierung`. |
| 24.10.2026 | Setzliste als Treppe (Entwurf Q, Farbe nach Betrag der Abweichung von der Stufe: ≤ 1 grün, 2–3 orange, ≥ 4 rot; Punkt = Verstoß der Bewertung). Diagramme zählen wie die Qualitätsansicht: `Diagrammdaten.Verstoesse` (aus `Referenzbewertung.Bewerten`, nur berücksichtigte Kriterien; `Zusatzverstoesse` liefert dazu Pausenzeiten und die Nummern zu langer/überlappender Spieltage). Wechsel (Brüche ohne Koppel), Spielverteilung (≤ 3 Tage, 2 je Woche, Pausen statt Doppel/kürzester/längste Pause), Spiele pro Woche (rosa = „2 Spiele die Woche“), Hin/Rück (Abweichung vom Mittel), Spieltage (rot = zu lang/überlappend der Bewertung). |
| 24.10.2026 | Setzliste: Farben nach den Verstößen der Bewertung statt nach dem Betrag der Abweichung (Vorgabe Peter: sonst unlogisch) – grün kein Verstoß, orange 1–2 Plätze zu weit, rot ab 3; der Punkt entfällt. |
| 24.10.2026 | Terminwünsche (Übersicht) als Kalender je Mannschaft (Entwurf X): Spalte = KW, Zeilen Mo–So, Farbe je Art (Wunsch dunkel, Koppel blau, frei rot, leer hellgrau), mehrere Arten teilen das Feld; `Terminwunschzeichner.Hinweise` je Mannschaft und Woche, Hover in `Terminwunschdiagramm`. Ersetzt die Striche des Originals (`PaintSpielPlanMeldungen`). |
| 24.10.2026 | Bestandsaufnahme vor 0.9.9: Testabdeckung (Linux, Microsoft Code Coverage) gesamt 87,0 % Zeilen / 79,7 % Zweige; toter Code entfernt (Überlappungen, Koppelhinweis und Rundenanzahl der Original-Diagramme, `Diagrammpfeil`, acht Konverter, einzelne Methoden); Forschungscode und nur von Tests genutzte Teile in PROJEKTWISSEN „Vor 1.0“ gelistet. Test `Pause_haelt_die_Rechnung_an` wartet auf `WartendeSuchfaeden` statt auf einen ruhigen Zähler. |
| 24.10.2026 | Forschungscode entfernt: `andigen highsvergleich`/`neuplanen`/`turnier`, die Forschungsoptionen von `optimieren`/`bewerten`, `Ligaschranke.Vergleich`, `Highsverfahren`, die Forschungsschalter der `Neuplanungseinstellungen` (Teilneuplanung wählt immer gezielt), `TurniermeldungenCsv` und zehn Vergleichsskripte. |
| 24.10.2026 | Testabdeckung 87,0 → 91,7 % (Zeilen, eigener Code): Tests für Kompaktspieltage bearbeiten/berechnen/merken/drucken, Seite „Daten aus click-TT“ (Terminwünsche, 60-km-Prüfung), Teilneuplaner mit HiGHS-Linie, Terminwünsche aus einem PDF, PDF-Ausdruck, Zoomgesten, Alternativen- und Wunschtermindialog. Gefunden: fehlende PDF-Datei beendete das Programm; verspätete Fortschrittsmeldung der Kompaktspieltage. Bildschirmfotos 35–58 (alle Diagramme, B-Varianten, Über, Seiten und Dialoge der Spielplandaten, Kompakt-Einrichtung und -Diagramme); die Staffel der Bilder hat dafür eine aktive Setzliste. |
| 24.10.2026 | Führung „Schritt für Schritt“ (Form C, Peter): `Fuehrungen` (Presentation) definiert je Art die Schritte mit Ziel (`Fuehrungsziel`, in der Oberfläche `ui:Fuehrungsmarke.Ziel`), Abschnitt der Anleitung und optional Bedingung (hakt selbst ab) und Vorbereitung (Ansicht öffnen). Begleitleiste `FuehrungLeiste` rechts, `Scheinwerfer` über dem Fenster (2,8 s, Klicks gehen durch), Hinweis in der Statuszeile, F1. Einstieg nach dem letzten erfüllten Schritt bzw. wo die Führung zuletzt stand. Kein Dialog nach der Einrichtung – der Hinweis in der Statuszeile ist das Angebot. Tests: Schritte = Anleitung, jedes Ziel in der Oberfläche vorhanden. |
| 25.10.2026 | MCP-Server `tools/AndiGenerator.Mcp` (`andigen-mcp`, Variante 1 „eigenes Programm“, Peter): ModelContextProtocol 2.2.0 (Apache-2.0) über stdio. Er erzeugt `HauptfensterViewModel` mit einer Oberfläche ohne Fenster (`Fernoberflaeche`) auf einem eigenen Bedienfaden (`Bedienfaden`, Synchronisationskontext) – dieselbe Ablauflogik wie die Oberfläche, nichts doppelt. 24 Werkzeuge (Staffel, Einrichtung, Verfahren, Generierung, Qualität, Einstufen, B-Varianten, Merken, Export, Kompaktspieltage, Schritt für Schritt). Fragen werden zurückhaltend beantwortet (gesicherter Plan bleibt, Export mit Hinweisen nur ausdrücklich). Empfehlung vom 15.10. bleibt: keine KI im Programm; der Server öffnet nur den Weg von außen. Offen: Gewichtungen, Spielplandaten, Druck, Auslieferung im Installationsprogramm, Variante 2 (laufende Oberfläche mitsteuern). |
| 25.10.2026 | MCP-Server erweitert (37 Werkzeuge): Gewichtungen (`HauptfensterViewModel.Gewichtungen`/`GewichtungAendern`, wie das Detailfeld der Kostenansicht), Spielplandaten (`SpielplandatenAendernAsync`, Übernahme wie nach dem Dialog: speichern, Generierung fortsetzen, neu bewerten; Termine, spielfreie Tage nur an möglichen Spieltagen, Setzliste, 60-km-Regel, festgelegte Begegnungen, Pflichtspielzeiten, Kompaktmeldungen), Drucken (PDF über die verlinkten Dateien `PdfAusdruck`/`SkiaZeichenflaeche`; Schriften über die Teilmethode `SchriftOeffnen`: Oberfläche aus den Avalonia-Ressourcen, Server eingebettet; SkiaSharp 3.119.4 wie Avalonia.Skia). Offen: Mannschaften, Spiellokale, Koppeln, Nachbarmannschaften, Heimrecht. |
| 25.10.2026 | MCP-Server vollständig (49 Werkzeuge): Mannschaften, Spiellokale, Heim-/Auswärtskoppeln, Nachbarmannschaften mit Spielen und Heimrecht über dieselben Methoden von `Datenbearbeitung` wie die Dialoge (Prüfen/Speichern, `Nachbarmannschaftsentwurf`); `terminplan` liest die Wochen der Terminplanansicht, `diagramm` zeichnet ein Diagramm mit `Diagrammzeichner` auf `SkiaZeichenflaeche` als PNG (MCP-Bildinhalt) samt Verstößen je Mannschaft. Auslieferung: `tools/AndiGenerator.Mcp/beilegen.ps1` veröffentlicht den Server je Plattform eigenständig in den Programmordner (nur fehlende Dateien; gleichnamige mit anderem Inhalt brechen den Release ab – unter linux-x64 geprüft: keine). Rechte für `andigen-mcp` in den Linux-/macOS-Paketen. Offen: Variante 2 (laufende Oberfläche mitsteuern). |
| 25.10.2026 | Beispiele (Peter): Die fünf Testpläne des Originals (`AndiGenerator\Exe\Testplaene`, mit den echten Vereinsnamen von 2015/16 – Peter hat sich ausdrücklich für die Originale entschieden) und zwei Kompaktklassen (Jugend 19 Hessenliga, Jugend 19 NRW-Liga 1; Mannschaften aus den Tabellen auf myTischtennis, Termine/Hallen erfunden, `tools/kompaktklasse/mytischtennis.py`, Hallenorte als `.modifications` über `mytischtennis-adressen.cs`) liegen in `src/AndiGenerator.Desktop/Beispiele` und damit in jedem Paket. Die Startseite bietet sie an; `Beispielsammlung.Kopieren` legt eine Kopie (mit `.modifications`) unter `<Datenordner>\Beispiele` an, weil der Programmordner schreibgeschützt sein kann und bei Updates ersetzt wird; eine vorhandene Kopie bleibt. MCP: `beispiel_oeffnen` (50 Werkzeuge). |
| 25.10.2026 | Lange Mannschaftsnamen (Peter): zentral `Textkuerzung.Kuerzen` (Rendering, gemessen mit der Zeichenfläche, „…“) und `Textkuerzung.Namensbreite` (230 pt). PDF-Tabellen begrenzen jede Spalte auf eine Namensspalte (bei 11 pt) und kürzen nur in solchen Spalten, statt die Tabelle zu verkleinern; Überschriften, Abschnittstitel und Fußzeile auf die Seitenbreite. Diagramme (linke Namensspalte), Terminwunschkalender, Karte, km je Mannschaft, Rasterkopf der Kompaktspieltage (höchstens 22 Zeichen je Zeile). Oberfläche: Stil `TextBlock.mannschaft` (höchstens 260 px, „…“, Hinweis mit vollem Namen). Test `LangeNamenTests` prüft alle Ansichten mit einem 110 Zeichen langen Namen. Beispielklassen für Kompaktspieltage nur noch mit Sonntagsmeldungen (samstags entstanden Spiele um 21 Uhr). |
| 25.10.2026 | Analyzer (Peter): Microsoft.VisualStudio.Threading.Analyzers (MIT) und die eingebauten .NET-Analyzer in `AnalysisMode Recommended`. Geprüft und verworfen: SecurityCodeScan (eingestellt, auf Web-Lücken ausgerichtet, hier nur Fehlalarme zu `Random`), Meziantou (überschneidet sich mit Sonar/StyleCop, meist Stil; `ConfigureAwait(false)` überall passt nicht zu einer Oberfläche), IDisposableAnalyzers (laut, eher einmalige Durchsicht), Roslynator (ohne Funde im Build); xunit.analyzers kommt schon mit xunit, Dependabot und CodeQL laufen bereits. Abgeschaltet mit Begründung in `.editorconfig`: CA1859 (Schnittstellen als Rückgabetypen), VSTHRD200 (Async-Endung), in Tests CA1707/CA1861/CA1826. Behoben: Rückgaben der HiGHS-Aufrufe bewusst verworfen und dokumentiert, CancellationToken zuletzt (Kompaktplaner, Viererbaum), statische Hilfsmethoden, Fehlerbehandlung der Oberfläche fängt Fehler beim Melden selbst ab; bewusstes synchrones Warten (Engine-Threads, MCP-Bedienfaden) mit Begründung markiert. |
| 26.10.2026 | Abschnitt 13: Ideen aus dem Meinl-Generator (Dokumentation und Vergleich in drei Klassen) als ToDos M1–M11 (Mindestspiele je Monat, Prüfung der Meldungen, Verbandsprofile, Mindestabstände, Pausen, Serien, Sa+So, Koppeln verbieten, Rundendaten verschieben); `andigen bewerten` zählt dafür harte Fehler und A · B · C. |
| 27.10.2026 | Kompaktere Oberfläche (Rückmeldung Andreas): Grundschrift 12 statt 13, Bedienflächen 30–36 statt 44–48 px, schmalere Navigation, weniger Rand; Zoomleiste aus allen Ansichten entfernt, stattdessen Menü ☰ im Kopf mit Vergrößerung der aktiven Ansicht (`HauptfensterViewModel.ZoomStand`). Schritt 2: Experten- und einfacher Modus. |
| 27.10.2026 | Neues Kriterium Heim/Auswärts-Bilanz (`Kostenkriterium.HeimAuswaertsBilanz`, nur Automodus, Standard B5) als Fenster-Bilanz: je Mannschaft, Runde und gleitendem Fenster aus L Wochen (L = 3 · Wochen mit Terminen je Runde / (N − 1), 2 bis 8) |Heim − Auswärts| ≤ 1, jeder Überschuss ein Verstoß; zwei Spiele derselben Art an einem Tag zählen einmal. Vorgabe Peter: keine Kostenart, keine Gewichtung – gezählt über `KernPlan.ZusatzZaehlen` (Qualität, Zählziel, `Stufeneinteilung.Zaehlen`). HiGHS (`Ligaschranke.HeimAuswaertsBilanzZiel`): je Fenster eine Hilfszahl und zwei Zeilen über die Terminspalten (an Koppeltagen eine Tagesspalte), Zeilen erst nach Stufe A im Modell. Verworfen: Bilanz je Kalenderwoche (Ferien zählten mit) und Bilanz Spiel für Spiel (braucht „spielt heute“ mit Big-M – HiGHS fand bei R11 195 bei Untergrenze 0). Gespeicherte Einteilungen ohne das Kriterium bekommen es am Ende von B (`Stufeneinteilung.AusText`). |
| 28.10.2026 | H/A-Bilanz: Fenster gleiten über den Übergang Hin-/Rückrunde (Frage Peter; bei „nur Rückrunde“ mit der festen Vorrunde). Abschnitt 14: einfacher Modus – `Planguete` (Maßstab Pflicht · Wünsche · Güte mit H/A als eine Gruppe), `Ligaschranke.Schnell`, `Schnellplaner` (Phase 1 A und B, Glätten, Rennen der Einteilungen mit Successive Halving), `andigen einfach`; `andigen bewerten` zeigt den Maßstab. |
| 29.10.2026 | Normaler Modus in der Oberfläche: drei Seiten (Dateien, Planung mit bewiesenen Grenzen und Problemen je Mannschaft, Ergebnis mit Kurz-Fazit), Wahl Normal/Experte bleibt erhalten, bester Plan als gemerkter Plan nur durch einen besseren ersetzt. |
| 29.10.2026 | Heim/Auswärts-Bilanz entfernt, Wechsel H/A zählt steigend (Zuschlag zur Anzahl, Kosten wie im Original); gemessen −22 % Güte in 6 Klassen. |
| 28.10.2026 | Versuche im einfachen Modus: Bilanz in B, Bilanz-Fenster mit 2 Spielen, CP-SAT als zweiter Löser (auch mit ganzem Plan je Schritt) – keiner besser; CP-SAT wieder entfernt, die Bilanz-Versuche bleiben als Schalter der Kommandozeile. Reihenmessung `andigen einfachreihe`. |
| 28.10.2026 | Einfacher Modus mitbestimmen: Beweisstand je Kriterium, Vorschläge mit Schwelle und Unterschieden, Stufen mit Wahl und Hebel (Toleranz je Stufe halbiert), Rennen mit gemeinsamer Grenze und Zeit nach Erfolg statt Successive Halving; Grenze als Fläche verworfen. |
| 28.10.2026 | Einfacher Modus steuerbar: `Massstab` (Gruppen mit Gewichten nach Auffälligkeit, Fokus, Bezug Grundplan), `Schnellsteuerung`, `Paretofront` (Grenze des Machbaren, Wippe `Senken`), Kandidaten je Gruppe (Fokus), gewichtetes C-Ziel der Teilneuplanung (`CGewicht`); H/A-Bilanz zählt steigend. Oberfläche als Wippe vorgemerkt. |
| 07.11.2026 | Versuch Automodus (Peter): `Schrankenvorrat` – Gedächtnis der Schranke, solange die Staffel offen ist (leer beim Öffnen einer Staffel und wenn sich Daten oder Optionen ändern; Programmeinstellung `versuch-szenarien`, Standard an). Schlüssel nach dem Sinn statt nach Spalten: festgehaltene Stufen als Mengen von Kriterien mit Obergrenze, Ziel als Menge von Kriterien – so gilt eine Rechnung auch für eine andere Einteilung. Bewiesenes wird übernommen (Kette, Kriterien einzeln); mit bewiesenem A und B der ganze Bericht samt nachgebesserten Varianten (Neustart sofort). Neben Stufe A je B-Kriterium das Szenario „A + Kriterium“ (Summe von A und ihm, auf einem Viertel der Kerne): A bleibt, wenn seine Grenze A + Kriterium bei bestem A erreicht – dann ist der Vorrang-Plan der beste der neuen Stufe A und kommt ins Gedächtnis (rückt das Kriterium nach A, ist Stufe A sofort bewiesen); ohne Nachteil nur, wenn auch B zusammen (Variante mit Vorrang) nicht über der Summe B liegt, sonst „B schlechter“; weniger heißt Tausch. Messung (anonymisierte Verbandsoberliga): erster Lauf 270 s, Neustart 0 s, Heimkoppel nach A: Stufe A 0,1 s, ganzer Lauf 229 s (B, Varianten, C rechnen neu). Erkenntnis: Für A ist fast jedes Kriterium einzeln ohne Nachteil; entscheidend ist B zusammen, und mehrere zugleich nach A sind ein neues Szenario. `andigen schranke --szenarien --nochmal [Einteilung]`. Noch ohne Oberfläche. |
| 08.11.2026 | Lücken der Schranke (Peter: „Jugend 19 Doppelrunde“ ohne Grenze): halbe Doppelrunde – je Paarung die Hälfte ihrer Spiele (`SpieleOderOhneTermin`, je fehlendem Spiel eine Spalte „ohne Termin“), je Richtung höchstens die nach den festen Spielen offenen; „dieselbe Richtung nicht in derselben Hälfte“ (`Paarungen`) ergibt je Richtung eins. `Abbilden` zählt je Gruppe statt nach dem ersten Spiel. Spieltage bei halber Doppelrunde vorerst unbekannt (der Spielzähler bildet zwei Spiele je Paarung nicht ab). Vorgabespiele auch bei Halbrunde, Vor- und Rückrunde; passen sie nicht zur Rundenplanung, nennt `Grund` die Paarung. Vereinsinterne Spiele am Anfang auch bei der Doppelrunde (je Runde trifft jede Mannschaft jede Vereinsmannschaft einmal; Modell = Bewertung, Test). Offen: Corona-Rückrunde (kein Modell), Abstand H/A bei Doppelrunde und bei Halb-/Vorrunde, Setzliste bei Doppelrunde, Abstand/Setzliste/Spieltage mit Vorgabespielen oder unvermeidbaren Spielen ohne Termin. |
| 08.11.2026 | B-Auswahl entfernt (Peter: der Automodus funktioniert gut, die Auswahl braucht es nicht): Dialog „B-Varianten“, Knöpfe in Kachel HiGHS und Kopfzeile der Stufe B, Festlegung (Spalte „Festgelegt“, Aufheben), `Variantenauswahl`, MCP-Werkzeuge `b_varianten`, `b_variante_festlegen`, `festlegung_aufheben`, Führungsschritt „B-Varianten prüfen“. Die Rechnung bleibt ganz: B-Varianten, A+B und Nachbessern gehen als Pläne an den Automodus (Messung 08.11.: R21 Arm „varianten“ C 188 statt 196 bei „grenzen“, in „komplett“ zwei Verbesserungen 182 → 177 beim Nachbessern). Bleibt auch: „Wenn das Kriterium Vorrang hat“ in der Qualitätsansicht und die Festlegung in der Engine (einfacher Modus). |
| 10.11.2026 | Normaler Modus neu: geführte Planung mit dem Automodus (sofort nach dem Öffnen, Einrichtung mit Vorschlägen), Schritte, Rat, Kriterien mit bewiesener Untergrenze, Erklärung mit Diagramm und betroffenen Spielen, „Verbessern“ als Grenze je Kriterium, Ergebnis mit Belegen; Schnellplaner-Oberfläche, Suchraum und Wichtigkeit entfernt. |
| 12.11.2026 | Heimkoppel „unbedingt“ (B) und „wenn möglich“ (neues Kriterium, C) im Automodus getrennt gezählt; Kostenoptimierung wie im Original. |
