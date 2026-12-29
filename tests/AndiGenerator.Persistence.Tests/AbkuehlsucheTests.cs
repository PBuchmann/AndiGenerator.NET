// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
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

    /// <summary>Koppeln als Paar verlegen (nach der Wertung des Meinl-Generators): Die Kette zählt weiter richtig und bleibt bei erlaubten Plänen.</summary>
    /// <param name="datei">Die Staffel.</param>
    [Theory]
    [InlineData("R26_Liga mit Koppelterminen.xml")]
    [InlineData("R22_Verbandsliga_Rheinland_Süd-West.xml")]
    public void Paare_verlegen_zaehlt_richtig(string datei)
    {
        Staffel staffel = LeereStaffel(datei);
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        Stufeneinteilung einteilung = Verbandsprofil.EinteilungWieMeinl(Verband.Alle.First(v => v.Kennung == "dttb"))!.Vervollstaendigt();
        var kette = new Abkuehlkette(new KernPlan(RefPlan.Laden(staffel, optionen)), new Abkuehlgewichte(einteilung, [], optionen), 3);
        for (double temperatur = 100; temperatur > 2; temperatur *= 0.7)
        {
            kette.Rechnen(temperatur, 3_000);
            int mitgezaehlt = kette.Wert;
            kette.Strenge(1);
            Assert.Equal(kette.Wert, mitgezaehlt);
        }

        var plan = new KernPlan(RefPlan.Laden(staffel, optionen));
        plan.LoesungUebernehmen(kette.Bester);
        plan.Zuruecksetzen();
        plan.Sortieren();
        Assert.All(Enumerable.Range(0, plan.AnzahlErlaubt).Where(s => plan.Datum[s] != 0.0), s => Assert.True(plan.SpielIstGueltig(s)));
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

    /// <summary>Der Anfang der Kurve auf der Seite „Ihr Plan“: fast alle Spiele haben einen erlaubten Termin, mehr aber auch nicht.</summary>
    [Fact]
    public void Zufallsplan_ist_erlaubt_aber_schlecht()
    {
        Staffel staffel = LeereStaffel("R2_4__Kreisklasse_Gruppe_A (2).xml");
        IReadOnlyList<Spiel> plan = Zufallsplan.Bilden(staffel, Berechnungsoptionen.Standard, 1);
        Assert.True(plan.Count(s => s.Zeitpunkt is null) <= plan.Count / 10);
        Assert.Equal(plan, Zufallsplan.Bilden(staffel, Berechnungsoptionen.Standard, 1));
        Planbewertung bewertung = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, Berechnungsoptionen.Standard);
        Assert.Equal(0, bewertung.UngueltigeSpiele);
        Planpunkte punkte = Abkuehlsuche.Rangpunkte(Berechnungsoptionen.Standard, Stufeneinteilung.FuerStaffel(staffel), [], bewertung);
        Assert.True(punkte.Summe > 1000);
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

    /// <summary>
    /// Ausweichtermine beim „Guten Plan“ (Peter, 28.12.2026): Der erste einer Mannschaft kostet wenig, jeder weitere mehr als eine lange
    /// Serie. Die Kette zählt so wie die Bewertung des Plans.
    /// </summary>
    [Fact]
    public void Jeder_weitere_Ausweichtermin_einer_Mannschaft_ist_teuer()
    {
        Staffel staffel = LeereStaffel("R24_Liga mit 11 Mannschaften und 40km Regel.xml");
        Stufeneinteilung einteilung = Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, Verbandsprofil.Gewaehlt(Verband.Finden("dttb"), null));
        Assert.Equal(3, einteilung.Vorgabengewicht(Kostenkriterium.Ausweichtermine));
        Assert.True(einteilung.Wiederholungsgewicht(Kostenkriterium.Ausweichtermine) > einteilung.Vorgabengewicht(Kostenkriterium.WechselSerie));
        Assert.Equal(0, Stufeneinteilung.Standard.Wiederholungsgewicht(Kostenkriterium.Ausweichtermine));

        // Jeder zweite Heimtermin ist nur ein Ausweichtermin: So muss es mehr als einen je Mannschaft geben.
        staffel = staffel with
        {
            Kriterienstufen = einteilung.Text(),
            Mannschaften = [.. staffel.Mannschaften.Select(m => m with { Heimspieltermine = [.. m.Heimspieltermine.Select((h, i) => h with { Ausweichtermin = i % 2 == 0 })] })],
        };
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        var gewichte = new Abkuehlgewichte(einteilung, [Kostenkriterium.Ausweichtermine, Kostenkriterium.WechselSerie], optionen);
        var kette = new Abkuehlkette(new KernPlan(RefPlan.Laden(staffel, optionen)), gewichte, 5);
        kette.Rechnen(8, 20_000);
        int mitgezaehlt = kette.Wert;
        kette.Strenge(1);
        Assert.Equal(kette.Wert, mitgezaehlt);

        var plan = new KernPlan(RefPlan.Laden(staffel, optionen));
        plan.LoesungUebernehmen(kette.Bester);
        plan.Zuruecksetzen();
        plan.Sortieren();
        int[] ausweich = [.. Enumerable.Range(0, staffel.Mannschaften.Count).Select(t => plan.Verstoesse(t, Kostenkriterium.Ausweichtermine))];
        Assert.Contains(ausweich, n => n > 1);
        int erwartet = (3 * ausweich.Sum()) + (97 * ausweich.Sum(n => Math.Max(0, n - 1))) + (50 * plan.WechselSerie());
        Assert.Equal(erwartet, (kette.BesterWert / 1_000_000L) % 10_000);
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
