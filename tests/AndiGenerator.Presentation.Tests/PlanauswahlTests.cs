// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation.Tests;

/// <summary>
/// Pläne zur Wahl (Peter, 16.12.2026): Was ein anderer Plan in allem erreicht, fällt weg; bei fast gleichen bleibt der frühere
/// Schwerpunkt; ein Plan fast ohne Verstöße ist eindeutig der einzige.
/// </summary>
public sealed class PlanauswahlTests
{
    [Fact]
    public void Wenige_Doppelbelastungen_ersetzen_die_Wuensche_wenn_es_kaum_Wuensche_kostet()
    {
        IReadOnlyList<Planwahl> wahl = Planauswahl.Auswaehlen(
            [(Schwerpunkt.Wuensche, M(1, 47, 46, 8)), (Schwerpunkt.WenigeDoppelbelastungen, M(1, 48, 47, 0))],
            10);

        Assert.False(wahl.Single(w => w.Schwerpunkt == Schwerpunkt.Wuensche).Bleibt);
        Assert.Equal(Schwerpunkt.WenigeDoppelbelastungen, wahl.Single(w => w.Schwerpunkt == Schwerpunkt.Wuensche).WieBei);
        Assert.True(wahl.Single(w => w.Schwerpunkt == Schwerpunkt.WenigeDoppelbelastungen).Bleibt);
    }

    [Fact]
    public void Echte_Abwaegungen_bleiben_und_fast_gleiche_fallen_auf_den_frueheren()
    {
        IReadOnlyList<Planwahl> wahl = Planauswahl.Auswaehlen(
            [
                (Schwerpunkt.Wuensche, M(1, 22, 173, 36)),
                (Schwerpunkt.WenigeDoppelbelastungen, M(2, 70, 160, 0)),
                (Schwerpunkt.Ausgewogen, M(1, 65, 33, 30)),
                (Schwerpunkt.Wechsel, M(1, 66, 34, 31)),
            ],
            12);

        Assert.Equal([Schwerpunkt.Wuensche, Schwerpunkt.WenigeDoppelbelastungen, Schwerpunkt.Ausgewogen], wahl.Where(w => w.Bleibt).Select(w => w.Schwerpunkt));
        Assert.Equal(Schwerpunkt.Ausgewogen, wahl.Single(w => w.Schwerpunkt == Schwerpunkt.Wechsel).WieBei);
    }

    /// <summary>Vierter Test, Verbandsoberliga: Keine Kette – was ein Plan erreicht, zählt mit seinen Zahlen am Ende.</summary>
    [Fact]
    public void Ein_Plan_faellt_nur_weg_wenn_ihn_ein_anderer_mit_seinen_jetzigen_Zahlen_erreicht()
    {
        IReadOnlyList<Planwahl> wahl = Planauswahl.Auswaehlen(
            [
                (Schwerpunkt.Wuensche, M(1, 57, 102, 24)),
                (Schwerpunkt.WenigeDoppelbelastungen, M(1, 63, 107, 18)),
                (Schwerpunkt.Wechsel, M(1, 87, 67, 16)),
            ],
            12);

        Assert.Equal([Schwerpunkt.WenigeDoppelbelastungen, Schwerpunkt.Wechsel], wahl.Where(w => w.Bleibt).Select(w => w.Schwerpunkt));
        Assert.Equal(Schwerpunkt.WenigeDoppelbelastungen, wahl.Single(w => w.Schwerpunkt == Schwerpunkt.Wuensche).WieBei);
    }

    [Fact]
    public void Mehr_Pflicht_wird_nie_toleriert_und_ein_Plan_fast_ohne_Verstoesse_ist_der_einzige()
    {
        Assert.False(Planauswahl.Erreicht(M(1, 0, 0, 0), M(0, 10, 10, 10)));

        IReadOnlyList<Planwahl> wahl = Planauswahl.Auswaehlen(
            [(Schwerpunkt.Wuensche, M(0, 0, 9, 2)), (Schwerpunkt.Wechsel, M(0, 3, 0, 0))],
            10);

        Assert.Equal([Schwerpunkt.Wuensche], wahl.Where(w => w.Bleibt).Select(w => w.Schwerpunkt));
    }

    /// <summary>
    /// Alle Wünsche zu erfüllen ist ein eigener Vorteil, und lange Pausen zählen mit (Peter, 23.12.2026, Zahlen aus der Kreisliga B):
    /// „Ausgewogen“ mit 2 offenen Wünschen und besserem Wechsel ersetzt „Wünsche zuerst“ nicht.
    /// </summary>
    [Fact]
    public void Alle_Wuensche_erfuellt_und_weniger_lange_Pausen_bleiben_zur_Wahl()
    {
        Planmerkmale erfuellt = MitPausen(M(0, 0, 30, 0), 4);

        IReadOnlyList<Planwahl> wahl = Planauswahl.Auswaehlen(
            [(Schwerpunkt.Wuensche, erfuellt), (Schwerpunkt.WenigeDoppelbelastungen, MitPausen(M(0, 0, 32, 0), 4)), (Schwerpunkt.Ausgewogen, MitPausen(M(0, 2, 10, 2), 4))],
            10);

        Assert.Equal([Schwerpunkt.Wuensche, Schwerpunkt.Ausgewogen], wahl.Where(w => w.Bleibt).Select(w => w.Schwerpunkt));
        Assert.False(Planauswahl.Erreicht(MitPausen(M(0, 0, 21, 0), 10), erfuellt));
        Assert.True(Planauswahl.Erreicht(MitPausen(M(0, 0, 21, 0), 6), erfuellt));
    }

    private static Planmerkmale MitPausen(Planmerkmale m, int pausen) =>
        m with { Anzahl = new Dictionary<Kostenkriterium, int>(m.Anzahl) { [Kostenkriterium.Spielverteilung] = pausen } };

    private static Planmerkmale M(int p, int w, int h, int d) => new(p, w, h, d, new Dictionary<Kostenkriterium, int> { [Kostenkriterium.DreiTageAbstand] = d });
}
