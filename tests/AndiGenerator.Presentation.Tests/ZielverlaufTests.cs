// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Der Verlauf hinter der Kurve der Seite „Ihr Plan“.</summary>
public sealed class ZielverlaufTests
{
    private static readonly Dictionary<Kostenkriterium, int> Gewichte = new() { [Kostenkriterium.ZweiSpieleProWoche] = 1 };

    [Fact]
    public void Kurve_sinkt_und_endet_beim_jetzigen_Plan()
    {
        var verlauf = new Zielverlauf();
        IReadOnlyList<Spiel> erster = new List<Spiel>();
        verlauf.Aufnehmen(erster, Merkmale(9), 2, Punkte(100), TimeSpan.Zero);
        verlauf.Aufnehmen(erster, Merkmale(8), 2, Punkte(80), TimeSpan.FromSeconds(2)); // derselbe Plan
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(5), 0, Punkte(60), TimeSpan.FromSeconds(3));
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(4), 0, Punkte(40), TimeSpan.FromSeconds(4));
        Assert.Equal([200_000_100, 60, 40], verlauf.Punkte.Select(p => p.Summe));

        // Besser im Rang, aber mehr Punkte: Was darunter lag, fällt weg, sonst zeigte die Kurve einen anderen Plan als die Tabelle.
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(7), 0, Punkte(50), TimeSpan.FromSeconds(6));
        Assert.Equal([200_000_100, 60, 50], verlauf.Punkte.Select(p => p.Summe));
        Assert.Equal([0, 3, 4], verlauf.Punkte.Select(p => p.Zeit.TotalSeconds)); // er steht dort, wo der bessere stand
        Assert.Equal((9, 2), (verlauf.Erster!.Anzahl[Kostenkriterium.ZweiSpieleProWoche], verlauf.ErsterOhneTermin));
    }

    [Fact]
    public void Nur_ein_Fortschritt_im_Beweis_zaehlt()
    {
        var verlauf = new Zielverlauf();
        Dictionary<Kostenkriterium, int> nichts = [];
        verlauf.GrenzenAufnehmen([], nichts, TimeSpan.Zero);
        Assert.Empty(verlauf.Grenzen);
        verlauf.GrenzenAufnehmen([Grenze(7)], nichts, TimeSpan.FromSeconds(1));
        verlauf.GrenzenAufnehmen([Grenze(7)], nichts, TimeSpan.FromSeconds(2));
        verlauf.GrenzenAufnehmen([Grenze(8)], nichts, TimeSpan.FromSeconds(3));
        verlauf.GrenzenAufnehmen([Grenze(8)], new Dictionary<Kostenkriterium, int> { [Kostenkriterium.ZweiSpieleProWoche] = 8 }, TimeSpan.FromSeconds(4));
        Assert.Equal([1, 3, 4], verlauf.Grenzen.Select(g => g.Zeit.TotalSeconds));

        static Gruppengrenze Grenze(int wert) => new(Gewichte, wert);
    }

    private static Planpunkte Punkte(double p) => new(new Dictionary<Kostenkriterium, double> { [Kostenkriterium.ZweiSpieleProWoche] = p }, 0, []);

    private static Planmerkmale Merkmale(int zweiSpiele) =>
        new(0, 0, 0, 0, new Dictionary<Kostenkriterium, int> { [Kostenkriterium.ZweiSpieleProWoche] = zweiSpiele });
}
