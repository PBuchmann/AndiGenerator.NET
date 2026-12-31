// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Turniere;
using AndiGenerator.Import;

namespace AndiGenerator.Persistence.Tests;

/// <summary>Der Löser CP-SAT rechnet dasselbe wie HiGHS (Versuch vom 22.12.2026).</summary>
public sealed class CpSatTests
{
    [HighsFact]
    public void CP_SAT_und_HiGHS_finden_dieselbe_beste_Loesung()
    {
        // Gebrochene Kosten und Faktoren, eine Zahl bis 5, offene Grenzen: beste Wahl a und c mit 0,5 + 1,25 + 2.
        var modell = new Ganzzahlmodell();
        int a = modell.Spalte(0.5);
        int b = modell.Spalte(5);
        int c = modell.Spalte(1.25);
        int zahl = modell.Zahl(1, 5);
        modell.Zeile([a, b], 1, 1);
        modell.Zeile([(b, 1.5), (c, 1.5)], 1.5, double.PositiveInfinity);
        modell.Zeile([(a, 2), (zahl, -1.0)], double.NegativeInfinity, 0);
        modell.Zeile([a, b, c], double.NegativeInfinity, double.PositiveInfinity);

        Assert.True(Cpsatbruecke.Verfuegbar);
        var zwischen = new List<double[]>();
        Schrankenloesung cpSat = new Cpsatbruecke(2).Loesen(modell, TimeSpan.FromSeconds(20), start: [0, 1, 0, 0], zwischenloesung: zwischen.Add);
        Schrankenloesung highs = new Highsbruecke().Loesen(modell, TimeSpan.FromSeconds(20));

        Assert.True(cpSat.Optimal);
        Assert.NotNull(cpSat.Werte);
        Assert.Equal([1, 0, 1, 2], cpSat.Werte);
        Assert.Equal(3.75, cpSat.Wert, 6);
        Assert.Equal(3.75, cpSat.Schranke, 6);
        Assert.Equal(highs.Wert, cpSat.Wert, 6);
        Assert.Contains(zwischen, w => w.SequenceEqual(cpSat.Werte));
    }

    [Theory]
    [InlineData(2, 0L)]
    [InlineData(4, 0b1110L)]
    [InlineData(8, 0b1111_1100L)]
    [InlineData(64, ~3L)]
    [InlineData(128, 0L)]
    public void Fuer_die_Oberflaeche_bleiben_Kerne_frei(int kerne, long maske) => Assert.Equal(maske, Ruecksicht.Rechenkerne(kerne));

    /// <summary>Der Beweiser rechnet auf einem Faden und kommt zum bewiesen besten Wert.</summary>
    [HighsFact]
    public void Beweiser_findet_den_besten_Wert_auf_einem_Faden()
    {
        // Von je zwei Nachbarn im Ring aus sieben muss einer dabei sein: vier, der teure siebte nicht.
        var modell = new Ganzzahlmodell();
        int[] ring = [.. Enumerable.Range(0, 7).Select(i => modell.Spalte(i == 6 ? 9 : 2))];
        for (int i = 0; i < ring.Length; i++)
        {
            modell.Zeile([ring[i], ring[(i + 1) % ring.Length]], 1, double.PositiveInfinity);
        }

        ISchrankenloeser beweiser = new Cpsatbruecke(8).Beweiser;
        Schrankenloesung loesung = beweiser.Loesen(modell, TimeSpan.FromSeconds(20));

        Assert.Equal(1, beweiser.Faeden);
        Assert.True(loesung.Optimal);
        Assert.Equal(8, loesung.Wert, 6);
        Assert.Equal(8, loesung.Schranke, 6);
        Assert.Null(((ISchrankenloeser)new Highsbruecke()).Beweiser);
    }

    [HighsFact]
    public void CP_SAT_erkennt_ein_unloesbares_Modell()
    {
        var modell = new Ganzzahlmodell();
        int a = modell.Spalte(1);
        modell.Zeile([a], 2, 2);
        Schrankenloesung loesung = new Cpsatbruecke(2).Loesen(modell, TimeSpan.FromSeconds(20));
        Assert.True(loesung.Unloesbar);
        Assert.Null(loesung.Werte);
    }

    [HighsFact]
    public void Die_Faeden_richten_sich_nach_den_Kernen()
    {
        Assert.True(CpSatLoeser.Verfuegbar);
        Assert.Equal(Environment.ProcessorCount > 1 ? 2 : 8, Cpsatbruecke.FuerKerne(1).Faeden);
        Assert.InRange(Cpsatbruecke.FuerKerne(Environment.ProcessorCount).Faeden, 8, 16);
        Assert.Equal(16, Cpsatbruecke.FuerKerne(1000).Faeden);
        Assert.Equal(1, ((ISchrankenloeser)new Highsbruecke()).Faeden);
    }
}
