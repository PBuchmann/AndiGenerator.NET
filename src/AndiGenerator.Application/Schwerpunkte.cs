// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>Einteilung, Name und Beschreibung der <see cref="Schwerpunkt"/>e.</summary>
public static class Schwerpunkte
{
    /// <summary>
    /// Die Schwerpunkte, die für eine Staffel gerechnet werden. „Keine langen Serien“ nicht mehr (Peter, 16.12.2026: in drei Tests
    /// fiel er jedes Mal weg – der Grundplan hat kaum lange Serien –, und die Kerne fehlten den übrigen).
    /// </summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <returns>Die Schwerpunkte in der Reihenfolge des Vorrangs.</returns>
    public static IReadOnlyList<Schwerpunkt> FuerStaffel(Staffel staffel)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        return [.. Enum.GetValues<Schwerpunkt>().Where(s => s != Schwerpunkt.KeineLangenSerien)];
    }

    /// <summary>Die Einteilung eines Schwerpunkts, ausgehend von der Einteilung der Staffel.</summary>
    /// <param name="s">Der Schwerpunkt.</param>
    /// <param name="basis">Die Einteilung der Staffel.</param>
    /// <returns>Die vollständige Einteilung.</returns>
    public static Stufeneinteilung Einteilung(Schwerpunkt s, Stufeneinteilung basis)
    {
        ArgumentNullException.ThrowIfNull(basis);

        // Die Pflicht bleibt in jedem Schwerpunkt allein in A (Peter, 16.12.2026, zweiter Test): Mit dem Wechsel oder den
        // Doppelbelastungen in A tauschte die Suche Auswärtskoppeln gegen sie, und Grenzen für die Pflicht hielten die Suche ganz
        // fest (die Inseln kennen sie nicht). Was vor den Wünschen stehen soll, kommt deshalb nach B und die Wünsche an den
        // Anfang von C; 3-Tage-Abstand und 2 Spiele pro Woche sollen überall wenig sein und stehen in B, wo der Wechsel dort steht.
        Kostenkriterium[] wechsel = [Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie];
        Stufeneinteilung e = s switch
        {
            Schwerpunkt.WenigeDoppelbelastungen => VorDenWuenschen(basis, Variantensuche.Hochstufbar),
            Schwerpunkt.Ausgewogen => MitDenWuenschen(basis, [.. wechsel, .. Variantensuche.Hochstufbar]),
            Schwerpunkt.KeineLangenSerien => MitDenWuenschen(basis, [Kostenkriterium.WechselSerie]),
            Schwerpunkt.Wechsel => VorDenWuenschen(basis, [.. wechsel, .. Variantensuche.Hochstufbar]),
            _ => basis,
        };
        return e.Vervollstaendigt();
    }

    /// <summary>Der Name für die Kachel.</summary>
    /// <param name="s">Der Schwerpunkt.</param>
    /// <returns>z. B. „Wünsche der Vereine zuerst“.</returns>
    public static string Name(Schwerpunkt s) => s switch
    {
        Schwerpunkt.Wuensche => "Wünsche der Vereine zuerst",
        Schwerpunkt.WenigeDoppelbelastungen => "Wenige Doppelbelastungen",
        Schwerpunkt.Ausgewogen => "Ausgewogen",
        Schwerpunkt.KeineLangenSerien => "Keine langen Serien",
        Schwerpunkt.Wechsel => "Heim und Auswärts im Wechsel",
        _ => s.ToString(),
    };

    /// <summary>Was der Schwerpunkt bedeutet, in einem Satz.</summary>
    /// <param name="s">Der Schwerpunkt.</param>
    /// <returns>Der Satz.</returns>
    public static string Beschreibung(Schwerpunkt s) => s switch
    {
        Schwerpunkt.Wuensche => "Erfüllt die Terminwünsche der Vereine (Koppeln, parallele Spiele, Sperrtermine) so gut wie möglich; der Heim-/Auswärtswechsel kommt danach.",
        Schwerpunkt.WenigeDoppelbelastungen => "Zuerst keine Spiele mit weniger als drei Tagen Abstand und keine zwei Spiele in einer Woche, dann die Wünsche der Vereine.",
        Schwerpunkt.Ausgewogen => "Der Heim-/Auswärtswechsel und wenige Doppelbelastungen zählen so viel wie die Wünsche der Vereine – ein Mittelweg.",
        Schwerpunkt.KeineLangenSerien => "Wie „Wünsche der Vereine zuerst“, aber keine Mannschaft spielt viele Wochen hintereinander nur zu Hause oder nur auswärts.",
        Schwerpunkt.Wechsel => "Zuerst wechseln sich Heim- und Auswärtsspiele ab und es gibt wenige Doppelbelastungen, dann die Wünsche der Vereine.",
        _ => string.Empty,
    };

    /// <summary>Die Kriterien als Wunsch neben den Wünschen der Vereine.</summary>
    private static Stufeneinteilung MitDenWuenschen(Stufeneinteilung basis, IReadOnlyList<Kostenkriterium> kriterien) =>
        basis with { B = [.. basis.B, .. kriterien.Where(k => !basis.B.Contains(k))], C = [.. basis.C.Where(k => !kriterien.Contains(k))] };

    /// <summary>Die Kriterien als Wunsch, die Wünsche der Vereine dahinter am Anfang des Feinschliffs.</summary>
    private static Stufeneinteilung VorDenWuenschen(Stufeneinteilung basis, IReadOnlyList<Kostenkriterium> kriterien) =>
        basis with { B = [.. kriterien], C = [.. basis.B.Where(k => !kriterien.Contains(k)), .. basis.C.Where(k => !kriterien.Contains(k))] };
}
