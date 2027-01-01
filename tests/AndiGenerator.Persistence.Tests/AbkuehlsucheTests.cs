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
    /// <summary>Ohne Koppeln beginnen die Ketten bei der Wertung wie Meinl kühl (31.12.2026): Heiß schmilzt der ganze Plan, und dort entscheidet sich nichts.</summary>
    [Fact]
    public void Ohne_Koppeln_beginnen_die_Ketten_kuehl()
    {
        static double Heiss(bool kuehl) => new Abkuehlvorrat([-1], new Random(1), 1200, kuehl).Naechster(1).Heiss;
        Assert.Equal(20, Heiss(kuehl: true), 1e-9);
        Assert.Equal(480, Heiss(kuehl: false), 1e-9);
    }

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
        Abkuehlkette kette = Abkuehlkette.AusPlan(RefPlan.Laden(staffel, optionen), gewichte, 5);
        long start = kette.BesterWert;

        for (double temperatur = 40; temperatur > 2; temperatur *= 0.8)
        {
            kette.Rechnen(temperatur, 5_000);
        }

        NeuGezaehltGleich(kette);
        Assert.True(kette.BesterWert < start);

        KernPlan plan = Kern(staffel, optionen, gewichte, kette.Bester);
        double[] anzahl = new double[Stufeneinteilung.AnzahlKriterien];
        Stufenwert ganz = plan.StufenBewerten(einteilung.AlsFeld(), anzahl, new double[Stufeneinteilung.AnzahlKriterien]);
        long rest = kette.BesterWert;
        Assert.Equal(ganz.Harte, rest / 10_000_000_000_000_000L);
        Assert.Equal(ganz.A, (rest / 10_000_000_000_000L) % 1000);
        Assert.Equal(ganz.B, (rest / 10_000_000_000L) % 1000);
    }

    /// <summary>Eine Grenze (Nachoptimieren) zählt vor den Wünschen, und die Pflicht wird dabei nicht schlechter; gezählt wird weiter richtig.</summary>
    /// <param name="datei">Die Staffel.</param>
    [Theory]
    [InlineData("R2_4__Kreisklasse_Gruppe_A (2).xml")]
    [InlineData("R26_Liga mit Koppelterminen.xml")]
    public void Kette_haelt_Grenzen_ein(string datei)
    {
        Staffel staffel = LeereStaffel(datei);
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        Stufeneinteilung einteilung = Stufeneinteilung.FuerStaffel(staffel).Vervollstaendigt();
        var ohne = new Abkuehlgewichte(einteilung, [], optionen);
        Abkuehlkette vorher = Abkuehlkette.AusPlan(RefPlan.Laden(staffel, optionen), ohne, 5);
        Abkuehlen(vorher);
        double[] alt = Anzahlen(vorher, ohne);
        int wechsel = (int)alt[(int)Kostenkriterium.WechselFenster];
        Assert.True(wechsel >= 4);

        Dictionary<Kostenkriterium, int> grenzen = einteilung.A.Where(Stufeneinteilung.HatAnzahl).ToDictionary(k => k, k => (int)alt[(int)k]);
        int hoechstens = wechsel * 2 / 3;
        grenzen[Kostenkriterium.WechselFenster] = hoechstens;
        var mit = new Abkuehlgewichte(einteilung, [], optionen, grenzen: grenzen);
        Assert.Equal(1, mit.Grenzen.Count(g => !g.Pflicht));
        var kette = new Abkuehlkette(new Schnelldaten(Schnelldaten.Bereinigt(new KernPlan(RefPlan.Laden(staffel, optionen))), mit), 7);
        kette.Uebernehmen(vorher.Bester);
        kette.BestenVergessen();
        long anfang = kette.BesterWert;
        Abkuehlen(kette);
        NeuGezaehltGleich(kette);

        double[] neu = Anzahlen(kette, mit);
        Assert.True(kette.BesterWert < anfang);
        Assert.InRange(neu[(int)Kostenkriterium.WechselFenster], 0, hoechstens);
        Assert.All(einteilung.A.Where(Stufeneinteilung.HatAnzahl), k => Assert.True(neu[(int)k] <= alt[(int)k], k.ToString()));

        static void Abkuehlen(Abkuehlkette kette)
        {
            for (double temperatur = 40; temperatur > 2; temperatur *= 0.9)
            {
                kette.Rechnen(temperatur, 20_000);
            }
        }

        double[] Anzahlen(Abkuehlkette kette, Abkuehlgewichte g)
        {
            IReadOnlyList<Spiel> plan = new Schnelldaten(Schnelldaten.Bereinigt(new KernPlan(RefPlan.Laden(staffel, optionen))), g).Plan(kette.Bester);
            return Stufeneinteilung.Anzahlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen)).Anzahl;
        }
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
        Planpunkte punkte = Abkuehlsuche.Rangpunkte(Berechnungsoptionen.Standard, Stufeneinteilung.FuerStaffel(staffel), [], bewertung, Ranggewichte.Belastung);
        Assert.True(punkte.Summe > 1000);
    }

    /// <summary>
    /// Die Strafpunkte zählen dasselbe wie die Suche (Peter, 01.01.2027: „eine Punktzahl pro Plan“); sonst nennte die Liste einen anderen Plan
    /// den besten als das Programm.
    /// </summary>
    /// <param name="datei">Die Klasse.</param>
    [Theory]
    [InlineData("R2_4__Kreisklasse_Gruppe_A (2).xml")]
    [InlineData("R21_Verbandsoberliga (1).xml")]
    public void Strafpunkte_zaehlen_wie_die_Suche(string datei)
    {
        Staffel staffel = LeereStaffel(datei);
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        Verband verband = Verband.Finden("rttvr");
        Stufeneinteilung basis = Verbandsprofil.MitVorrang(Verbandsprofil.MitParallelen(Verbandsprofil.Einteilung(verband), true), verband);
        bool koppeln = Schwerpunkte.MitKoppeln(staffel, optionen);
        Stufeneinteilung einteilung = Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, basis, koppeln);
        Kostenkriterium[] vorgaben = [.. Schwerpunkte.Vorgaben(Schwerpunkt.Wuensche, basis, koppeln).Keys];
        var gewichte = new Abkuehlgewichte(einteilung.Vervollstaendigt(), vorgaben, optionen);
        IReadOnlyList<Spiel>[] plaene = [.. Enumerable.Range(1, 40).Select(i => Zufallsplan.Bilden(staffel, optionen, i)).Where(p => p.All(s => s.Zeitpunkt is not null)).Take(4)];
        Assert.Equal(4, plaene.Length);
        foreach (IReadOnlyList<Spiel> plan in plaene)
        {
            Staffel mitPlan = staffel with { BestehenderSpielplan = plan, Kriterienstufen = basis.Text() };
            Planbewertung bewertung = Referenzbewertung.Bewerten(mitPlan, optionen);
            long rang = Abkuehlkette.AusPlan(RefPlan.Laden(mitPlan, optionen), gewichte, 0).BesterWert;
            double erwartet = ((rang / 10_000_000_000_000) * (double)Abkuehlsuche.PunktePflicht)
                + (((rang / 10_000_000_000) % 1000) * 100.0 * Stufeneinteilung.Vorangewicht)
                + (((rang / 1_000_000) % 10_000) * 100.0)
                + (rang % 1_000_000);
            Assert.Equal(erwartet, Abkuehlsuche.Strafpunkte(optionen, einteilung, vorgaben, bewertung).Summe, 2);
        }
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

    /// <summary>
    /// Vier Sperrtermine sind in dieser Klasse unvermeidbar. Die Suche ließ lieber eins der Spiele ganz weg, und das Programm zeigte dann gar
    /// keinen Plan (31.12.2026).
    /// </summary>
    [Fact]
    public void Ein_Spiel_faellt_nie_fuer_einen_Sperrtermin_weg()
    {
        Staffel staffel = LeereStaffel("Bezirksoberliga_Rheinhessen_Nord (2).xml");
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        var gewichte = new Abkuehlgewichte(Verbandsprofil.EinteilungWieMeinl(Verband.Finden("dttb"))!.Vervollstaendigt(), [], optionen, [Kostenkriterium.Sperrtermine, Kostenkriterium.SperrtermineViele]);
        Abkuehlkette kette = Abkuehlkette.AusPlan(RefPlan.Laden(staffel, optionen), gewichte, 1);
        for (double temperatur = 480; temperatur > 2; temperatur *= 0.9)
        {
            kette.Rechnen(temperatur, 5_000);
        }

        int[] voll = [.. kette.Bester];
        (long unterwegs, long bester) = Werte(voll);
        foreach (int s in Enumerable.Range(0, voll.Length).Where(i => voll[i] >= 0))
        {
            (long ohneUnterwegs, long ohneBester) = Werte([.. voll.Select((w, i) => i == s ? -1 : w)]);
            Assert.True(ohneUnterwegs > unterwegs, $"Spiel {s}: {ohneUnterwegs} statt {unterwegs}");
            Assert.True(ohneBester > bester);
        }

        (long Unterwegs, long Bester) Werte(int[] plan)
        {
            kette.Uebernehmen(plan);
            kette.BestenVergessen();
            return (kette.Wert, kette.BesterWert);
        }
    }

    /// <summary>Bis zum Beweis bei Koppeln und Serien rechnet in Klassen mit Koppeln nur die Hälfte der Fäden (31.12.2026).</summary>
    [Fact]
    public void Wartende_Faeden_rechnen_erst_nach_dem_Beweis()
    {
        Assert.Equal([1, 1, 1, 2, 4, 6, 8], new[] { 1, 2, 3, 4, 8, 12, 16 }.Select(Schwerpunktsuche.KerneBisBeweis));

        Staffel staffel = LeereStaffel("R2_4__Kreisklasse_Gruppe_A (2).xml");
        using var suche = new Abkuehlsuche(staffel, Berechnungsoptionen.Standard, Stufeneinteilung.FuerStaffel(staffel), [], 3, _ => { }) { Aktiv = 1 };
        Assert.True(SpinWait.SpinUntil(() => suche.Bewegung().Versuche.Count >= 2, TimeSpan.FromSeconds(60)));
        Assert.Single(suche.Bewegung().Kerne);

        suche.Aktiv = 12;
        Assert.Equal(3, suche.Aktiv);
        Assert.True(SpinWait.SpinUntil(() => suche.Bewegung().Kerne.Count(k => k > 0) == 3, TimeSpan.FromSeconds(60)));
    }

    /// <summary>Einen Plan des Lösers nimmt die Suche auf: Danach meldet sie nur noch bessere.</summary>
    [Fact]
    public void Suche_macht_von_einem_eingespielten_Plan_aus_weiter()
    {
        Staffel staffel = LeereStaffel("R26_Liga mit Koppelterminen.xml");
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        var gewichte = new Abkuehlgewichte(Stufeneinteilung.FuerStaffel(staffel).Vervollstaendigt(), [], optionen);
        Abkuehlkette kette = Abkuehlkette.AusPlan(RefPlan.Laden(staffel, optionen), gewichte, 1);
        for (double temperatur = 40; temperatur > 2; temperatur *= 0.9)
        {
            kette.Rechnen(temperatur, 20_000);
        }

        var daten = new Schnelldaten(Schnelldaten.Bereinigt(new KernPlan(RefPlan.Laden(staffel, optionen))), gewichte);
        var gemeldet = new List<IReadOnlyList<Spiel>>();
        using (var suche = new Abkuehlsuche(staffel, optionen, Stufeneinteilung.FuerStaffel(staffel), [], 2, gemeldet.Add))
        {
            suche.Einspielen(daten.Plan(kette.Bester));
            Assert.True(SpinWait.SpinUntil(() => suche.Bewegung().Versuche.Count >= 4, TimeSpan.FromSeconds(60)));
        }

        Assert.All(gemeldet.TakeLast(1), p => Assert.True(Abkuehlkette.AusPlan(RefPlan.Laden(staffel with { BestehenderSpielplan = p }, optionen), gewichte, 0).BesterWert <= kette.BesterWert));
    }

    /// <summary>
    /// Ein Plan des Lösers mit besseren Koppeln wird geglättet, auch wenn er insgesamt noch schlechter ist (31.12.2026): Die Suche macht von ihm
    /// aus weiter, und die Koppeln bleiben.
    /// </summary>
    [Fact]
    public void Suche_glaettet_einen_Plan_mit_besseren_Koppeln()
    {
        Staffel staffel = LeereStaffel("R26_Liga mit Koppelterminen.xml");
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        Stufeneinteilung einteilung = Verbandsprofil.EinteilungWieMeinl(Verband.Finden("dttb"))!.Vervollstaendigt();
        staffel = staffel with { Kriterienstufen = einteilung.Text() };
        var gewichte = new Abkuehlgewichte(einteilung, [], optionen);
        Abkuehlkette kette = Abkuehlkette.AusPlan(RefPlan.Laden(staffel, optionen), gewichte, 1);
        for (double temperatur = 480; temperatur > 60; temperatur *= 0.9)
        {
            kette.Rechnen(temperatur, 20_000);
        }

        List<Spiel> plan = new Schnelldaten(Schnelldaten.Bereinigt(new KernPlan(RefPlan.Laden(staffel, optionen))), gewichte).Plan(kette.Bester);
        var gemeldet = new List<IReadOnlyList<Spiel>>();
        using (var suche = new Abkuehlsuche(staffel, optionen, einteilung, [], 1, gemeldet.Add))
        {
            suche.Glaetten(plan);
            Assert.True(SpinWait.SpinUntil(() => suche.Bewegung().Versuche.Count >= 1, TimeSpan.FromSeconds(60)));
        }

        Assert.True(Offen(gemeldet[^1]) <= Offen(plan));
        Assert.True(Abkuehlkette.AusPlan(RefPlan.Laden(staffel with { BestehenderSpielplan = gemeldet[^1] }, optionen), gewichte, 0).BesterWert < kette.BesterWert);

        double Offen(IReadOnlyList<Spiel> p) => Stufeneinteilung.Anzahlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = p }, optionen)).Anzahl[(int)Kostenkriterium.Auswaertskoppel];
    }

    /// <summary>Ist der beste Plan ein geglätteter des Lösers, geht es meist kühl von ihm aus weiter, sonst gingen seine Koppeln wieder verloren.</summary>
    [Fact]
    public void Vom_Plan_des_Loesers_geht_es_kuehl_weiter()
    {
        static int KuehlVonDort(bool vomLoeser)
        {
            var vorrat = new Abkuehlvorrat([-1, -1, -1], new Random(1), 1200);
            vorrat.Aufnehmen([4, 5, 6], 600, vonVorn: true);
            vorrat.Aufnehmen([1, 2, 3], 500, vonVorn: false, vomLoeser);
            return Enumerable.Range(0, 200).Select(_ => vorrat.Naechster(1)).Count(a => a.Von is not null && a.Heiss <= 13);
        }

        Assert.InRange(KuehlVonDort(vomLoeser: true), 110, 180);
        Assert.InRange(KuehlVonDort(vomLoeser: false), 0, 60);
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
    /// Ausweichtermine beim „Besten Plan“ (Peter, 28.12.2026): Der erste einer Mannschaft kostet wenig, jeder weitere mehr als eine lange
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
        Abkuehlkette kette = Abkuehlkette.AusPlan(RefPlan.Laden(staffel, optionen), gewichte, 5);
        kette.Rechnen(30, 60_000);
        NeuGezaehltGleich(kette);

        KernPlan plan = Kern(staffel, optionen, gewichte, kette.Bester);
        int[] ausweich = [.. Enumerable.Range(0, staffel.Mannschaften.Count).Select(t => plan.Verstoesse(t, Kostenkriterium.Ausweichtermine))];
        Assert.Contains(ausweich, n => n > 1);
        int erwartet = (3 * ausweich.Sum()) + (97 * ausweich.Sum(n => Math.Max(0, n - 1))) + (50 * plan.WechselSerie());
        Assert.Equal(erwartet, (kette.BesterWert / 1_000_000L) % 10_000);
    }

    /// <summary>
    /// Der schnelle Plan zählt je Mannschaft und Kriterium dasselbe wie der Rechenkern und erlaubt dieselben Termine, mit jeder Wertung
    /// (31.12.2026).
    /// </summary>
    /// <param name="datei">Die Staffel.</param>
    /// <param name="verband">Der Verband.</param>
    /// <param name="wieMeinl">Mit der Wertung des Meinl-Generators.</param>
    [Theory]
    [InlineData("R2_4__Kreisklasse_Gruppe_A (2).xml", "httv", true)]
    [InlineData("R2_4__Kreisklasse_Gruppe_A (2).xml", "rttvr", false)]
    [InlineData("R26_Liga mit Koppelterminen.xml", "dttb", true)]
    [InlineData("R26_Liga mit Koppelterminen.xml", "dttb", false)]
    [InlineData("R25_Liga mit 2 Mannschaften aus einem Verein.xml", "dttb", false)]
    [InlineData("R24_Liga mit 11 Mannschaften und 40km Regel.xml", "rttvr", false)]
    [InlineData("Verbandsoberliga (1).xml", "dttb", true)]
    [InlineData("Verbandsoberliga (1).xml", "dttb", false)]
    public void Schneller_Plan_zaehlt_wie_der_Rechenkern(string datei, string verband, bool wieMeinl)
    {
        Verband v = Verband.Finden(verband);
        Stufeneinteilung einteilung = ((wieMeinl ? Verbandsprofil.EinteilungWieMeinl(v) : null) ?? Verbandsprofil.Einteilung(v)).Vervollstaendigt();
        Staffel staffel = LeereStaffel(datei) with { Kriterienstufen = einteilung.Text() };
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        var gewichte = new Abkuehlgewichte(einteilung, [], optionen);
        Abkuehlkette kette = Abkuehlkette.AusPlan(RefPlan.Laden(staffel, optionen), gewichte, 7);
        var daten = new Schnelldaten(Schnelldaten.Bereinigt(new KernPlan(RefPlan.Laden(staffel, optionen))), gewichte);
        var zufall = new Random(1);
        int[] z = new int[Schnellplan.Kriterien];
        foreach (double temperatur in new double[] { 300, 60, 20 })
        {
            kette.Rechnen(temperatur, 60_000);
            KernPlan kern = Kern(staffel, optionen, gewichte, kette.Bester);
            var plan = new Schnellplan(daten);
            foreach (int s in daten.Beweglich.Where(s => kette.Bester[s] >= 0))
            {
                plan.Setzen(s, kette.Bester[s]);
            }

            plan.Uebernehmen();
            Assert.DoesNotContain(-1, plan.Termin);
            for (int t = 0; t < daten.N; t++)
            {
                plan.Zaehlen(t, z);
                Assert.All(gewichte.Kriterien, k => Assert.Equal(k == Kostenkriterium.DreiTageAbstand && gewichte.EngeNachTagen ? kern.DichteTage(t) : kern.Verstoesse(t, k), z[(int)k]));
            }

            Assert.Equal(kern.TeamsNichtAmAnfang(), Enumerable.Range(0, daten.N).Sum(plan.NichtAmAnfang));
            for (int i = 0; i < 2_000; i++)
            {
                int s = daten.Beweglich[zufall.Next(daten.Beweglich.Length)];
                int[] termine = daten.TermineJeRunde[(daten.Heim[s] * daten.Runden) + zufall.Next(daten.Runden)];
                int w = termine[zufall.Next(termine.Length)];
                bool frei = kern.WunschSpiel[w] < 0 || kern.WunschSpiel[w] == s;
                plan.Entfernen(s);
                Assert.Equal(frei && kern.TerminIstGueltig(w, s, s, false), plan.Passt(s, w));
                plan.Zuruecknehmen();
                Assert.Equal(kette.Bester[s], plan.Termin[s]);
            }

            kette.BestenVergessen();
        }
    }

    private static KernPlan Kern(Staffel staffel, Berechnungsoptionen optionen, Abkuehlgewichte gewichte, int[] termine)
    {
        var daten = new Schnelldaten(Schnelldaten.Bereinigt(new KernPlan(RefPlan.Laden(staffel, optionen))), gewichte);
        KernPlan plan = Schnelldaten.Bereinigt(new KernPlan(RefPlan.Laden(staffel with { BestehenderSpielplan = daten.Plan(termine) }, optionen)));
        plan.Sortieren();
        return plan;
    }

    /// <summary>Was die Kette Zug um Zug mitzählt, muss stimmen, wenn sie alles neu zählt.</summary>
    private static void NeuGezaehltGleich(Abkuehlkette kette)
    {
        int mitgezaehlt = kette.Wert;
        kette.Strenge(2);
        kette.Strenge(1);
        Assert.Equal(kette.Wert, mitgezaehlt);
    }

    private static Staffel LeereStaffel(string datei)
    {
        string pfad = Path.Combine(Testdaten.Referenz, "eingabe", datei);
        pfad = File.Exists(pfad) ? pfad : Testdaten.Datei(datei);
        DatenKnoten stand = ClickTtNachPlanDaten.Laden(pfad);
        string modifikationen = Path.ChangeExtension(pfad, ".modifications");
        if (File.Exists(modifikationen))
        {
            stand.Zusammenfuehren(PlanDatenDatei.Laden(modifikationen));
        }

        return StaffelAbbildung.AusPlanDaten(stand) with { BestehenderSpielplan = [] };
    }
}
