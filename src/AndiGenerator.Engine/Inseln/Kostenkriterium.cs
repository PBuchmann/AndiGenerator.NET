// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Kriterium des Automodus (MIGRATIONSPLAN Abschnitt 11): die 16 Mannschafts-Kostenarten in derselben Reihenfolge
/// wie <see cref="Domain.Optionen.MannschaftsKostenart"/>, dazu die Kostenarten des ganzen Plans. Zuletzt
/// <see cref="HeimkoppelWennMoeglich"/>: Die Kostenart Heimkoppel teilt sich im Automodus in „unbedingt“
/// (<see cref="Heimkoppel"/>) und „wenn möglich“ (Peter, 12.11.2026); dann <see cref="WechselFenster"/> (Peter, 01.12.2026) und <see cref="SperrtermineViele"/> (Peter, 15.12.2026).
/// </summary>
public enum Kostenkriterium
{
    /// <summary>Hallenbelegung.</summary>
    Hallenbelegung,

    /// <summary>Parallele Spiele mit Nachbarmannschaften.</summary>
    ParalleleSpiele,

    /// <summary>Gleiche Heimtermine erzwingen.</summary>
    GleicheHeimtermine,

    /// <summary>Sperrtermine (seit 15.12.2026 nur von Mannschaften mit wenigen, <see cref="Sperrterminregel"/>).</summary>
    Sperrtermine,

    /// <summary>Ausweichtermine.</summary>
    Ausweichtermine,

    /// <summary>60-km-Regel.</summary>
    SechzigKilometerRegel,

    /// <summary>3-Tage-Abstand.</summary>
    DreiTageAbstand,

    /// <summary>2 Spiele pro Woche.</summary>
    ZweiSpieleProWoche,

    /// <summary>Spielverteilung.</summary>
    Spielverteilung,

    /// <summary>
    /// Heim-Koppeltermine und Doppelspieltage, die click-TT als „unbedingt“ meldet (<c>coupleGame="hard"</c>); im Original (Kosten)
    /// alle Heimkoppel.
    /// </summary>
    Heimkoppel,

    /// <summary>Auswärtskoppel.</summary>
    Auswaertskoppel,

    /// <summary>Ungleich Heim/Auswärts.</summary>
    UngleichHeimAuswaerts,

    /// <summary>Wechsel Heim/Auswärts.</summary>
    WechselHeimAuswaerts,

    /// <summary>Abstand Heim/Auswärts.</summary>
    AbstandHeimAuswaerts,

    /// <summary>Setzliste.</summary>
    Setzliste,

    /// <summary>Pflichtspieltage.</summary>
    Pflichtspieltage,

    /// <summary>Vereinsinterne Spiele am Anfang (ganzer Plan; Anzahl 1, wenn verletzt).</summary>
    VereinsinterneSpieleAmAnfang,

    /// <summary>Länge der Spieltage (ganzer Plan, nur Kosten).</summary>
    Spieltaglaenge,

    /// <summary>Überlappung der Spieltage (ganzer Plan, nur Kosten).</summary>
    Spieltagueberlappung,

    /// <summary>Länge des letzten Spieltags (ganzer Plan, nur Kosten).</summary>
    LetzterSpieltagLaenge,

    /// <summary>Überlappung des letzten Spieltags (ganzer Plan, nur Kosten).</summary>
    LetzterSpieltagUeberlappung,

    /// <summary>
    /// Heim-Koppeltermine und Doppelspieltage „wenn möglich“ (<c>coupleGame="soft"</c>; nur Automodus, Peter, 12.11.2026): wie
    /// <see cref="Heimkoppel"/> je Mannschaft gezählt, gesteuert über dasselbe Gewicht der Kostenart Heimkoppel.
    /// </summary>
    HeimkoppelWennMoeglich,

    /// <summary>
    /// Heim/Auswärts-Wechsel im Fenster (nur Automodus, Peter, 01.12.2026; ersetzt in den Stufen den Wechsel H/A und die
    /// „Serie über 3“ vom 30.11.2026, gespeichert noch als <c>LangeSerie</c> lesbar): Heimtermine +1, Auswärtstermine −1, je Woche
    /// der Überschuss über 1 im schlechtesten Fenster von höchstens fünf Kalenderwochen, das mit ihr endet (<c>KernPlan.WechselFenster</c>);
    /// gesteuert über das Gewicht von Wechsel H/A. Seit 14.12.2026 zählt es nach der <see cref="Wechselregel"/>: in einfachen Klassen
    /// streng 1:1 (wie der Wechsel H/A, steigend), sonst im Fenster.
    /// </summary>
    WechselFenster,

    /// <summary>
    /// Sperrtermine von Mannschaften mit vielen Sperrterminen (Peter, 15.12.2026, <see cref="Sperrterminregel"/>): Sie zählen als
    /// Wunsch (Standard B), die übrigen als Pflicht (<see cref="Sperrtermine"/>, Standard A); gesteuert über das Gewicht der
    /// Kostenart Sperrtermine.
    /// </summary>
    SperrtermineViele,

    /// <summary>
    /// Lange Heim- oder Auswärtsserien (Peter, 16.12.2026): der Serienzuschlag der Fensterregel als eigenes Kriterium – in der
    /// Folge der Wochen mit Spiel kostet jede reine Heim- bzw. Auswärtswoche ab der vierten in Folge ihre Länge minus 3
    /// (<c>KernPlan.WechselSerie</c>). So kann es höher stehen als der übrige <see cref="WechselFenster"/> (Standard: direkt
    /// dahinter); gesteuert über das Gewicht von Wechsel H/A. Bei der strengen <see cref="Wechselregel"/>
    /// zählt sie ab dem dritten Heim- oder Auswärtsspiel in Folge (Peter, 23.12.2026).
    /// </summary>
    WechselSerie,
}
