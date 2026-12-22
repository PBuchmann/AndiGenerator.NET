// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Persistence.Tests;

/// <summary>
/// Versuch (Peter, 07.11.2026): Gedächtnis der unteren Schranke und Szenarien „A + Kriterium“. Bei R3 sind zwei parallele Spiele
/// unvermeidbar (B1); nach A geschoben, ändert das nichts an den übrigen Kriterien – das Szenario ist ohne Nachteil, und die neue
/// Stufe A kommt danach aus dem Gedächtnis.
/// </summary>
[Collection(MessungenSammlung.Name)]
public sealed class SchrankenvorratTests
{
    /// <summary>Zeitgrenze je Stufe der Kette.</summary>
    private static readonly TimeSpan Kette = TimeSpan.FromSeconds(60);

    /// <summary>Zeitgrenze für Stufe C (hier unwichtig).</summary>
    private static readonly TimeSpan StufeC = TimeSpan.FromSeconds(1);

    [Fact]
    public void Merken_behaelt_die_groessere_Grenze_und_den_besseren_Plan()
    {
        var vorrat = new Schrankenvorrat();
        vorrat.Modell("m1");
        Spiel spiel = new(new DateTime(2026, 9, 5, 18, 0, 0, DateTimeKind.Local), "A", "B", string.Empty);
        vorrat.Merken("x", 3, 7, [spiel]);
        vorrat.Merken("x", 5, 9, [spiel, spiel]);
        vorrat.Merken("x", 4, 6, [spiel]);

        Vorratseintrag e = Assert.IsType<Vorratseintrag>(vorrat.Holen("x"));
        Assert.Equal((5, 6), (e.Schranke, e.Gefunden));
        Assert.Single(e.Plan!);
        Assert.False(e.Bewiesen);

        // Ein anderes Modell (andere Daten oder Optionen): Das Gedächtnis beginnt leer.
        vorrat.Modell("m1");
        Assert.Equal(1, vorrat.Anzahl);
        vorrat.Modell("m2");
        Assert.Equal(0, vorrat.Anzahl);
        Assert.Null(vorrat.Holen("x"));
    }

    [HighsFact]
    [Trait("Kategorie", "Lang")]
    public void R3_Szenario_ohne_Nachteil_und_die_neue_Stufe_A_aus_dem_Gedaechtnis()
    {
        Staffel staffel = Laden("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml");
        var vorrat = new Schrankenvorrat();

        Schrankenbericht erst = Ligaschranke.Berechnen(staffel, Berechnungsoptionen.Standard, new Highsbruecke(), Kette, zeitStufeC: StufeC, vorrat: vorrat);
        Assert.Equal((0, 2), (erst.SchrankeA, erst.SchrankeB));
        Szenario parallel = Assert.Single(erst.Szenarien!, s => s.Kriterium == Kostenkriterium.ParalleleSpiele);
        Assert.Equal(Szenarioergebnis.OhneNachteil, parallel.Ergebnis);
        Assert.Equal((2, 2), (parallel.Schranke, parallel.Vergleich));
        Assert.Equal(Stufeneinteilung.Standard.B.Count, erst.Szenarien!.Count);

        // Dieselbe Einteilung noch einmal: der ganze Bericht aus dem Gedächtnis.
        Assert.Same(erst, Ligaschranke.Berechnen(staffel, Berechnungsoptionen.Standard, new Highsbruecke(), Kette, zeitStufeC: StufeC, vorrat: vorrat));

        // Parallele Spiele nach A: Die neue Stufe A (2) ist schon bewiesen bekannt.
        int vorher = vorrat.Treffer;
        Stufeneinteilung nachA = Stufeneinteilung.Standard.Einstufen(Kostenkriterium.ParalleleSpiele, Stufe.A);
        Schrankenbericht danach = Ligaschranke.Berechnen(staffel, Berechnungsoptionen.Standard, new Highsbruecke(), Kette, nachA, zeitStufeC: StufeC, vorrat: vorrat);
        Assert.Equal((2, 0), (danach.SchrankeA, danach.SchrankeB));
        Assert.True(vorrat.Treffer >= vorher + 2, $"{vorrat.Treffer - vorher} Treffer");
    }

    private static Staffel Laden(string datei)
    {
        string pfad = Path.Combine(Testdaten.Referenz, "eingabe", datei);
        DatenKnoten stand = ClickTtNachPlanDaten.Laden(pfad);
        return StaffelAbbildung.AusPlanDaten(stand) with { BestehenderSpielplan = [] };
    }
}
