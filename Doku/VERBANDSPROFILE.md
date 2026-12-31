# Verbandsprofile – Kriterien je Verband

Grundlage für die Einstufung der Kriterien je Verband (Peter, 19.12.2026). Quelle für BTTV, BaTTV, DTTB, HTTV und TTVWH ist die Anleitung „Der clickTT-Spielplangenerator („Meinl-Generator“)“, Stand 12. Juni 2024. Dort ist ein Kriterium mit den Verbänden in Klammern markiert, für die es gilt; ein Kriterium ohne Markierung gilt für alle. Beim Start des Meinl-Generators wird der Landesverband gewählt; damit setzt er Voreinstellungen und schaltet Funktionen ein oder aus. Den RTTVR kennt der Meinl-Generator nicht; seine Regeln stehen unten aus Peters Angaben.

Die Einteilung in schwer und leicht ist die des Meinl-Generators. Ein Plan mit schweren Verletzungen ist dort für den Spielbetrieb ungeeignet, einer mit leichten verwendbar. Für unsere Einstufung entspricht schwer ungefähr A (bzw. Pflicht) und leicht B oder C; entschieden ist das noch nicht.

## Schwere Verletzungen

| Kriterium | Bedeutung | BTTV | BaTTV | DTTB | HTTV | TTVWH |
|---|---|:-:|:-:|:-:|:-:|:-:|
| Zu viele Spiele an einem Tag | Eine Mannschaft spielt mehr als einmal am Tag, ohne es als Heim- oder Auswärtskoppel gewünscht zu haben. Zählt auch, wenn die eingestellte Mindestpause zwischen Heim- und Auswärtsspiel unterschritten ist. | x | x | x | x | x |
| Fehlende Pflichtspiele | Eine Mannschaft hat kein Spiel an einem Pflichtspieltag oder zu wenige Spiele in einem Monat. Bei ungerader Mannschaftszahl darf höchstens eine Mannschaft spielfrei sein. | | x | x | x | |
| Ungleiche Spielzahl Vor-/Rückrunde | Eine Mannschaft hat in der Vorrunde mehr oder weniger Spiele als in der Rückrunde. | x | x | x | x | x |
| Gegner zweimal pro Runde | Zwei Mannschaften spielen in einer Runde mehr als einmal gegeneinander (in der Doppelrunde mehr als zweimal). | x | x | x | x | x |
| Zu viele gleichzeitige Heimspiele | Die Mannschaften eines Vereins haben gleichzeitig mehr Heimspiele, als die Halle zulässt. | x | x | | x | |
| Fehlende Heimkoppelspiele | Ein unbedingter Heimkoppelwunsch ist nicht erfüllt. | x | | x | | x |
| Zusammen/im Wechsel mit nicht erfüllt | Ein Wunsch „zusammen mit“ oder „im Wechsel mit“ (bei uns Nachbarmannschaften) ist nicht erfüllt. Lässt sich in den Einstellungen zur leichten Verletzung herabstufen. | | x | | x | |

## Leichte Verletzungen

| Kriterium | Bedeutung | BTTV | BaTTV | DTTB | HTTV | TTVWH |
|---|---|:-:|:-:|:-:|:-:|:-:|
| Unerwünschte Doppelspieltage | Eine Mannschaft spielt am selben Wochenende Samstag und Sonntag. | | | x | | x |
| Verwendete Ausweichspieltage | Eine Mannschaft spielt an einem ihrer Ausweichspieltage. | x | x | x | x | x |
| Nicht erfüllte Auswärtskoppelwünsche | Ein Auswärtskoppelwunsch ist nicht erfüllt. | x | | x | | x |
| Unausgeglichene Heimspielanzahl | Eine Mannschaft hat in der Hinrunde mehr oder weniger Heimspiele als in der Rückrunde. Über dem eingestellten Wert schwere Verletzung (0: gleich bzw. 5:4 bei ungerader Zahl, 2: höchstens zwei Unterschied). | x | x | x | x | x |
| Fehlende optionale Heimkoppelspiele | Ein optionaler Heimkoppelwunsch ist nicht erfüllt. | x | | x | | x |
| Hin- und Rückspiel zu eng | Zwischen Hin- und Rückspiel zweier Mannschaften liegen weniger als 90 Tage. | x | x | x | x | x |
| Schwestermannschaft spielt gleichzeitig | Zwei Mannschaften eines Vereins in derselben Staffel spielen am selben Tag (bei drei Mannschaften dürfen die erste und dritte). Das Programm zählt auch Mannschaften aus anderen Staffeln (25.12.2026). | x | x | | x | |
| Dicht gedrängte Spiele | Zwischen zwei Spielen einer Mannschaft liegen weniger als die eingestellten Tage (Standard 5) oder kein Wochenende. | x | x | x | x | x |
| Zu lange Spielpausen | Zwischen zwei Spielen einer Mannschaft liegen mehr als die eingestellten Tage (Standard 14). | x | x | x | x | x |
| Keine Heim-/Auswärtsabwechslung | Eine Mannschaft spielt nicht abwechselnd heim und auswärts. Bei der Einstellung „maximal 2“ zählen ...HAAH... als leicht, ...HAAAH... als schwer. | x | x | x | x | x |
| Kein kompletter letzter Spieltag | Mehr als eine Mannschaft ist einen Spieltag früher fertig. | x | x | x | x | x |
| Gerechtigkeitsstrafe | Je niedriger, desto gleichmäßiger sind die Verletzungen auf die Mannschaften verteilt. | x | x | x | x | x |

## Einstellungen mit Verbandsbezug

- **Vorhandene Spieltermine anderer Ligen ignorieren:** laut Anleitung nur BTTV; im Meinl-Generator ist die Einstellung auch beim HTTV und BaTTV wählbar (Screenshots 20. und 25.12.2026).
- **Jugendligen:** im BTTV werden Vor- und Rückrunde getrennt geplant (Kurzsaison September–Dezember bzw. Januar–April, bei wenigen Mannschaften als Doppelrunde; Saisonmitte voreingestellt 15.10. bis 15.03.).
- **Ohne Verbandsangabe, für alle:** Gewichtung der Kriterien per Regler, Koppelspiele verbieten trotz Wünschen, Mindestpause zwischen Heim- und Auswärtsspiel, Beginn und Ende der Runden, 60-km-Regel (einzelne Vereinsangaben außer Kraft setzen, was als Wochenende zählt), Mindestzahl Spiele je Monat bzw. Zweimonatsblock.
- Laut Anleitung hängen die verfügbaren erweiterten Einstellungen vom Verband ab; welche genau, sagt sie nicht.

## RTTVR (Rheinland/Rheinhessen)

Nicht im Meinl-Generator; Peters Angaben:

- Der letzte Spieltag der Rückrunde ist Pflichtspieltag (in der click-TT-Datei als `mandatoryDay`).
- Keine Mindestzahl Spiele pro Monat.
- Der Wechsel mit den Nachbarmannschaften ist wichtig.

Offen: Einstufung der Nachbarmannschaften (A oder B), ob Ungleich H/A Pflicht ist und welche der Lücken (Sperrtermine, Ungleich H/A, Spielrhythmus) für die Vereine ein echtes Problem ist.

## Voreinstellungen im Meinl-Generator je Verband

Aus Screenshots der erweiterten Einstellungen (Peter, 20.12.2026; Reiter Gewichtungen, Spielabstände, Minimalspiele). „Spannende Spiele nicht am Ende der Runde“ (BaTTV) entspricht unserer `Setzliste`: Mannschaften ähnlicher Stärke sollen am Ende der Runde gegeneinander spielen.

| Einstellung | DTTB | BTTV | BaTTV | HTTV | TTVWH |
|---|---|---|---|---|---|
| Minimalspiele | je Zweimonatsblock: Sep/Okt 3, Nov/Dez 3, Jan/Feb 3, Mär/Apr 3 | keine (kein Reiter) | je Monat: Sep 1, Okt 2, Nov 1, Dez 1, Jan 1, Feb 1, Mär 1, Apr 2 | je Zweimonatsblock: Sep/Okt 3, Nov/Dez 3, Jan/Feb 3, Mär/Apr 3 | keine (kein Reiter) |
| Mindesttage zwischen zwei Spielen | 5 | 5 | 5 | – (abgeschaltet, weil „Wochenende dazwischen“ gilt; Wert 5) |  5 |
| Maximaltage zwischen zwei Spielen | 14 | 14 | 21 | 14 |  14 |
| Wochenende zwischen zwei Spielen | nein | nein | nein | **ja** |  nein |
| Minimale Pause zwischen Heim- und Auswärtsspiel | 14 Stunden | 14 Stunden | 14 Stunden | 14 Stunden |  14 Stunden |
| Auswärts-/Heimkoppelspiele generell verbieten | nein / nein | nein / nein | – (keine Einstellung) | – (keine Einstellung) |  nein / nein |
| Ungleiche Heimspielanzahl, maximaler Unterschied | 0 | 0 | 0 | 0 |  0 |
| Maximal aufeinanderfolgende gleiche Spiele | 2 | 2 | 2 | 2 |  2 |
| Gewichtungen angeboten | unerwünschte Doppelspieltage, alternative Heimspieltage, Auswärtskoppel (mit „Spezialbehandlung“), ungleiche Heimspielanzahl, optionale Heimkoppel, Hin-/Rückspiel zu eng, dicht gedrängt, zu lange Pausen, H/A-Abwechslung, letzter Spieltag, Gerechtigkeit | Auswärtskoppel (mit „Spezialbehandlung“), ungleiche Heimspielanzahl, optionale Heimkoppel, Schwestermannschaft gleichzeitig, Hin-/Rückspiel zu eng, dicht gedrängt, zu lange Pausen, H/A-Abwechslung, letzter Spieltag, Gerechtigkeit (keine Doppelspieltage, keine alternativen Heimspieltage) | alternative Heimspieltage, ungleiche Heimspielanzahl, Hin-/Rückspiel zu eng, dicht gedrängt, zu lange Pausen, H/A-Abwechslung, letzter Spieltag, „Nichterfüllung von zusammen/im Wechsel mit ist leichter Verstoß“ (aus, also schwer), „Spannende Spiele nicht am Ende der Runde“, Gerechtigkeit (keine Koppel, keine Schwestermannschaften) | alternative Heimspieltage, ungleiche Heimspielanzahl, Hin-/Rückspiel zu eng, dicht gedrängt, zu lange Pausen, H/A-Abwechslung, letzter Spieltag, „Nichterfüllung von zusammen/im Wechsel mit ist leichter Verstoß“ (aus, also schwer), Gerechtigkeit (keine Koppel, keine Schwestermannschaften) |  unerwünschte Doppelspieltage, Auswärtskoppel (mit „Spezialbehandlung“), ungleiche Heimspielanzahl, optionale Heimkoppel, Hin-/Rückspiel zu eng, dicht gedrängt, zu lange Pausen, H/A-Abwechslung, letzter Spieltag, Gerechtigkeit (keine alternativen Heimspieltage, keine Schwestermannschaften) |
| 60-km-Regel | – | eigener Reiter, Wochenende voreingestellt Freitag bis Sonntag | – | – |  – |
| Weitere Reiter | – | – | „Vermutete Teamstärken“: Reihenfolge der Mannschaften nach Stärke (bei uns die Setzliste) | – („Termine aus anderen Ligen ignorieren“ wählbar, laut Anleitung nur BTTV) |  – |

„Zu viele Spiele an einem Tag“ zählt bei Meinl vor allem **Spiele auf Sperrterminen** (geklärt am 22.12.2026 mit sieben bewerteten Plänen der Verbandsliga, Konfiguration DTTB): Jeder Tag, an dem eine Mannschaft trotz Sperrtermin spielt, zählt 2; dazu kommt 1 je Mannschaft und Wochenende mit Auswärtsspielen am Samstag und am Sonntag, wenn diese Koppel nicht gewünscht ist (geklärt am 23.12.2026, trifft fünf Pläne der Verbandsoberliga genau: 0, 0, 1, 2 und 5). Zwei Auswärtsspiele zur selben Zeit zählt Meinl nicht, wenn die Auswärtskoppel gewünscht ist: Seine eigenen Pläne enthielten 3 (Verbandsoberliga) bzw. 6 (Verbandsliga Süd-West) solche Tage. Koppeln und die Mindestpause von 14 Stunden erklären die Zahl nicht. Sperrtermine sind bei Meinl also ein schwerer Verstoß, haben aber keine eigene Zeile.

„Keine Heim-/Auswärtsspielabwechslung“ zählt bei Meinl jeden Spieltag einer Mannschaft, der von derselben Art ist wie ihr voriger (Doppel an einem Tag zählen einmal; fünf Pläne vom 22. und 23.12.2026: auf höchstens 1 genau). Das ist strenger als unser Wechsel im Fenster.

„Fehlende unbedingte Heimkoppelspiele“ zählt bei Meinl die **fehlenden Heimspiele**, nicht die Tage (geklärt am 22.12.2026, trifft alle 11 bewerteten Pläne aus Verbandsliga Süd-West und Verbandsoberliga): An einem unbedingten Koppeltag ohne Heimspiel fehlen 2, mit nur einem Heimspiel 1. Nicht gezählt werden Tage ohne Heimspiel, soweit eine Mannschaft mehr Koppeltage meldet, als sie Heimspiele hat (Kirn: 7 Tage, 5 möglich; Dichtelbach: 7 Tage, 4 möglich). Ebenfalls nicht gezählt wird Niederhausen am 22.08.; vermutlich, weil dort außer Niederhausen und Trier-Olewig (beide mit Koppelwunsch) nur Wittlich spielen kann und sich die beiden Koppeln ausschließen. Unser Programm zählt Koppeln: Eine verfehlte Koppel ist bei uns 1, bei Meinl je nach Plan 1 oder 2.

### Umsetzung der Abstände

Umgesetzt am 20./21.12.2026 als Einstellungen der Staffel (Bereich „Abstände“), vorbelegt nach dem Verband: Mindesttage (Kriterium „Mindestabstand“, Meinl 5, RTTVR 4 wie bisher), „Wochenende dazwischen“ (HTTV) und die Mindestpause zwischen Heim- und Auswärtsspiel (Meinl 14 Stunden, RTTVR aus) als ungültiger Termin. Die Höchstpause (14 bzw. 21 Tage) deckt die Spielverteilung ab (Entscheidung oben).

### Umsetzung der Minimalspiele

Umgesetzt am 20.12.2026 (`Verbandsprofil.Mindestspielzeiten`, Einrichtungspunkt „Mindestspiele“). Bei uns als Pflichtspielzeiten (`Pflichtspielzeit`: von, bis, Anzahl): je Block ein Zeitraum vom ersten bis zum letzten Tag der beiden Monate, auf die Runden der Staffel begrenzt, mit der Mindestzahl des Verbands. Die Einrichtung zeigt sie zum Bestätigen; vorhandene Pflichtspielzeiten aus click-TT bleiben.

Seit dem 26.12.2026 (Peter) gibt es dafür keinen eigenen Punkt mehr: Das Verbandsprofil ist bei jedem Öffnen der erste Punkt der Einrichtung, mit Auswahlliste, und trägt die Mindestspiele selbst ein (`Datenbearbeitung.MindestspieleAnwenden`). Das Attribut `mindestspiele` am Knoten `plan` hält Verband und Zeiträume fest. So entfernt ein Wechsel genau diese, auch geänderte oder unvollständige; ältere Dateien ohne Vermerk werden am vollständigen Satz eines Verbands erkannt. Abstände des Profils stehen nicht mehr in den gespeicherten Optionen (`Plansitzung.OhneProfil`).

## Planung: Was ein Verbandsprofil festlegen muss

Stand 19.12.2026, noch nicht umgesetzt. Ein Verbandsprofil ist eine Voreinstellung; die Staffel kann sie wie bisher überstimmen (Expertenmodus). Es besteht aus drei Teilen:

1. **Einstufung je Kriterium:** A, B, C oder **aus** (neu). „Aus“ braucht es, weil Meinl manche Kriterien in einzelnen Verbänden gar nicht kennt (z. B. Heimkoppel im BaTTV und HTTV). Umgesetzt am 22.12.2026 ohne vierte Stufe: `Verbandsprofil.Unberuecksichtigt` setzt die Gewichtung der Kostenart für die Sitzung auf „nicht berücksichtigen“; Suche, HiGHS und Anzeige lassen sie dann weg. Gespeichert wird das nicht, damit es nach einem Wechsel des Verbands nicht hängen bleibt; eine eigene Gewichtung des Staffelleiters (nicht „normal“) geht vor.
2. **Reihenfolge** innerhalb der Stufen wie bei der `Stufeneinteilung`.
3. **Parameter** der Kriterien (unten), die bisher fest im Code stehen oder fehlen.

### Zuordnung Meinl → AndiGenerator.NET

| Meinl | bei uns | Stand |
|---|---|---|
| Zu viele Spiele an einem Tag | Gültigkeit des Plans (zwei Spiele am Tag nur als Koppel, Mindestabstand 3:30 h) | vorhanden, immer Pflicht |
| Ungleiche Spielzahl Vor-/Rückrunde, Gegner zweimal pro Runde | Aufbau des Plans (jede Paarung einmal je Runde) | vorhanden, kann nicht verletzt werden |
| Fehlende Pflichtspiele | `Pflichtspieltage` | vorhanden |
| Zu viele gleichzeitige Heimspiele | `Hallenbelegung` | vorhanden |
| Fehlende Heimkoppelspiele (unbedingt) | `Heimkoppel` | vorhanden |
| Fehlende optionale Heimkoppelspiele | `HeimkoppelWennMoeglich` | vorhanden |
| Nicht erfüllte Auswärtskoppelwünsche | `Auswaertskoppel` | vorhanden |
| Zusammen mit | `GleicheHeimtermine` | vorhanden (eigenes Verfahren, unten) |
| Im Wechsel mit | `GleicheHeimtermine` | vorhanden (eigenes Verfahren, unten) |
| Schwestermannschaft spielt gleichzeitig | `ParalleleSpiele` | vorhanden; Meinl erlaubt 1. und 3. am selben Tag, wir zählen nur direkte Nachbarn – passt |
| Verwendete Ausweichspieltage | `Ausweichtermine` | vorhanden |
| Unausgeglichene Heimspielanzahl | `UngleichHeimAuswaerts` | vorhanden; es gilt unsere Regel ohne Toleranz (Peter, 19.12.2026) |
| Keine Heim-/Auswärtsabwechslung | `WechselFenster`, `WechselSerie` | vorhanden |
| Dicht gedrängte Spiele | `DreiTageAbstand`, `ZweiSpieleProWoche` | teilweise: fester Abstand 3 Tage statt einstellbar (Meinl 5), „kein Wochenende dazwischen“ (umgesetzt als „höchstens ein Spiel je Woche“) |
| Unerwünschte Doppelspieltage Sa+So | `DreiTageAbstand` zählt Sa+So mit | teilweise; Meinl zählt nur Mannschaften mit `noDoubleDays="true"` (22.12.2026: bei sechs bewerteten Plänen der Verbandsliga, Konfiguration DTTB, genau so), wir lesen es bisher nur für die Heimkoppel |
| Zu lange Spielpausen | `Spielverteilung` | vorhanden (Peter, 19.12.2026: kein eigenes Kriterium) |
| Hin- und Rückspiel zu eng (< 90 Tage) | `AbstandHeimAuswaerts` | vorhanden (Peter, 19.12.2026: kein eigenes Kriterium) |
| Kein kompletter letzter Spieltag | `LetzterSpieltagLaenge`, `LetzterSpieltagUeberlappung` | vorhanden (nur Kosten) |
| Gerechtigkeitsstrafe | – (Gewichte je Mannschaft) | nicht geplant |
| – | `Sperrtermine`, `SperrtermineViele`, `SechzigKilometerRegel`, `Setzliste`, `Spielverteilung`, `VereinsinterneSpieleAmAnfang`, Spieltaglänge/-überlappung | nur bei uns (Sperrtermine sind bei Meinl fest, ohne eigene Zeile) |

### Parameter, die ein Profil setzen muss

| Parameter | Meinl-Standard | heute bei uns | RTTVR |
|---|---|---|---|
| Mindestabstand zweier Spiele in Tagen (dicht gedrängt) | 5 | fest 3 (`DreiTageAbstand`) | offen |
| Zwischen zwei Spielen ein Wochenende | ja | nein | offen |
| Längste Heim- oder Auswärtsserie ohne schwere Verletzung | 2 | Wechselregel streng/Fenster | wie heute |
| Mindestspiele je Monat bzw. Zweimonatsblock | je Staffel | aus den `mandatoryGameDays` | keine |
| Pflichtspieltag | aus click-TT | aus click-TT (`mandatoryDay`) | letzter Spieltag der Rückrunde |
| Termine anderer Ligen bei der Hallenbelegung beachten | ja (BTTV abschaltbar) | ja | ja |
| „Im Wechsel/zusammen mit“ als Pflicht oder Wunsch | Pflicht (BaTTV, HTTV), abschaltbar | Wunsch | offen |

### Vorschlag der Einstufung je Verband

Aus der Meinl-Einteilung abgeleitet (schwer → A, leicht → B oder C, nicht markiert → aus); RTTVR ist die heutige Standardeinteilung. Umgesetzt am 20.12.2026 in `Verbandsprofil.Einteilung` mit zwei Abweichungen: Die Hallenbelegung steht bei allen Verbänden in A, und die Pflichtspieltage zählen bei BTTV und TTVWH hinten in C statt gar nicht (sie zählen nur, wenn welche eingetragen sind, und dürfen dann nicht stillschweigend wegfallen). „aus“ zählt seit dem 22.12.2026 wirklich nicht mehr. Ausweichtermine sind bei BTTV und TTVWH aus, weil Meinl dort keine alternativen Heimspieltage anbietet (Screenshots 20.12.2026).

| Kriterium | RTTVR | BTTV | BaTTV | DTTB | HTTV | TTVWH |
|---|:-:|:-:|:-:|:-:|:-:|:-:|
| Pflichtspieltage | A | C | A | A | A | C |
| Hallenbelegung | A | A | A | A | A | A |
| Heimkoppel (unbedingt) | B | A | aus | A | aus | A |
| Heimkoppel wenn möglich (beim „Besten Plan“ erst nach den übrigen Koppeln, 28.12.2026) | C | B | aus | B | aus | B |
| Auswärtskoppel | A | B | aus | B | aus | B |
| Gleiche Heimtermine / im Wechsel mit | C | aus | A | aus | A | aus |
| Parallele Spiele (bei Koppeln erst nach ihnen, 25.12.2026; beim „Besten Plan“ außer beim RTTVR immer nach langen Serien und engen Spielen, 28.12.2026; „aus“ lässt sich seit dem 27.12.2026 auf B stellen) | B | B | aus | aus | aus | aus |
| Sperrtermine (wenige / viele) | A / B | A / A | A / A | A / A | A / A | A / A |
| Ausweichtermine (beim „Besten Plan“ von BaTTV, DTTB und HTTV nach langen Serien und engen Spielen: einer je Mannschaft kostet wenig, jeder weitere viel, 28.12.2026) | B | aus | B | B | B | aus |
| Ungleich H/A | C | B | B | B | B | B |
| Heim-/Auswärtswechsel | C | C | C | C | C | C |
| Dicht gedrängt (Mindestabstand) | C | B | B | B | B | B |
| Doppelspieltag Sa+So trotz Ausschluss (zählt beim Mindestabstand) | C | B | B | B | B | B |
| Spielverteilung (auch zu lange Pausen) | C | C | C | C | C | C |
| Abstand H/A (auch Hin-/Rückspiel zu eng) | C | C | C | C | C | C |
| Letzter Spieltag komplett | C | C | C | C | C | C |

Pläne zur Wahl: Nur beim RTTVR steht im Plan „Heim und Auswärts im Wechsel“ der Wechsel vor den Koppeln (`Verbandsprofil.WechselVorKoppeln`, Peter, 26.12.2026); bei allen anderen Verbänden gehen die Koppeln auch dort vor.

Anmerkungen: Sperrtermine stehen bei Meinl nicht als Zeile; dort zählen sie als „zu viele Spiele an einem Tag“ (schwer) und stehen deshalb seit dem 25.12.2026 bei allen Meinl-Verbänden ganz in A. Die Hallenbelegung prüft Meinl bei DTTB und TTVWH nicht; da click-TT die Hallen trotzdem liefert, bleibt sie dort in A.

## Vergleich mit Meinl: derselbe Plan in allen fünf Konfigurationen (Peter, 25.12.2026)

Ein Plan der Verbandsliga Süd-West, in Meinl nacheinander mit jeder Konfiguration bewertet; Verstöße Meinl / wir, „–“ heißt, dass Meinl das Kriterium dort nicht hat.

| | BTTV | BaTTV | DTTB | HTTV | TTVWH |
|---|---|---|---|---|---|
| Strafpunkte Meinl | 1.816.932 | 2.524.785 | 1.705.706 | 1.973.842 | 1.930.657 |
| Fehlende Pflichtspiele | – | 10 / 12 | 2 / 2 | 2 / 2 | – |
| Unbedingte Heimkoppeln | 2 / 2 | – | 2 / 2 | – | 2 / 2 |
| Auswärtskoppeln | 9 / 9 | – | 9 / 9 | – | 9 / 9 |
| Schwestermannschaft gleichzeitig | 48 / 54 | 48 / 54 | – | 48 / 54 | – |
| Dicht gedrängte Spiele | 7 / 5 | 7 / 5 | 7 / 5 | 7 / 8 | 7 / 5 |

Die geprüften Kriterien stimmen mit den Profilen überein. Der Heim-/Auswärtswechsel ist überall schwer, wenn es Serien ab drei Spielen gibt. Offen: Punkte je Verstoß außerhalb des DTTB (dafür fehlen die Verstoßlisten) und die Ursache der 2 „zu vielen Spiele an einem Tag“. „Zusammen mit“ braucht eine Staffel aus dem HTTV oder BaTTV.

## Eigenes Verfahren: „zusammen mit“ und „im Wechsel mit“ (Peter, 25.12.2026)

Im HTTV planen Staffeln nach zwei Wünschen: `<together>` und `<avoid>` an der Mannschaft in der click-TT-Datei. Koppeln und andere Wünsche gibt es dort nicht. Das Verfahren gilt immer für die ganze Staffel (Peter); erkannt wird es an diesen Wünschen (`Verbandsprofil.NachVereinswuenschen`), abwählbar in der Einrichtung.

- **Zusammen mit:** Verstoß ist ein Heimtag der anderen Mannschaft ohne eigenes Heimspiel. Eigene Heimspiele ohne sie zählen nicht. So zählt Meinl in den gerechneten Plänen.
- **Im Wechsel mit, andere Staffel:** Verstoß ist ein Tag, an dem beide Heimspiel haben. Gemeinsam auswärts ist erlaubt.
- **Im Wechsel mit, dieselbe Staffel:** Verstoß ist jeder Tag, an dem beide spielen, daheim oder auswärts, außer gegeneinander. So zählt Meinl; geprüft an vier Plänen einer Kreisliga (4, 13, 1 und 1 Verstöße).
- **Beweis:** Der Löser prüft zuerst, ob die Pflicht ganz ohne Verstoß geht (`Ligaschranke`, höchstens 60 s), und senkt in diesem Verfahren auch Mindestabstand, Serien und Feinschliff.
- Spielt die andere Mannschaft in derselben Staffel, zählen ihre geplanten Spiele. Hat sie noch keine Spiele, lässt sich der Wunsch nicht prüfen (`Vereinswunschpruefung`).
- `mandatoryGameDaysOnly="true"`: Die Mannschaft spielt nur an den Wochentagen, die `mandatoryGameDays` nennt (z. B. Sa und So); die übrigen Heimtermine der Staffel sind für sie Sperrtermine.

| Stufe | Kriterien |
|---|---|
| A | vereinsinterne Spiele am Anfang, Hallenbelegung, Pflichtspieltage, zusammen/im Wechsel mit, Sperrtermine (alle) |
| B | Ausweichtermine, Ungleich H/A, Mindestabstand (HTTV: höchstens ein Spiel je Woche) |
| C | lange Serien, Wechsel, Pausen, Hin-/Rückspiel, Schlussspieltag (B und C zählen zusammen, siehe unten) |
| aus | Koppeln, parallele Spiele |

### Wertung wie Meinl

Peter, 25.12.2026: In diesem Verfahren soll die Bewertung dieselbe sein wie im Meinl-Generator; es ist ein Angebot für andere Verbände, der RTTVR nutzt es nicht. Die Pflicht (A) geht weiter vor. Danach zählen B und C zusammen, jeder Verstoß mit Meinls Preis (`Meinlwertung`, gespeichert als `M:Ja` an der Einteilung). Dazu gibt es nur einen Plan zur Wahl. Alle anderen Profile bleiben, wie sie sind.

| Verstoß | Punkte | in der Suche | Zählung |
|---|---|---|---|
| Zusammen/im Wechsel mit | 34.783 | Pflicht | je Tag |
| Ausweichtermin | 3.704 | 30 | je Heimspiel; beim Bewerten eines vorhandenen Plans zählt Meinl keine |
| Kein Spiel in der letzten Woche | 1.235 | 10 | je Runde und Mannschaft, für die ganze Staffel (nicht bei der Gerechtigkeit); bei ungerader Mannschaftszahl eine je Runde weniger |
| Hin- und Rückspiel zu nah | 988 | 8 | je Paarung unter der Zeit vom ersten Heimtermin bis zum Rückrundenbeginn minus 7 Tage (belegt: bei 90 Tagen zählen 78 und nicht 83, bei 96 Tagen 85 und nicht 90, bei 101 Tagen 93 und nicht 94), je zur Hälfte bei beiden |
| Zwei gleiche Spiele in Folge | 494 | 4 | über die ganze Saison, auch zwischen den Runden |
| Pause | 124 | 1 | je Tag über 14, je Runde |
| Zwei Spiele in einer Woche | 1.235 × (12 − Tage) | 100 | bei 2 Tagen 12.350, bei 5 Tagen 8.645 |
| Serie ab drei gleichen Spielen | etwa 121.000 | 980 | geschätzt aus einem Plan |
| Ungleiche Heimspielzahl | unbekannt | 280 | angenommen |
| Schwestermannschaft gleichzeitig | 0 | – | |
| Gerechtigkeit | halbe Standardabweichung der Punkte je Mannschaft | ebenso | |

Geprüft an dreizehn Plänen aus drei Klassen. Genau gleich (auf höchstens 1 Punkt): 137.926, 78.946, 77.270, 77.688, 71.715, 76.486, 80.356; bei einem Plan mit zu engen Spielen 94.422. Offen: In zwei Plänen der 2. Kreisklasse zählt Meinl zusätzliche Pausen (81 bzw. 2 × 49 Tage) bei Mannschaften mit 56 Tagen Winterpause, in anderen Plänen dieselbe Winterpause nicht; in einem Plan der Kreisliga beim letzten Spieltag 8 statt 10 Mannschaften.

Abstände und Mindestspiele sind in diesem Verfahren immer die des HTTV, auch wenn ein anderer Verband gewählt ist (`Verbandsprofil.Wirksam`). Mit denen des RTTVR kam in der Bezirksliga ein Plan mit 94.422 statt 76.486 Punkten heraus.

**Dicht gedrängte Spiele im HTTV** (25.12.2026): Meinls „Wochenende dazwischen“ zählt zwei Spiele in derselben Kalenderwoche (Montag bis Sonntag), also auch Freitag und Sonntag; Sonntag und der Samstag danach zählen nicht. `Abstandsregel` zählt jetzt genauso, dazu wie bisher Sonntag und Montag danach (bei Meinl nicht geprüft).

## Entscheidung: keine neuen Kriterien

Peter, 19.12.2026: Wir brauchen keine weiteren Kriterien. Zu lange Spielpausen deckt die `Spielverteilung` ab, Hin- und Rückspiel zu eng der `AbstandHeimAuswaerts`. Das gilt für alle Verbände: Wo Meinl zu lange Pausen oder zu enge Hin- und Rückspiele zählt, zählen im Profil dieses Verbands unsere Kriterien `Spielverteilung` bzw. `AbstandHeimAuswaerts` (Peter, 19.12.2026). Gerechtigkeit kommt nicht als Kriterium dazu; „im Wechsel mit“ zählt seit dem 25.12.2026 im eigenen Verfahren unter `GleicheHeimtermine`. Ein Profil setzt nur Stufen, Reihenfolge und die Parameter oben (Mindestabstand und Wochenende bei dicht gedrängten Spielen, Mindestspiele je Monat, Pflicht oder Wunsch bei „zusammen mit“).

## ToDo

- Ein Plan mit „zusammen/im Wechsel mit“ aus dem BaTTV.

## Preise des Meinl-Generators im BaTTV (27.12.2026)

Ermittelt aus elf bewerteten Plänen einer 4. Kreisklasse, auf rund 80 Punkte genau: dieselben Preise wie im HTTV (`Meinlwertung`), aber eine Pause zählt erst ab 21 statt 14 Tagen, und enge Spiele kosten 1.235 × (5 − Tage) statt 1.235 × (12 − Tage). Ein fehlendes Pflichtspiel kostet 69.566 Punkte. Parallele Spiele der Nachbarmannschaft zählt Meinl im BaTTV, sie kosten aber keine Punkte. Deshalb sind sie bei BaTTV und HTTV mit Meinls Wertung aus.

`andigen probelauf --verband battv --wertung meinl` sucht nach der Pflicht nur mit diesen Preisen (Einteilung mit `M:21`). Ziel (Peter, 27.12.2026): alle Verbände außer RTTVR so bewerten. Der DTTB kam am 28.12.2026 dazu, BTTV und TTVWH ebenfalls.

Ergebnis (8 Minuten je Lauf, 27.12.2026, von Meinl bewertet): 168.900, 170.954 und 174.871 Punkte; Meinls eigener Plan hat 174.119. Danach geändert: Zu enge Spiele kosten in der Suche beim Mindestabstand 15 statt 100 (gemessen an einem Tag Pause), näher an Meinls Preis; je drei Läufe zu 2,5 Minuten auf einem Kern ergaben 174.300 bis 176.700 statt 179.200 bis 185.600. Im HTTV (höchstens ein Spiel je Woche) bleibt es bei 100.

Drei weitere Läufe mit dem Preis 15 (8 Minuten, von uns gerechnet): 170.693, 170.443 und 170.772; Meinl kam bei längerem Rechnen auf etwas über 171.000 (Peter, 27.12.2026). Weil 15 je Spiel nur ungefähr stimmt, wurden Meinls Punkte im Lauf manchmal wieder schlechter. Seitdem rechnen Abkühlsuche und CP-SAT im Testprogramm mit 10 × (5 − Tage), genau wie Meinl.

Umgesetzt am 28.12.2026: Diese Wertung gilt im Programm bei allen Verbänden außer dem RTTVR, wenn „Zum Vergleich: werten wie der Meinl-Generator“ gewählt ist (`Verbandsprofil.Gewaehlt`); vorausgewählt ist „Bester Plan“ (Peter, 28.12.2026). Gemessen in der 4. Kreisklasse mit dem genauen Preis, 8 Minuten auf 12 Kernen: 170.320, 169.733 und 168.647 Punkte (`andigen taeler`, von uns gerechnet). Auf zwei Kernen, je 4 Minuten, war die Suche des Programms mit nur einem Plan etwa so gut (172.081, 175.796) wie die Suche mit vielen Tälern (174.664, 170.933).

## Meinls Preise: ein Maßstab je Verband und Klasse (28.12.2026)

Aus einer Verstoßliste (4. Kreisklasse, Konfiguration DTTB), 19 Zeilen mit Strafpunkten aus vier Klassen (DTTB), elf Plänen des BaTTV, fünf Zeilen des TTVWH und vier des BTTV (dazu Verstoßlisten beider Verbände). Leichte Verstöße haben überall dasselbe Verhältnis; die Einheit ist 100.000 / (1 + S). Jeder Preis wird aufgerundet. Damit gehen alle 39 Pläne auf den Punkt genau auf (`Meinlmassstab`).

| | S | Einheit | Pause je Tag | Wechsel | Hin/Rück | Enge Spiele je Tag, letzte Woche | Ausweichtermin | Auswärtskoppel | Lange Serie |
|---|---|---|---|---|---|---|---|---|---|
| Gewicht | | 1 | 0,1 | 2 × 0,2 | 0,8 | 1 | 3 | 50 | 500 × 0,2 |
| BTTV ohne Koppeltermine, BaTTV, HTTV | 80 | 1.234,6 | 124 | 494 | 988 | 1.235 | 3.704 (BTTV 0) | – | 123.500 |
| BTTV mit Koppelterminen | 130 | 763,4 | 77 | 306 | 611 | 764 | 0 | 38.170 | 76.500 |
| TTVWH ohne Koppeltermine | 70 | 1.408,5 | 141 | 564 | 1.127 | 1.409 | 0 | – | 141.000 |
| TTVWH mit Koppelterminen | 120 | 826,4 | 83 | 332 | 662 | 827 | 0 | 41.330 | 83.000 |
| DTTB ohne Koppeltermine | 100 | 990,1 | 100 | 398 | 793 | 991 | 2.971 | – | 99.500 |
| DTTB mit Koppelterminen | 150 | 662,3 | 67 | 266 | 530 | 663 | 1.987 | 33.120 | 66.500 |

- **Feste Preise in DTTB und TTVWH:** zu viele Spiele an einem Tag 80.000, fehlendes Pflichtspiel 80.000, unbedingte Heimkoppel 60.000 je fehlendem Heimspiel. **Im BTTV:** 66.667, 66.667 und 50.000.
- **Schwestermannschaft** am selben Tag: nur im BTTV, zwei Einheiten (2.470). Unerwünschter Doppelspieltag eine Einheit, im BTTV keine (bei uns nicht gezählt), optionale Heimkoppel eine Einheit.
- **Auswärtskoppeln** zählt Meinl auch halb (DTTB 16.560, BTTV 19.085); seine Anzeige rundet das weg.
- **Lange Serie:** Es zählt nur das erste Spiel eines Tages. Ist es von derselben Art wie die beiden Spiele davor, kostet es eine Serie. Nach zwei Heimspielen an einem Tag also schon das nächste Heimspiel, ein Heimspiel vor einem solchen Tag nicht. Geprüft an fünf Plänen der Verbandsoberliga (0, 1, 21, 24 und 24 Serien).
- **Enge Spiele** zählen je Paar von Spielen an zwei aufeinander folgenden Spieltagen, bei einem Doppel also zweimal.
- **Auswärts am Samstag und am Sonntag** ohne Koppelwunsch: zusätzlich einmal „zu viele Spiele an einem Tag“ (in der Suche 120 Einheiten).

Eine gewünschte Auswärtskoppel über zwei Tage zählt weder als enges Spiel noch als Wechsel.

Unsere vier von Meinl bewerteten Pläne der Verbandsoberliga: 1.650.564, 1.915.403, 1.776.331 und 527.493 Punkte, von uns gerechnet 1.646.161, 1.913.871, 1.774.028 und 529.605. Der Plan der 4. Kreisklasse mit dem BTTV genau: 165.520.

Bekannte Abweichungen: Die Zahl der offenen Auswärtskoppeln kann bei Plänen mit vielen offenen höher sein als bei Meinl (sein eigener Plan 11 statt 7, deshalb 738.914 statt 671.452 Punkte). Spielt nur ein Paar in der letzten Woche, zählt Meinl die beiden statt aller übrigen Mannschaften (Preis je zwei Einheiten).
