# Projektwissen für die Arbeit mit Claude

Ergänzt `CLAUDE.md` (Regeln) um das, was sich in der Zusammenarbeit zwischen Peter und Claude angesammelt hat: wie wir
arbeiten, was Peter wichtig ist, wie die Kompaktspieltage gebaut sind und was offen ist. Stand: 25.10.2026 (Version 0.9.10).
Entscheidungen mit Begründung stehen ausführlich im [MIGRATIONSPLAN](MIGRATIONSPLAN.md); Änderungen für Anwender im
[CHANGELOG](../CHANGELOG.md).

## Arbeitsweise

- **Ablauf je Änderung:** verstehen → umsetzen (mit Tests) → bauen und testen → Peter prüft in der Oberfläche
  (oft mit Bildschirmfoto) → nachbessern → CHANGELOG/Anleitung → Commit nach grünem Build.
- **Rückmeldungen** kommen kurz, oft mit Bildschirmfoto. Erst die Ursache benennen, dann die Lösung; nichts als
  „funktioniert“ melden, was nicht gebaut und – wo möglich – geprüft ist.
- **Antworten** auf Deutsch, knapp; bei Fragen zur Gestaltung lieber einmal kurz nachfragen als groß umbauen.
- **Branches:** Gearbeitet wird auf Feature-Branches (derzeit `feature/highs-schranke`); Peter führt sie über Pull
  Requests auf GitHub nach `main` zusammen und pusht selbst.
- **Werkzeuge:** `bauen.cmd` (Build + Tests, Protokoll `build-log.txt`), `bildschirmfotos.cmd` (Bilder der Anleitung,
  Protokoll `bildschirmfotos-log.txt`), `anleitung.cmd` (PDF der Anleitung), `starten.cmd` (Programm starten), `abdeckung.cmd` (Testabdeckung).
- **Langsame/zeitabhängige Tests:** HiGHS- und Kompaktplaner-Tests (`KompaktplanerTests`, Sammlung `MessungenSammlung`)
  laufen seriell und hängen von der Rechnerlast ab. Zeitgrenzen nur erhöhen, wenn die Suche dann von selbst früher endet
  (vollständige 4er-Suche ja; HiGHS-Schritte mit Ausschluss-Schnitten nein – die rechnen ihren ganzen Zeitanteil).
  Lieber die Zusicherung robust machen.

## Was Peter wichtig ist (gelernte Vorlieben)

- Oberfläche ruhig und verständlich; Hinweise erst zeigen, wenn sie etwas bedeuten (z. B. keine Hinweise ohne Plan).
- Kompakt statt touch-optimiert (Andreas/Peter, 27.10.2026): Grundschrift 12, Bedienflächen 30–36 px, Zoom nur im Menü ☰
  im Kopf (und Strg + Mausrad/Plus/Minus/0). Nächster Schritt: Expertenmodus (heutige Oberfläche) und ein einfacher Modus
  für normale Klassenleiter; Seltenes hinter das Menü.
- Neue Kriterien oder Zählweisen, die das Original nicht hat, gehören nur in den Automodus (Peter, 27.10.2026): keine
  neue Kostenart, keine Gewichtung, die Kostenoptimierung bleibt wie im Original – zählen wie die Zusatzanzahlen
  (`KernPlan.ZusatzZaehlen`). Beispiele: Wechsel H/A zählt steigend (29.10.2026, Zuschlag `Wechselzuschlag`); Abstand
  H/A zählt die Gegner außerhalb des Solls (Ideal ± 2 Spiele, 28.11.2026, `HinRueckAusserhalb`, auch im HiGHS-Modell). Die
  Heim/Auswärts-Bilanz (27.10.) war ein Irrweg und ist entfernt: kein Stellvertreter für den Wechsel, in B schädlich; ohne
  sie und mit steigendem Wechsel −22 % Güte in 6 Klassen. Lehre: einen Stellvertreter erst messen, bevor er in B kommt.
- **Einfacher Modus (Peter, 28.10.2026):** nicht „der beste Plan“, sondern der beste für die gewählten Kriterien. Der
  Algorithmus sucht an der Grenze des Machbaren (dort senkt man nichts, ohne anderes zu erhöhen); der Klassenleiter lotet sie
  aus. Bewertung nach Gruppen statt A/B/C, Wünsche der Vereine nie opfern, Auffälligkeit zählt (mehrfach zu Hause > etwas
  schlechtere Verteilung). Oberfläche später anschaulich als „Wippe“ (Gruppe drücken → andere gehen hoch), Diagramme schnell
  einblendbar – keine Gruppen in Zeilen. MIGRATIONSPLAN Abschnitt 14.
- **Normaler Modus = Varianten zur Wahl (Peter, 15.11.2026; vorher 10.11. geführt Stufe für Stufe):** Der Klassenleiter
  plant ein- bis zweimal im Jahr; er soll in etwa 5 Minuten einen Plan haben und überzeugt sein, dass er seinen Wünschen
  entspricht. Keine Einrichtung nach dem Öffnen. Erst HiGHS, dann mehrere Läufe gleichzeitig; die Varianten stehen in einer
  Tabelle (Peter mag Tabellen lieber als Karten); danach je Kriterium „weniger“ (weiche Grenze in 5-%-Schritten, ohne Nachteil),
  Grenze weich/hart, wichtiger machen, länger rechnen; jeder Schritt ein Stand. Für den Klassenleiter keine internen Begriffe
  („herausfordern“) – Knöpfe sagen, was er davon hat („Weniger Wechselverletzungen“).
- **Normaler Modus = Rechnen, dann Bewertung mit Diagrammen (Peter, 23.11.2026):** Varianten-Tabelle und Weiterarbeiten
  entfallen; nach „Gut genug“, „Fertig“ oder dem Ende der Suche kommt gleich die Bewertung. Die Diagramme stehen dort groß;
  je Diagramm lassen sich seine Kriterien nachoptimieren („so lange, bis es mir gefällt“) – nur übernehmen, wenn das
  Kriterium wirklich weniger Verstöße hat (Muss und Soll nicht schlechter, Erreichtes bleibt als weiche Grenze).
  Jedes Kriterium wird begründet (bewiesen / ausgeschöpft / nur im Tausch / noch offen). Das Nachoptimieren Schritt für
  Schritt ist durch den Stern ersetzt (siehe unten).
- **Normaler Modus = Automodus (Peter, 26.11.2026):** Gemessen gleich lang war der Automodus besser als die Varianten-Läufe
  (Tausch, „weniger“, Kette); jetzt rechnet ein Automodus-Lauf mit HiGHS nebenher wie im Expertenmodus (Ruhen der Inseln
  für HiGHS, Zwischenpläne sofort einspielen – ohne beides blieb der normale Modus deutlich zurück). Messungen auf 2 Kernen
  streuen stark; vorher prüfen, dass kein alter testhost noch rechnet.
- **Abwägen im Stern (Peter, 25.11.2026; ersetzt Kacheln und „Der Reihe nach verbessern“):** Soll und Kann werden bisher nur innerhalb ihrer Kategorie verbessert
  (Stufenvergleich lexikografisch) – so sind sie scheinbar „optimal“. Der Beweis eines Soll-Kriteriums gilt nur für die Summe;
  als Muss gerechnet (die anderen Soll bleiben Soll) kann es besser werden. Muss wird nie abgewogen. Darstellung: ein
  Netzdiagramm, je Soll-/Kann-Kriterium eine Achse mit den Punkten ohne Nachteil · kleiner Preis (Soll +1, Kann +10 %) ·
  großer Preis (Soll +3, Kann +30 %) · bestenfalls; jeder Punkt ein gerechneter Plan (`Ligaschranke.Stern`, Suche mit der
  Teilneuplanung, Ziel zuerst das Kriterium, dann möglichst wenig Preis; HiGHS allein auf dem ganzen Modell kam in einer
  Minute nicht vom Plan weg). Die Rechnungen sind unabhängig und laufen gleichzeitig (kleine Rechner nacheinander, wichtigste
  zuerst). Keine Schieberegler: Man weiß nicht, wie weit es geht – das soll HiGHS rechnen. R21: ohne Nachteil geht fast nichts,
  mit Preis viel (3-Tage 9 → 4 für Soll +2). Die Bewertung entscheidet am Ende (Koppelwochenenden zählt das Modell noch um 1
  anders). Stern-Punkte prüft die Bewertung: nur, wenn das Kriterium wirklich besser und Muss nicht schlechter ist; „ohne
  Nachteil“ nur, wenn kein anderes Kriterium schlechter wird. Startpunkte der Soll-Achsen auch die HiGHS-Pläne „Muss +
  Kriterium“ (R21: parallele Spiele 3 → 1 nur so).
- **Kriterien sind im Automodus nicht fest** (Peter, 27.10.2026 – wichtigste Erkenntnis für den Automodus): Ein Kriterium
  geht nach B, wenn es sich dort (nahezu) auf 0 bringen lässt, ohne andere Kriterien zu kannibalisieren; sonst bleibt bzw.
  geht es nach C. Beispiel war die (inzwischen entfernte) H/A-Bilanz: in Klassen mit sehr vielen Koppelwünschen
  (Verbandsoberliga) kostete sie in B Sperrtermine (R21: 1 → 18). Nächster Schritt: dynamisches Hoch-/Herunterstufen im
  Automodus.
- Karten: gerade Linien (keine Bögen), Pfeilspitzen am Rand des Ziels, Ausgangshalle grün, Ziel in Linienfarbe,
  zweifarbige Pfeile aus zwei Hälften (nicht dicker als ein einfacher Pfeil), kurze Fahrten im Vordergrund mit hellem
  Rand, Namen nie abgeschnitten, Maßstab nur „N km“. Beschriftung im Kompaktmodus überall der volle Mannschaftsname
  (keine Orts- oder Kurznamen – in Hamburg hieße jeder Ort „Hamburg“); auf der Karte notfalls weiter weg mit
  Hinweislinie, sonst Nummer am Punkt und Name in einer Legende. Lage der Hallen nur aus PLZ (bzw. GPS): in Städten
  fallen Hallen mit gleicher PLZ zusammen – offen: Punkte je Halle, Fahrten zur tatsächlichen Halle, genauere Lage. Die Feinheiten (Abstände in Pixeln) stehen als Kommentare im
  `Kartenzeichner` – nicht ohne Rückfrage ändern.
- Raster: ★ Ausrichter, ● Gast, zentriert; Ring schwarz = Spitzenspieltag, blau = Abstiegsspieltag; Einzelbegegnung gelb.
- Druck für die Vereine: nur, was Vereine brauchen (keine Hinweise für die Staffelleitung wie „Halle verlegen“ oder
  Verstöße); jede Mannschaft genau eine Seite; großzügige Abstände.
- Gewichte der Kompaktplanung bleiben vorerst fest im Code (einstellbar erst auf Nachfrage, siehe MIGRATIONSPLAN 12).
- Signierung darf nichts kosten.

## Kompaktspieltage (Jugend, Halbrunde) – Kurzüberblick

- **Formen:** 4er-Spieltag (Ausrichter + Partner je gegen die zwei Gäste, 4 Spiele in 2 Runden), 3er-Spieltag (jeder
  gegen jeden), Einzelbegegnung (bei gerader Mannschaftszahl; unter der Woche bis 60 km).
- **Planung:** `Kompaktplaner`/`Kompaktlauf` (Engine). Gezielte Konstruktion als ganzzahlige Optimierung mit HiGHS
  (`Kompaktoptimierung`, `Ganzzahlmodell`); Portfolio paralleler Läufe mit verschiedenen Startwerten, der erste Beweis
  beendet die anderen; Zufallssuche liefert Startpunkte. Ohne HiGHS: vollständige 4er-Suche (`Viererbaum`) und Zufallssuche.
- **Punkte** (`Kompaktgesamt`, `Kompaktpunkte`): 10 je Verstoß, 15 je Mannschaft ohne 3er/4er-Heimspieltag (+2 ohne
  jedes Heimspiel), 3 je Dreier wenn reiner 4er-Plan möglich, 3 je fehlendem Spitzen-/Abstiegsspieltag (+0,5 früh),
  km-Punkte 10 · km/Bezug (Einzel-km doppelt), Stand, gemeinsamer Spieltag, gleich weite Fahrten.
- **Meldungen im Raster** (`Datenbearbeitung.Kompaktmeldungen`): Heim/Auswärts/Beides/Kann nicht → Heimtermin,
  Sperrtermin, Zeile „Nur Heim: …“ in der Bemerkung; Uhrzeit 00:00 = Standard (3er 10 Uhr, 4er 11 Uhr).
- **Gespeicherte Pläne** speichern das Spiellokal (Attribut `location`, nur wenn vorhanden); daran ist der Ausrichter
  beim 4er-Spieltag wieder erkennbar.
- **Export für click-TT:** Prüfung mit den Kompakt-Hinweisen; Spiellokal nur bei Spielen des Ausrichters
  (`Spiellokale.AmTag`); die Spiele der zweiten „Heimmannschaft“ verlegt die Staffelleitung in click-TT.
- **Druck** (`Kompaktdruck`): Raster mit Legende → Karte aller Fahrten mit km je Mannschaft → Spieltage → je Mannschaft
  eine Seite mit Karte ihrer Fahrten.
- **Testdaten:** echte Klassen nur in `Referenz/jugend` (privat). Öffentlich die erfundene Klasse
  `testdaten/kompakt/Jugend_19_Testliga_(HR).xml` (`python3 tools/kompaktklasse/erzeugen.py`).

## Anleitung

- Quelle `Doku/ANLEITUNG.md` (Kapitel 1–10; gegliedert nach den zwei Arten der Planung: 3.5 Gegenüberstellung,
  5 normale Runden, 6 Kompaktspieltage, 7–9 gemeinsam; Druck in 8.2), Bilder `Doku/Anleitung/Bilder`
  (01–34), PDF `Doku/Anleitung.pdf` (wird mit dem Programm ausgeliefert).
- Bilder neu: `bildschirmfotos.cmd` (Test `tests/AndiGenerator.UI.Tests/Bildschirmfotos.cs`; neue Bilder dort ergänzen).
- PDF neu: unter Windows `anleitung.cmd` (portables pandoc, Playwright für .NET mit Edge; Protokoll
  `anleitung-log.txt`), unter Linux pandoc + Node/Playwright – siehe `tools/anleitung/README.md`. Auf Peters Rechner
  gibt es weder pandoc noch Node noch WSL, deshalb der Windows-Weg.
- Nach Änderungen an der Oberfläche: betroffene Bilder neu erzeugen und ansehen (die übrigen zurücksetzen, weil die
  rechnenden Ansichten von Lauf zu Lauf leicht abweichen). Das PDF erst vor einem Pull Request neu erzeugen.

## Offene Punkte (Stand 24.10.2026)

- **HiGHS-Modellierung:** Was die Schranke nicht kennt oder nur gelockert zählt, steht in MIGRATIONSPLAN Abschnitt 11,
  „Offene Punkte der HiGHS-Modellierung“ (Stand 08.11.2026), mit Vorschlag für die Reihenfolge.
- **Vor 1.0 (Bestandsaufnahme 24.10.2026):** Abdeckung nach den neuen Tests 91,7 % der Zeilen des eigenen Codes (unter
  Linux gemessen, vorher 87,0 %; Domain 100 %, Rendering 97,6 %, Engine 92,9 %, Application 92,8 %, Persistence 92,6 %,
  Presentation 92,4 %, Import 88,4 %, UI 87,0 %). Offen:
  Ausnahmepfade der Oberfläche (AvaloniaOberflaeche, Fehlerbehandlung, Aktualisierung). `bildschirmfotos.cmd` zeigt
  jetzt alle Ansichten, Diagramme, Dialoge und Seiten der Spielplandaten (Bilder 01–58). Forschungscode ist entfernt (24.10.2026:
  `highsvergleich`, `neuplanen`, `turnier`, Forschungsoptionen, `Ligaschranke.Vergleich`, `Highsverfahren`,
  `TurniermeldungenCsv`, Vergleichsskripte). Bewusst geblieben: `Korrekturen` (Paritätstests), `Ligaschranke.Linie`
  (Automodus), `messen.cmd`/`optimieren.cmd`, `andigen schranke`; nur von Tests genutzt: `NachPlanDaten`,
  `GewichtungAendern`, `OptionenWeichenVomStandardAb`.

- Karte, zweiter Schritt: Punkte je Halle statt je Mannschaft, Fahrten zur tatsächlichen Halle des Spieltags (auch km),
  Hinweis bzw. genauere Lage, wenn Hallen mit gleicher PLZ zusammenfallen (Hamburg: Ritterstraße/Richardstraße).
- Kompaktspieltage: vor der Berechnung sagen, dass es ohne Verstöße nicht geht und warum (Mannschaften ohne Meldung
  bzw. ohne Heimtermin) – vorgeschlagen, noch nicht entschieden. Fortschritt steht bei großen Modellen noch 20–40 s still,
  bis HiGHS sich meldet.
- Neue Funktionen nach dem zweiten Blick auf die TT-Spielplan Engine (MIGRATIONSPLAN Abschnitt 10, Punkte 3–13), nach
  Nutzen: **Datencheck vor dem Start** (regelbasiert, je Mannschaft was knapp ist), **„Warum nicht besser?“** je Spiel,
  **Was-wäre-wenn für Meldungen** (welche Rückfrage beim Verein am meisten bringt), Spiel von Hand verschieben mit
  Live-Bewertung, Neuplanung mit wenig Änderungen, untere Schranke mit HiGHS, verschiedene gute Pläne zur Wahl,
  Fahrtstrecken im normalen Modus, Robustheit, mehrere Staffeln, Tour. Empfehlung: vorerst keine LLM-Anbindung im Programm; seit 25.10.2026 gibt es dafür den MCP-Server
  `andigen-mcp` (tools/AndiGenerator.Mcp, README dort): KI-Anwendungen steuern die Planung von außen, das Programm bleibt offline.
- Ideen aus dem Meinl-Generator (MIGRATIONSPLAN Abschnitt 13, M1–M11, 26.10.2026): vorn **Mindestspiele je Monat schnell
  eingeben** und **Meldungen dagegen prüfen**, dann **Verbandsprofile**; danach einstellbare Abstände (Hin-/Rückspiel in
  Tagen, Mindestabstand, Höchstpause, Serien), Sa+So, Koppeln verbieten, Mindestpause am selben Tag, Rundendaten
  verschieben. Meinl-Pläne lassen sich mit `andigen bewerten` direkt nach A · B · C einstufen.
- **Später: HTTV-Planungsart „nur Wechsel“ (Peter, 19.12.2026):** Im HTTV gibt es eine weitere Planungsart, bei der nur die
  Wechsel zwischen Mannschaften geplant werden: Es gibt nur „im Wechsel mit“ und „zusammen mit“, die Hallen werden nur bis zur
  Belegungsgrenze beplant, und die XML-Datei enthält dafür eine andere Art von Wünschen. Vor der Umsetzung eine solche Datei
  besorgen und ihr Format auswerten.
- **Nach dem Umzug des Projektverzeichnisses** (aus OneDrive nach `C:\Users\peter\source\repos\AndiGenerator\`)
  teilweise angehen: die Punkte aus MIGRATIONSPLAN Abschnitt 10 (3–13, s. o.) und **HiGHS als Ergänzung der Suche**
  (Abschnitt 11, O7 neu): untere Schranke für Stufe A, Startplan aus HiGHS, gezielte Reparatur als Suchplatz – zuerst
  als Python-Prototyp auf den Referenzstaffeln messen.
- Weitere Suchverfahren (MIGRATIONSPLAN 11, O9/O10): Tabu-Suche mit voller Nachbarschaft und Parallel Tempering,
  beide später ggf. auf der GPU (ILGPU) – erst als CPU-Prototyp messen. **Reihenfolge:** zuerst HiGHS-Schranke und
  -Startplan (O7 1–2) als Maßstab, parallel Datencheck; dann je nach Abstand O9, O7 3 bzw. O10.
- Gewichte der Kompaktplanung einstellbar – erst auf Nachfrage (MIGRATIONSPLAN 12).
- Idee: 6er-Spieltage (vier Mannschaften, jeder gegen jeden) bei gerader Mannschaftszahl (10/12) statt vieler
  Einzelbegegnungen – vorher klären, ob die Wettspielordnung drei Spiele am Tag erlaubt.
- Kompaktspieltage: Zeitwünsche aus den Bemerkungen, Routenplaner statt Luftlinie.
- Testabdeckung der Presentation-Schicht (Bearbeiten im Raster) könnte höher sein.
- Optional: Im Wunschtermin-Dialog „Standard“ statt 00:00 anzeigen.
- Optional: Langsame Planer-Tests als eigene Kategorie, damit `bauen.cmd` schneller ist.
