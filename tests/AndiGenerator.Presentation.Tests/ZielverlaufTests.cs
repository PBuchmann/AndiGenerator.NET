// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Der Verlauf der Ziele und die vier Gruppen der Seite „Ihr Plan“.</summary>
public sealed class ZielverlaufTests
{
    [Fact]
    public void Verlauf_merkt_sich_jede_Aenderung_einmal()
    {
        var verlauf = new Zielverlauf();
        IReadOnlyList<Spiel> erster = new List<Spiel>();
        IReadOnlyList<Spiel> zweiter = new List<Spiel>();
        verlauf.Aufnehmen(erster, Merkmale(9), 2, TimeSpan.FromSeconds(1));
        verlauf.Aufnehmen(erster, Merkmale(8), 2, TimeSpan.FromSeconds(2)); // derselbe Plan
        verlauf.Aufnehmen(zweiter, Merkmale(5), 0, TimeSpan.FromSeconds(4));
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(5), 0, TimeSpan.FromSeconds(6));
        Assert.Equal([new(TimeSpan.FromSeconds(1), 9), new(TimeSpan.FromSeconds(4), 5)], verlauf.Punkte(Kostenkriterium.ZweiSpieleProWoche));
        Assert.Equal([2, 0], verlauf.OhneTermin.Select(p => p.Wert));
        Assert.Empty(verlauf.Punkte(Kostenkriterium.Setzliste));
    }

    [Fact]
    public void Stand_nennt_den_Weg_und_die_letzte_Verbesserung()
    {
        Zielpunkt[] weg = [new(TimeSpan.FromSeconds(1), 30), new(TimeSpan.FromSeconds(10), 7), new(TimeSpan.FromSeconds(20), 8)];
        TimeSpan jetzt = TimeSpan.FromSeconds(40);
        Assert.Equal("anfangs 30, zuletzt besser vor\u00A030\u00A0s", Zielliste.Stand(weg[..2], jetzt, laeuft: true, bewiesen: false));
        Assert.Equal("anfangs 30, zuletzt schlechter vor\u00A020\u00A0s", Zielliste.Stand(weg, jetzt, laeuft: true, bewiesen: false));
        Assert.Equal("anfangs 30", Zielliste.Stand(weg, jetzt, laeuft: false, bewiesen: false));
        Assert.Equal("wie im ersten Plan", Zielliste.Stand(weg[..1], jetzt, laeuft: true, bewiesen: false));
        Assert.Contains("weniger geht nicht", Zielliste.Stand(weg, jetzt, laeuft: true, bewiesen: true), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 1, "erreicht")]
    [InlineData(0, 4, "alle 4 Ziele erreicht")]
    [InlineData(1, 0, "noch offen")]
    [InlineData(2, 3, "3 von 5 Zielen erreicht")]
    public void Gruppe_zaehlt_ihre_Ziele(int offen, int erreicht, string stand)
    {
        Zielzeile zeile = new("Z", "z", "e", 3, [], TimeSpan.Zero, string.Empty, false, [Kostenkriterium.Setzliste]);
        var gruppe = new Zielgruppe("G", "g", [.. Enumerable.Repeat(zeile, offen)], [.. Enumerable.Repeat("x", erreicht)], []);
        Assert.Equal(stand, gruppe.Stand);
        Assert.Equal(offen == 0, gruppe.IstErreicht);
    }

    private static Planmerkmale Merkmale(int zweiSpiele) =>
        new(0, 0, 0, 0, new Dictionary<Kostenkriterium, int> { [Kostenkriterium.ZweiSpieleProWoche] = zweiSpiele });
}
