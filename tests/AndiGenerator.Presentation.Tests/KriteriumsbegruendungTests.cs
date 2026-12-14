// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using Xunit;

namespace AndiGenerator.Presentation.Tests;

/// <summary>
/// Jedes Kriterium ist begründet (Peter, 23.11.2026): bewiesen (HiGHS), versucht, nur im Tausch oder noch offen – jeweils mit
/// dem, was noch besser ginge.
/// </summary>
public sealed class KriteriumsbegruendungTests
{
    private static readonly Dictionary<Kostenkriterium, int> Keine = [];

    [Fact]
    public void Muss_ist_bewiesen_wenn_die_Summe_die_Untergrenze_erreicht()
    {
        var lage = new Begruendungslage(2, 10, 2, null, Keine, []);
        Begruendung allein = Kriteriumsbegruendung.Bilden(Kostenkriterium.Hallenbelegung, Stufe.A, 2, lage, null);
        Assert.Equal(Begruendungsart.Bewiesen, allein.Art);
        Assert.Contains("mindestens 2 Verstöße", allein.Text, StringComparison.Ordinal);

        // Ein Muss-Kriterium unter mehreren: bestmöglich ist nur die Summe.
        var zwei = new Begruendungslage(3, 10, 3, null, Keine, []);
        Assert.Contains("einem anderen Muss-Kriterium", Kriteriumsbegruendung.Bilden(Kostenkriterium.Hallenbelegung, Stufe.A, 1, zwei, null).Text, StringComparison.Ordinal);

        // Über der Untergrenze: offen, mit der bewiesenen Zahl.
        Begruendung offen = Kriteriumsbegruendung.Bilden(Kostenkriterium.Hallenbelegung, Stufe.A, 3, new Begruendungslage(3, 10, 1, null, Keine, []), null);
        Assert.Equal(Begruendungsart.Offen, offen.Art);
        Assert.Contains("Mindestens 1 Verstoß", offen.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Soll_nutzt_die_Untergrenze_je_Kriterium_und_den_Tausch()
    {
        // HiGHS: Muss plus Sperrtermine mindestens 4, der Plan hat keine Muss-Verstöße – also bleiben 4 Sperrtermine.
        var grenzen = new Dictionary<Kostenkriterium, int> { [Kostenkriterium.Sperrtermine] = 4, [Kostenkriterium.ParalleleSpiele] = 1 };
        var lage = new Begruendungslage(0, 9, 0, 6, grenzen, [Kostenkriterium.ParalleleSpiele]);
        Assert.Equal(Begruendungsart.Bewiesen, Kriteriumsbegruendung.Bilden(Kostenkriterium.Sperrtermine, Stufe.B, 4, lage, null).Art);

        Begruendung tausch = Kriteriumsbegruendung.Bilden(Kostenkriterium.ParalleleSpiele, Stufe.B, 3, lage, null);
        Assert.Equal(Begruendungsart.Tausch, tausch.Art);
        Assert.Contains("bestenfalls 1", tausch.Text, StringComparison.Ordinal);

        Begruendung offen = Kriteriumsbegruendung.Bilden(Kostenkriterium.Ausweichtermine, Stufe.B, 2, lage, null);
        Assert.Equal(Begruendungsart.Offen, offen.Art);

        // Die Soll-Kriterien zusammen an ihrer Untergrenze: bewiesen, auch ohne Grenze je Kriterium.
        var best = lage with { SummeB = 6 };
        Assert.Equal(Begruendungsart.Bewiesen, Kriteriumsbegruendung.Bilden(Kostenkriterium.Ausweichtermine, Stufe.B, 2, best, null).Art);
    }

    [Fact]
    public void Kann_ist_offen_bis_ein_Versuch_es_ausschoepft()
    {
        var lage = new Begruendungslage(0, 0, 0, 0, Keine, []);
        Assert.Equal(Begruendungsart.Offen, Kriteriumsbegruendung.Bilden(Kostenkriterium.WechselHeimAuswaerts, Stufe.C, 16, lage, null).Art);

        Begruendung verbessert = Kriteriumsbegruendung.Bilden(Kostenkriterium.WechselHeimAuswaerts, Stufe.C, 5, lage, new Nachoptimierversuch(16, 5, BeimRechnen: false));
        Assert.Equal(Begruendungsart.Ausgeschoepft, verbessert.Art);
        Assert.StartsWith("Nachoptimiert: 16 → 5.", verbessert.Text, StringComparison.Ordinal);

        Begruendung kette = Kriteriumsbegruendung.Bilden(Kostenkriterium.DreiTageAbstand, Stufe.C, 4, lage, new Nachoptimierversuch(4, 4, BeimRechnen: true));
        Assert.StartsWith("Beim Rechnen versucht", kette.Text, StringComparison.Ordinal);

        // Hat der Plan inzwischen mehr Verstöße als nach dem Versuch, gilt der Versuch nicht mehr.
        Assert.Equal(Begruendungsart.Offen, Kriteriumsbegruendung.Bilden(Kostenkriterium.WechselHeimAuswaerts, Stufe.C, 7, lage, new Nachoptimierversuch(16, 5, BeimRechnen: false)).Art);
    }
}
