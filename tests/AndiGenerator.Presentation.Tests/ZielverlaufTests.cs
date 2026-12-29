// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Der Verlauf hinter der Summenkurve der Seite „Ihr Plan“.</summary>
public sealed class ZielverlaufTests
{
    [Fact]
    public void Summe_sinkt_nur_und_merkt_sich_den_ersten_Plan()
    {
        var verlauf = new Zielverlauf();
        IReadOnlyList<Spiel> erster = new List<Spiel>();
        verlauf.Aufnehmen(erster, Merkmale(9), 2, Punkte(90), TimeSpan.FromSeconds(1));
        verlauf.Aufnehmen(erster, Merkmale(8), 2, Punkte(80), TimeSpan.FromSeconds(2)); // derselbe Plan
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(5), 0, Punkte(50), TimeSpan.FromSeconds(4));
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(7), 0, Punkte(70), TimeSpan.FromSeconds(6)); // besser im Rang, aber mehr Punkte
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(4), 0, Punkte(40), TimeSpan.FromSeconds(8));
        Assert.Equal((9, 2), (verlauf.Erster!.Anzahl[Kostenkriterium.ZweiSpieleProWoche], verlauf.ErsterOhneTermin));
        Assert.Equal([108, 50, 40], verlauf.Punkte.Select(p => p.Summe));
        Assert.Equal([1, 4, 8], verlauf.Punkte.Select(p => p.Zeit.TotalSeconds));
    }

    [Fact]
    public void Am_Ende_zeigt_die_Kurve_den_letzten_Plan()
    {
        var verlauf = new Zielverlauf();
        verlauf.Abschliessen();
        Assert.Empty(verlauf.Punkte);
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(9), 0, Punkte(90), TimeSpan.FromSeconds(1));
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(8), 0, Punkte(80), TimeSpan.FromSeconds(2));
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(5), 0, Punkte(50), TimeSpan.FromSeconds(3));
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(7), 0, Punkte(70), TimeSpan.FromSeconds(4));
        verlauf.Abschliessen();
        verlauf.Abschliessen();
        Assert.Equal([90, 80, 70], verlauf.Punkte.Select(p => p.Summe));
    }

    private static Planpunkte Punkte(double p) => new(new Dictionary<Kostenkriterium, double> { [Kostenkriterium.ZweiSpieleProWoche] = p }, 0, []);

    private static Planmerkmale Merkmale(int zweiSpiele) =>
        new(0, 0, 0, 0, new Dictionary<Kostenkriterium, int> { [Kostenkriterium.ZweiSpieleProWoche] = zweiSpiele });
}
