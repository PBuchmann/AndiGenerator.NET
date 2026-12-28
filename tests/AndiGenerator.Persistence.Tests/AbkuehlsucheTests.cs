// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Turniere;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Persistence.Tests;

/// <summary>Tests der Abkühlsuche (Peter, 24.12.2026).</summary>
public class AbkuehlsucheTests
{
    /// <summary>Die Kette zählt nur, was ein Zug ändert: Am Ende muss dasselbe herauskommen wie bei einer ganzen Bewertung.</summary>
    /// <param name="datei">Die Staffel.</param>
    [Theory]
    [InlineData("R2_4__Kreisklasse_Gruppe_A (2).xml")]
    [InlineData("R26_Liga mit Koppelterminen.xml")]
    [InlineData("R25_Liga mit 2 Mannschaften aus einem Verein.xml")]
    [InlineData("R24_Liga mit 11 Mannschaften und 40km Regel.xml")]
    public void Kette_zaehlt_wie_die_ganze_Bewertung(string datei)
    {
        Staffel staffel = LeereStaffel(datei);
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        Stufeneinteilung einteilung = Stufeneinteilung.FuerStaffel(staffel) with { Gerecht = true };
        var gewichte = new Abkuehlgewichte(einteilung, [], optionen);
        var kette = new Abkuehlkette(new KernPlan(RefPlan.Laden(staffel, optionen)), gewichte, 5);
        long start = kette.BesterWert;

        for (double temperatur = 12; temperatur > 2; temperatur *= 0.8)
        {
            kette.Rechnen(temperatur, 3_000);
        }

        int mitgezaehlt = kette.Wert;
        kette.Strenge(1);
        Assert.Equal(kette.Wert, mitgezaehlt);
        Assert.True(kette.BesterWert < start);

        var plan = new KernPlan(RefPlan.Laden(staffel, optionen));
        plan.LoesungUebernehmen(kette.Bester);
        plan.Zuruecksetzen();
        plan.Sortieren();
        double[] anzahl = new double[Stufeneinteilung.AnzahlKriterien];
        Stufenwert ganz = plan.StufenBewerten(einteilung.AlsFeld(), anzahl, new double[Stufeneinteilung.AnzahlKriterien]);
        long rest = kette.BesterWert;
        Assert.Equal(ganz.Harte, rest / 10_000_000_000_000_000L);
        Assert.Equal(ganz.A, (rest / 10_000_000_000_000L) % 1000);
        Assert.Equal(ganz.B, (rest / 10_000_000_000L) % 1000);
    }

    /// <summary>Sperrtermine zuerst (Peter, 24.12.2026): Sie zählen vor der übrigen Pflicht und nicht mehr in ihr.</summary>
    [Fact]
    public void Sperrtermine_kommen_vor_der_uebrigen_Pflicht()
    {
        Stufeneinteilung einteilung = Stufeneinteilung.Standard.Einstufen(Kostenkriterium.SperrtermineViele, Stufe.A).Vervollstaendigt();
        var ohne = new Abkuehlgewichte(einteilung, [], Berechnungsoptionen.Standard);
        var mit = new Abkuehlgewichte(einteilung, [], Berechnungsoptionen.Standard, [Kostenkriterium.SperrtermineViele]);
        int i = Array.IndexOf(mit.Kriterien, Kostenkriterium.SperrtermineViele);

        Assert.Equal(0, ohne.Raenge[i]);
        Assert.Equal(4, mit.Raenge[i]);
        Assert.True(mit.Gewichte[i] > ohne.Gewichte[i]);
    }

    /// <summary>Die Suche meldet immer bessere, gültige Pläne und endet, wenn sie soll.</summary>
    [Fact]
    public void Suche_meldet_gueltige_Plaene()
    {
        Staffel staffel = LeereStaffel("R2_4__Kreisklasse_Gruppe_A (2).xml");
        IReadOnlyList<Spiel> bester = [];
        using var da = new ManualResetEventSlim();
        using (new Abkuehlsuche(staffel, Berechnungsoptionen.Standard, Stufeneinteilung.FuerStaffel(staffel), [], 2, Melden))
        {
            Assert.True(da.Wait(TimeSpan.FromSeconds(20)));
        }

        Planbewertung bewertung = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = bester }, Berechnungsoptionen.Standard);
        Assert.Equal(0, bewertung.UngueltigeSpiele);

        void Melden(IReadOnlyList<Spiel> plan)
        {
            bester = plan;
            if (plan.All(s => s.Zeitpunkt is not null))
            {
                da.Set();
            }
        }
    }

    /// <summary>Bei gleicher Summe ist die gleichmäßige Verteilung besser (Peter, 25.12.2026).</summary>
    [Fact]
    public void Gleich_viele_Verstoesse_sollen_sich_gleichmaessig_verteilen()
    {
        Assert.Equal(0, Gerechtigkeit.Zuschlag([]));
        Assert.Equal(0, Gerechtigkeit.Zuschlag([40, 40, 40, 40]));
        Assert.True(Gerechtigkeit.Zuschlag([160, 0, 0, 0]) > Gerechtigkeit.Zuschlag([80, 80, 0, 0]));

        Stufeneinteilung gerecht = Stufeneinteilung.AusText((Stufeneinteilung.Standard with { Gerecht = true }).Text());
        Assert.True(gerecht.Gerecht);
        Assert.False(Stufeneinteilung.AusText(Stufeneinteilung.Standard.Text()).Gerecht);
        Assert.All(new Abkuehlgewichte(Stufeneinteilung.Standard, [], Berechnungsoptionen.Standard).Lasten, l => Assert.Equal(0, l));
        Assert.Contains(new Abkuehlgewichte(gerecht, [], Berechnungsoptionen.Standard).Lasten, l => l > 0);
    }

    private static Staffel LeereStaffel(string datei)
    {
        string pfad = Path.Combine(Testdaten.Referenz, "eingabe", datei);
        DatenKnoten stand = ClickTtNachPlanDaten.Laden(pfad);
        string modifikationen = Path.ChangeExtension(pfad, ".modifications");
        if (File.Exists(modifikationen))
        {
            stand.Zusammenfuehren(PlanDatenDatei.Laden(modifikationen));
        }

        return StaffelAbbildung.AusPlanDaten(stand) with { BestehenderSpielplan = [] };
    }
}
