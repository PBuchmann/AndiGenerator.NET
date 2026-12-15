// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation.Tests;

/// <summary>
/// 3-Tage-Abstand und 2 Spiele pro Woche nach der Klasse (Peter, 15.12.2026): ein „kleiner Nachteil“ bei den Wünschen sind 10 %,
/// mindestens 2; schwere Klassen versuchen Grenzen in Schritten von je einem Viertel weniger.
/// </summary>
public sealed class GrenzversuchTests
{
    [Theory]
    [InlineData(0, 2)]
    [InlineData(22, 3)]
    [InlineData(20, 2)]
    [InlineData(60, 6)]
    public void Ein_kleiner_Nachteil_sind_zehn_Prozent_mindestens_zwei(int wuensche, int erlaubt) =>
        Assert.Equal(erlaubt, Grenzversuch.Wunschtoleranz(wuensche));

    [Fact]
    public void Die_Grenze_sinkt_je_Schritt_um_ein_Viertel()
    {
        List<int> schritte = [];
        for (int g = Grenzversuch.NaechsteGrenze(22); g > 0; g = Grenzversuch.NaechsteGrenze(g))
        {
            schritte.Add(g);
        }

        Assert.Equal([17, 13, 10, 8, 6, 5, 4, 3, 2, 1], schritte);
        Assert.Equal(0, Grenzversuch.NaechsteGrenze(1));
        Assert.Equal(0, Grenzversuch.NaechsteGrenze(0));
    }

    /// <summary>
    /// Der Ablauf (Highs11): erst nach 30 s Ruhe beginnen; ein gelungener Schritt bleibt, ein gescheiterter nimmt die letzte gute
    /// Grenze und den Plan dazu zurück, danach ist Schluss.
    /// </summary>
    [Fact]
    public void Ein_gescheiterter_Schritt_kehrt_zum_letzten_guten_Plan_zurueck()
    {
        var versuch = new Grenzversuch(Grenzeinstellungen.Standard);
        Kostenkriterium[] k = [Kostenkriterium.DreiTageAbstand];
        Spiel[] p1 = [new(null, "A", "B", string.Empty)];
        Spiel[] p2 = [new(null, "B", "A", string.Empty)];
        Spiel[] p3 = [new(null, "A", "C", string.Empty)];
        static Dictionary<Kostenkriterium, int> Drei(int n) => new() { [Kostenkriterium.DreiTageAbstand] = n };
        static TimeSpan S(int s) => TimeSpan.FromSeconds(s);

        Assert.Null(versuch.Weiter(S(100), S(200), 1, 22, Drei(20), p1, k));
        Assert.Null(versuch.Weiter(S(120), S(180), 1, 22, Drei(20), p1, k)); // noch keine 30 s Ruhe
        Grenzschritt erster = versuch.Weiter(S(131), S(169), 1, 22, Drei(20), p1, k)!;
        Assert.Equal(15, erster.Grenzen[Kostenkriterium.DreiTageAbstand]);

        Grenzschritt geschafft = versuch.Weiter(S(150), S(150), 1, 24, Drei(15), p2, k)!; // 22 + 3 erlaubt
        Assert.StartsWith("Geschafft", geschafft.Meldung, StringComparison.Ordinal);
        Grenzschritt zweiter = versuch.Weiter(S(151), S(149), 1, 24, Drei(15), p2, k)!;
        Assert.Equal(12, zweiter.Grenzen[Kostenkriterium.DreiTageAbstand]);

        Assert.Null(versuch.Weiter(S(170), S(130), 1, 30, Drei(12), p3, k)); // Wünsche zu hoch, Zeit läuft noch
        Grenzschritt zurueck = versuch.Weiter(S(192), S(108), 1, 30, Drei(12), p3, k)!;
        Assert.Same(p2, zurueck.Zurueck);
        Assert.Equal(15, zurueck.Grenzen[Kostenkriterium.DreiTageAbstand]);
        Assert.True(versuch.Fertig);
        Assert.Equal(1, versuch.Gelungen);
    }

    /// <summary>„Danach“ (Peter, 15.12.2026): Der erste Schritt beginnt frühestens nach der eigentlichen Rechenzeit.</summary>
    [Fact]
    public void Mit_Beginn_wartet_der_Versuch_bis_nach_der_Rechenzeit()
    {
        var versuch = new Grenzversuch(Grenzeinstellungen.Standard with { Ruhe = TimeSpan.Zero, Beginn = TimeSpan.FromMinutes(5) });
        Kostenkriterium[] k = [Kostenkriterium.ZweiSpieleProWoche];
        Spiel[] plan = [new(null, "A", "B", string.Empty)];
        var drei = new Dictionary<Kostenkriterium, int> { [Kostenkriterium.ZweiSpieleProWoche] = 8 };

        Assert.Null(versuch.Weiter(TimeSpan.FromSeconds(200), TimeSpan.FromSeconds(220), 0, 10, drei, plan, k));
        Assert.Equal(6, versuch.Weiter(TimeSpan.FromSeconds(300), TimeSpan.FromSeconds(120), 0, 10, drei, plan, k)!.Grenzen[Kostenkriterium.ZweiSpieleProWoche]);
    }
}
