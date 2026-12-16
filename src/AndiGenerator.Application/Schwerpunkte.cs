// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>Einteilung, Name und Beschreibung der <see cref="Schwerpunkt"/>e.</summary>
public static class Schwerpunkte
{
    /// <summary>Die Schwerpunkte, die für eine Staffel gerechnet werden (lange Serien nur bei der Wechselregel im Fenster).</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <returns>Die Schwerpunkte in der Reihenfolge des Vorrangs.</returns>
    public static IReadOnlyList<Schwerpunkt> FuerStaffel(Staffel staffel)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        bool streng = Wechselregeln.Wirksam(staffel) == Wechselregel.Streng;
        return [.. Enum.GetValues<Schwerpunkt>().Where(s => !(streng && s == Schwerpunkt.KeineLangenSerien))];
    }

    /// <summary>Die Einteilung eines Schwerpunkts, ausgehend von der Einteilung der Staffel.</summary>
    /// <param name="s">Der Schwerpunkt.</param>
    /// <param name="basis">Die Einteilung der Staffel.</param>
    /// <returns>Die vollständige Einteilung.</returns>
    public static Stufeneinteilung Einteilung(Schwerpunkt s, Stufeneinteilung basis)
    {
        ArgumentNullException.ThrowIfNull(basis);

        // 3-Tage-Abstand und 2 Spiele pro Woche sollen überall wenig sein (Peter, 16.12.2026): Wo der Wechsel vor dem Feinschliff
        // steht, kommen sie als Wunsch mit, sonst stünden sie hinter ihm und würden geopfert.
        static Stufeneinteilung Abstaende(Stufeneinteilung e, Stufe stufe) => Variantensuche.Hochstufbar.Aggregate(e, (x, k) => x.Einstufen(k, stufe));
        Stufeneinteilung e = s switch
        {
            Schwerpunkt.WenigeDoppelbelastungen => Abstaende(basis, Stufe.A),
            Schwerpunkt.Ausgewogen => Abstaende(basis.Einstufen(Kostenkriterium.WechselFenster, Stufe.B).Einstufen(Kostenkriterium.WechselSerie, Stufe.B), Stufe.B),
            Schwerpunkt.KeineLangenSerien => basis.Einstufen(Kostenkriterium.WechselSerie, Stufe.B),
            Schwerpunkt.Wechsel => Abstaende(basis.Einstufen(Kostenkriterium.WechselFenster, Stufe.A).Einstufen(Kostenkriterium.WechselSerie, Stufe.A), Stufe.B),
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
        Schwerpunkt.WenigeDoppelbelastungen => "Wie „Wünsche der Vereine zuerst“, aber keine Spiele mit weniger als drei Tagen Abstand und keine zwei Spiele in einer Woche, wo es sich vermeiden lässt.",
        Schwerpunkt.Ausgewogen => "Der Heim-/Auswärtswechsel und wenige Doppelbelastungen zählen so viel wie die Wünsche der Vereine – ein Mittelweg.",
        Schwerpunkt.KeineLangenSerien => "Wie „Wünsche der Vereine zuerst“, aber keine Mannschaft spielt viele Wochen hintereinander nur zu Hause oder nur auswärts.",
        Schwerpunkt.Wechsel => "Heim- und Auswärtsspiele wechseln sich ab, so gut es geht; dafür bleiben mehr Wünsche der Vereine offen.",
        _ => string.Empty,
    };
}
