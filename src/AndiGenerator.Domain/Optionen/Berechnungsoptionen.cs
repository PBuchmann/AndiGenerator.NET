// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Domain.Optionen;

/// <summary>
/// Einstellungen einer Staffel (Original <c>TCalculateOptions</c>, Datei <c>AndiGenerator.options</c>).
/// </summary>
/// <param name="FreitagZaehltZumWochenende">Attribut <c>friday-is-part-of-weekend</c> (60-km-Regel), Standard <c>true</c>.</param>
/// <param name="Spieltag">Plan-Kostenart „Länge Spieltage“ (<c>gameday</c>).</param>
/// <param name="SpieltagUeberlappung">Plan-Kostenart „Überlappung Spieltage“ (<c>gameday-overlapp</c>).</param>
/// <param name="LetzterSpieltag">Plan-Kostenart „Länge letzter Spieltag“ (<c>last-gameday</c>).</param>
/// <param name="LetzterSpieltagUeberlappung">Plan-Kostenart „Überlappung letzter Spieltag“ (<c>last-gameday-overlapp</c>).</param>
/// <param name="VereinsinterneSpieleAmAnfang">Plan-Kostenart (<c>sister-game-at-start</c>).</param>
/// <param name="JeKostenart">Gewichtung je <see cref="MannschaftsKostenart"/> für alle Mannschaften (Länge 16).</param>
/// <param name="Mannschaften">Abweichende Gewichtungen einzelner Mannschaften (Reihenfolge wie gelesen).</param>
/// <param name="AutomatischeMitte">Rundenmitte bei Doppelrunde automatisch bestimmen.</param>
/// <param name="Mitte1">Manuelle erste Rundenmitte (nur ohne Automatik).</param>
/// <param name="Mitte2">Manuelle zweite Rundenmitte (nur ohne Automatik).</param>
public sealed record Berechnungsoptionen(
    bool FreitagZaehltZumWochenende,
    Gewichtung Spieltag,
    Gewichtung SpieltagUeberlappung,
    Gewichtung LetzterSpieltag,
    Gewichtung LetzterSpieltagUeberlappung,
    Gewichtung VereinsinterneSpieleAmAnfang,
    IReadOnlyList<Gewichtung> JeKostenart,
    IReadOnlyList<MannschaftsGewichtung> Mannschaften,
    Rundenplanung Rundenplanung,
    bool Doppelrunde,
    bool AutomatischeMitte,
    DateOnly? Mitte1,
    DateOnly? Mitte2)
{
    /// <summary>
    /// Der Standard des Mindestabstands in Tagen (<see cref="Mindestabstand"/>): 4, also wie im Original höchstens drei Tage
    /// zwischen zwei Spielen als Verstoß.
    /// </summary>
    public const int StandardMindestabstand = 4;

    /// <summary>Anzahl der Mannschafts-Kostenarten.</summary>
    public static readonly int AnzahlKostenarten = Enum.GetValues<MannschaftsKostenart>().Length;

    /// <summary>Standardeinstellungen (Original <c>TCalculateOptions.Clear</c>).</summary>
    public static Berechnungsoptionen Standard { get; } = new(
        FreitagZaehltZumWochenende: true,
        Spieltag: Gewichtung.Normal,
        SpieltagUeberlappung: Gewichtung.Normal,
        LetzterSpieltag: Gewichtung.Normal,
        LetzterSpieltagUeberlappung: Gewichtung.Normal,
        VereinsinterneSpieleAmAnfang: Gewichtung.Normal,
        JeKostenart: Enumerable.Repeat(Gewichtung.Normal, AnzahlKostenarten).ToArray(),
        Mannschaften: [],
        Rundenplanung: Rundenplanung.Beide,
        Doppelrunde: false,
        AutomatischeMitte: true,
        Mitte1: null,
        Mitte2: null);

    /// <summary>Wie das Original: Standardeinstellungen ohne die Korrekturen und ohne die Regel für den Pflichtspieltag.</summary>
    public static Berechnungsoptionen Original => Standard with { Korrekturen = Korrekturen.Keine, SpielfreiAmPflichtspieltag = false };

    /// <summary>
    /// Holt die Korrekturen an Fehlern des Originals in Suche und Kostenrechnung (nicht in der Optionsdatei; Standard: alle).
    /// </summary>
    public Korrekturen Korrekturen { get; init; } = Korrekturen.Alle;

    /// <summary>
    /// Holt einen Wert, der angibt, ob bei ungerader Mannschaftszahl in einem Pflichtzeitraum mit einem Spiel genau eine
    /// Mannschaft fehlen darf, wenn sie in der Woche davor gespielt hat (Befund #33, MIGRATIONSPLAN E14/A5; Attribut
    /// <c>odd-team-free</c> im Element <c>mandatory-games</c>, Standard <c>true</c>). Das Original bestraft diese
    /// zwangsläufig spielfreie Mannschaft immer.
    /// </summary>
    public bool SpielfreiAmPflichtspieltag { get; init; } = true;

    /// <summary>
    /// Holt den Mindestabstand in Tagen zwischen zwei Spielen einer Mannschaft (Peter, 20.12.2026; Kriterium „Mindestabstand“,
    /// bis dahin fest der „3-Tage-Abstand“): Liegen weniger Tage dazwischen, ist es ein Verstoß (Meinl: „dicht gedrängte
    /// Spiele“, dort 5). Element <c>game-distance</c>, Attribut <c>min-days</c>; Standard <see cref="StandardMindestabstand"/>.
    /// </summary>
    public int Mindestabstand { get; init; } = StandardMindestabstand;

    /// <summary>
    /// Holt einen Wert, der angibt, ob eine Mannschaft höchstens einmal je Kalenderwoche (Montag bis Sonntag) spielen soll
    /// (Peter, 20.12.2026; Meinl beim HTTV). Gilt statt des <see cref="Mindestabstand"/>s; Attribut <c>weekend-between</c>.
    /// </summary>
    public bool WochenendeDazwischen { get; init; }

    /// <summary>
    /// Holt die Mindestpause in Stunden zwischen einem Heim- und einem Auswärtsspiel derselben Mannschaft (Peter, 21.12.2026; Meinl:
    /// 14 Stunden, dort „zu viele Spiele an einem Tag“). Ein kürzerer Abstand ist ein ungültiger Termin wie zwei Spiele am selben
    /// Tag ohne Koppel. 0 = aus (Standard, wie das Original); höchstens 24. Attribut <c>min-pause-home-away</c>.
    /// </summary>
    public int MindestpauseHeimAuswaerts { get; init; }

    /// <summary>
    /// Holt die Wahl zwischen einem guten Plan, bei dem auch Spiele zur selben Zeit wie eine Nachbarmannschaft zählen, und der Wertung
    /// des Meinl-Generators (<c>false</c>; Peter, 28.12.2026); <c>null</c> = nichts gewählt, also ein guter Plan. Element <c>parallel-games</c>, Attribut <c>count</c>.
    /// </summary>
    public bool? ParalleleBeachten { get; init; }

    /// <summary>Gewichtung einer Kostenart für alle Mannschaften.</summary>
    /// <param name="art">Kostenart.</param>
    /// <returns>Die Gewichtung dieser Kostenart.</returns>
    public Gewichtung Fuer(MannschaftsKostenart art) => JeKostenart[(int)art];

    /// <summary>Lässt eine Kostenart bei allen Mannschaften zählen oder nicht.</summary>
    /// <param name="art">Die Kostenart.</param>
    /// <param name="zaehlt">Ob sie zählt.</param>
    /// <returns>Die geänderten Optionen.</returns>
    public Berechnungsoptionen MitKostenart(MannschaftsKostenart art, bool zaehlt)
    {
        Gewichtung[] neu = [.. JeKostenart];
        neu[(int)art] = zaehlt ? Gewichtung.Normal : Gewichtung.NichtBeruecksichtigen;
        return this with { JeKostenart = neu };
    }

    /// <summary>
    /// Setzt alle Gewichtungen zurück (Peter, 29.12.2026: Die Kostenoptimierung ist entfallen, gespeicherte Gewichtungen wären nicht mehr
    /// zu sehen und zu ändern). Was gar nicht zählen soll, bleibt weg: Das steht in der Qualitätsansicht.
    /// </summary>
    /// <returns>Die Optionen ohne Gewichtungen.</returns>
    public Berechnungsoptionen OhneGewichtungen() => this with
    {
        Spieltag = Gewichtung.Normal,
        SpieltagUeberlappung = Gewichtung.Normal,
        LetzterSpieltag = Gewichtung.Normal,
        LetzterSpieltagUeberlappung = Gewichtung.Normal,
        VereinsinterneSpieleAmAnfang = Gewichtung.Normal,
        JeKostenart = [.. JeKostenart.Select(g => g == Gewichtung.NichtBeruecksichtigen ? g : Gewichtung.Normal)],
        Mannschaften = [],
    };
}
