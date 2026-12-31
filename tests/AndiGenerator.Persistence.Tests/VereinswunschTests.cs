// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Text;
using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Persistence.ClickTt;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Persistence.Tests;

/// <summary>„Zusammen mit“ und „im Wechsel mit“ (Peter, 25.12.2026; HTTV, click-TT <c>together</c> und <c>avoid</c>) an einer erfundenen Staffel.</summary>
public sealed class VereinswunschTests
{
    [Fact]
    public void Wuensche_und_Wochentage_kommen_aus_click_TT()
    {
        Staffel staffel = Laden();
        Nachbarmannschaft partner = Assert.Single(Mannschaft(staffel, "Astadt").Nachbarmannschaften, n => n.Wunsch != Vereinswunsch.Keiner);
        Assert.Equal((Vereinswunsch.Zusammen, "Damen", 4), (partner.Wunsch, partner.Geschlecht, partner.Spiele.Count(s => s.Heim == partner.Name)));

        // Die andere Mannschaft spielt in derselben Staffel und steht nicht unter „sisterTeams“.
        Nachbarmannschaft eigene = Assert.Single(Mannschaft(staffel, "Bdorf II").Nachbarmannschaften);
        Assert.Equal((Vereinswunsch.ImWechsel, "Bdorf"), (eigene.Wunsch, eigene.Name));

        // Astadt spielt nur samstags und sonntags: Freitags hat Dheim Heimtermine, sie sind für Astadt gesperrt.
        Assert.NotEmpty(Mannschaft(staffel, "Astadt").Sperrtermine);
        Assert.All(Mannschaft(staffel, "Astadt").Sperrtermine, t => Assert.Equal(DayOfWeek.Friday, t.DayOfWeek));
        Assert.Empty(Mannschaft(staffel, "Bdorf").Sperrtermine);

        Staffel zurueck = StaffelAbbildung.AusPlanDaten(StaffelAbbildung.NachPlanDaten(staffel));
        Assert.Equal(Wuensche(staffel), Wuensche(zurueck));
        Assert.True(Verbandsprofil.NachVereinswuenschen(staffel));

        // Astadt hat drei Heimspiele, die Damen vier Heimtage.
        IReadOnlyList<string> zeilen = Vereinswunschpruefung.Zeilen(staffel, Berechnungsoptionen.Standard);
        Assert.Contains(zeilen, z => z.StartsWith("Astadt zusammen mit", StringComparison.Ordinal) && z.EndsWith("mindestens 1 nicht erfüllbar", StringComparison.Ordinal));
        Assert.Contains(zeilen, z => z.EndsWith("dieselbe Staffel, kein gemeinsamer Spieltag außer gegeneinander", StringComparison.Ordinal));
        Assert.Contains(zeilen, z => z.StartsWith("Dheim im Wechsel mit", StringComparison.Ordinal) && z.Contains("noch nicht prüfbar", StringComparison.Ordinal));
    }

    [Fact]
    public void Gezaehlt_werden_fehlende_gemeinsame_und_ungewollte_gemeinsame_Heimtage()
    {
        // Astadt hat an zwei der vier Heimtage der Damen Heimspiel und einmal ohne sie (zählt nicht). Bdorf und
        // Bdorf II spielen zweimal am selben Tag: einmal beide daheim, einmal daheim und auswärts. Das Spiel gegeneinander zählt nicht.
        Staffel staffel = Laden();
        staffel = staffel with
        {
            BestehenderSpielplan =
            [
                new(new DateTime(2025, 9, 6, 18, 0, 0, DateTimeKind.Unspecified), "Astadt", "Dheim", string.Empty),
                new(new DateTime(2025, 9, 20, 18, 0, 0, DateTimeKind.Unspecified), "Astadt", "Bdorf", string.Empty),
                new(new DateTime(2025, 9, 27, 18, 0, 0, DateTimeKind.Unspecified), "Astadt", "Bdorf II", string.Empty),
                new(new DateTime(2025, 10, 4, 18, 0, 0, DateTimeKind.Unspecified), "Bdorf", "Dheim", string.Empty),
                new(new DateTime(2025, 10, 4, 18, 0, 0, DateTimeKind.Unspecified), "Bdorf II", "Astadt", string.Empty),
                new(new DateTime(2025, 10, 11, 18, 0, 0, DateTimeKind.Unspecified), "Bdorf", "Bdorf II", string.Empty),
                new(new DateTime(2026, 1, 31, 18, 0, 0, DateTimeKind.Unspecified), "Bdorf", "Astadt", string.Empty),
                new(new DateTime(2026, 1, 31, 17, 0, 0, DateTimeKind.Unspecified), "Dheim", "Bdorf II", string.Empty),
            ],
        };
        Planbewertung b = Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard);
        Assert.Equal(2, Anzahl(b, "Astadt"));
        Assert.Equal(2, Anzahl(b, "Bdorf II"));
        Assert.Equal(0, Anzahl(b, "Bdorf"));
        Assert.Equal(0, Anzahl(b, "Dheim"));
    }

    /// <summary>Die Abkühlsuche zählt nur, was ein Zug ändert, auch wenn sich nur die Spiele des Partners ändern.</summary>
    [Fact]
    public void Suche_zaehlt_wie_die_Bewertung()
    {
        Stufeneinteilung einteilung = Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, Verbandsprofil.EinteilungNachVereinswuenschen());
        Staffel staffel = Laden() with { Kriterienstufen = einteilung.Text() };
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        var gewichte = new Abkuehlgewichte(einteilung, [], optionen);
        Abkuehlkette kette = Abkuehlkette.AusPlan(RefPlan.Laden(staffel, optionen), gewichte, 3);
        for (double temperatur = 300; temperatur > 2; temperatur *= 0.8)
        {
            kette.Rechnen(temperatur, 2_000);
            int mitgezaehlt = kette.Wert;
            kette.Strenge(2);
            kette.Strenge(1);
            Assert.Equal(kette.Wert, mitgezaehlt);
        }

        var daten = new Schnelldaten(Schnelldaten.Bereinigt(new KernPlan(RefPlan.Laden(staffel, optionen))), gewichte);
        List<Spiel> spiele = daten.Plan(kette.Bester);
        KernPlan plan = Schnelldaten.Bereinigt(new KernPlan(RefPlan.Laden(staffel with { BestehenderSpielplan = spiele }, optionen)));
        Stufenwert ganz = plan.StufenBewerten(einteilung.AlsFeld(), new double[Stufeneinteilung.AnzahlKriterien], new double[Stufeneinteilung.AnzahlKriterien]);
        Assert.Equal(ganz.A, (kette.BesterWert / 10_000_000_000_000L) % 1000);
        Assert.Equal(ganz.B, (kette.BesterWert / 10_000_000_000L) % 1000);

        // Der Feinschliff nach Meinls Preisen, dazu der Zuschlag für die Verteilung auf die Mannschaften.
        int[] lasten = Gerechtigkeit.Lasten(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = spiele }, optionen));
        Assert.Equal(ganz.CAnzahl + Gerechtigkeit.Zuschlag(lasten, wieMeinl: true), kette.BesterWert % 1_000_000L);
    }

    /// <summary>Die Punkte des Meinl-Generators: jeder Verstoß mit seinem Preis, dazu die halbe Standardabweichung der Mannschaften.</summary>
    [Fact]
    public void Gewertet_wird_mit_den_Preisen_von_Meinl()
    {
        static Spiel Am(int jahr, int monat, int tag, string heim, string gast) => new(new DateTime(jahr, monat, tag, 18, 0, 0, DateTimeKind.Unspecified), heim, gast, string.Empty);

        // Beide Paarungen haben Hin- und Rückspiel 77 Tage auseinander; in jeder Runde spielen in der letzten Woche nur zwei der vier Mannschaften.
        Stufeneinteilung einteilung = Verbandsprofil.EinteilungNachVereinswuenschen();
        Staffel staffel = Laden() with
        {
            Kriterienstufen = einteilung.Text(),
            BestehenderSpielplan = [Am(2025, 11, 8, "Dheim", "Bdorf"), Am(2025, 11, 15, "Astadt", "Bdorf II"), Am(2026, 1, 24, "Bdorf", "Dheim"), Am(2026, 1, 31, "Bdorf II", "Astadt")],
        };
        Planbewertung b = Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard);
        double[] anzahl = Stufeneinteilung.Anzahlen(b).Anzahl;
        Assert.Equal(2, anzahl[(int)Kostenkriterium.AbstandHeimAuswaerts] / 2);
        Assert.Equal(4, anzahl[(int)Kostenkriterium.LetzterSpieltagLaenge]);

        // Ohne diese Einteilung gilt die Wertung nicht.
        Assert.False(Referenzbewertung.Bewerten(staffel with { Kriterienstufen = string.Empty }, Berechnungsoptionen.Standard).Zusatz!.WieMeinl);

        // Je Paarung 988 und je fehlender Mannschaft 1.235, dazu die übrigen Verstöße.
        (int punkte, int zuschlag) = Meinlwertung.Strafpunkte(b);
        double uebrige = (anzahl[(int)Kostenkriterium.GleicheHeimtermine] * 34783) + (anzahl[(int)Kostenkriterium.Spielverteilung] * 124)
            + (anzahl[(int)Kostenkriterium.UngleichHeimAuswaerts] * 34568) + (anzahl[(int)Kostenkriterium.Pflichtspieltage] * 69566);
        Assert.Equal((2 * 988) + (4 * 1235) + (anzahl[(int)Kostenkriterium.WechselFenster] * 494) + uebrige, punkte - zuschlag, 1.0);
        Assert.Equal(2, Gerechtigkeit.Zuschlag([0, 8], wieMeinl: true));

        // Die Aufteilung für die Seite „Ihr Plan“ ergibt zusammen dieselben Punkte, und die Zahlen der Mannschaften ergeben die des Plans.
        Planpunkte p = Meinlwertung.Aufteilung(b);
        Assert.Equal(punkte, p.Summe, 1.0);
        Assert.Equal(b.Mannschaften.Count, p.JeMannschaft.Count);
        int[] jeMannschaft = Gerechtigkeit.JeMannschaft(b, Kostenkriterium.LetzterSpieltagLaenge);
        Assert.True(jeMannschaft.Length == 0 || jeMannschaft.Sum() == 4);
        Assert.Equal((83, 89), (Meinlwertung.TageHinRueck(90), Meinlwertung.TageHinRueck(96)));
    }

    /// <summary>Im BaTTV zählt Meinl mit denselben Preisen, aber Pausen erst ab 21 Tagen und enge Spiele nach dem Mindestabstand (Peter, 27.12.2026).</summary>
    [Fact]
    public void Im_BaTTV_gelten_andere_Tage_aber_dieselben_Preise()
    {
        Stufeneinteilung battv = Verbandsprofil.EinteilungWieMeinl(Verband.Finden("battv"))!;
        Assert.EndsWith(";M:21", battv.Text(), StringComparison.Ordinal);
        Assert.Equal(21, Stufeneinteilung.AusText(battv.Text()).MeinlHoechstpause);
        Assert.EndsWith(";M:Ja", Verbandsprofil.EinteilungNachVereinswuenschen().Text(), StringComparison.Ordinal);
        Assert.Equal((1, 3, 0), (Meinlwertung.DichterAbstand(4, 5, false), Meinlwertung.DichterAbstand(2, 5, false), Meinlwertung.DichterAbstand(5, 5, false)));
        Assert.Equal((10, 7), (Meinlwertung.DichterAbstand(2, 5, true), Meinlwertung.DichterAbstand(5, 5, true)));
        Assert.Equal((10, 100), (Meinlwertung.Preis(Kostenkriterium.DreiTageAbstand, battv.Meinl), Meinlwertung.Preis(Kostenkriterium.DreiTageAbstand)));
        Assert.Equal(Meinlwerte.Mindestabstand, Stufeneinteilung.AusText((battv with { MeinlHoechstpause = 14 }).Text()).Meinl);
        Assert.Null(Verbandsprofil.EinteilungWieMeinl(Verband.Rttvr));
    }

    /// <summary>Meinl erlaubt auch in kleinen Klassen nur 14 Tage Pause (31.12.2026); beim „Besten Plan“ zählt dort der mittlere Abstand der Spiele.</summary>
    [Fact]
    public void In_kleinen_Klassen_gelten_bei_Meinl_dieselben_Pausen()
    {
        Verband dttb = Verband.Finden("dttb");
        Plansitzung sitzung = Plansitzung.OeffnenNurImport(Testdaten.Datei("Damen_Verbandsliga_Rheinhessen (5).xml"), Path.GetTempPath());
        int[] Grenzen(bool parallele) => new KernPlan(RefPlan.Laden(sitzung.Staffel with { Kriterienstufen = Verbandsprofil.Gewaehlt(dttb, parallele).Text() }, sitzung.Optionen)).D.Pausengrenze;
        Assert.Equal([14, 14], Grenzen(parallele: false));
        Assert.Equal([16, 14], Grenzen(parallele: true));
    }

    /// <summary>Was die Suche für besser hält, ist es auch in Meinls Punkten: zu enge Spiele kosten je nach Tagen (Peter, 27.12.2026).</summary>
    [Fact]
    public void Die_Suche_rechnet_im_BaTTV_wie_Meinl()
    {
        static Spiel Am(int tag, int stunde, string heim, string gast) => new(new DateTime(2025, 11, tag, stunde, 0, 0, DateTimeKind.Unspecified), heim, gast, string.Empty);
        Stufeneinteilung einteilung = Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, Verbandsprofil.EinteilungWieMeinl(Verband.Finden("battv"))!);
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard with { Mindestabstand = 5 };
        (long Suche, int Meinl) Wert(int tag)
        {
            Staffel staffel = Laden() with { Kriterienstufen = einteilung.Text(), BestehenderSpielplan = [Am(7, 20, "Dheim", "Bdorf"), Am(tag, 18, "Astadt", "Dheim")] };
            Abkuehlkette kette = Abkuehlkette.AusPlan(RefPlan.Laden(staffel, optionen), new Abkuehlgewichte(einteilung, [], optionen), 3);

            // Automodus und Bewertung zählen dasselbe wie die Abkühlsuche.
            KernPlan plan = Schnelldaten.Bereinigt(new KernPlan(RefPlan.Laden(staffel, optionen)));
            Stufenwert ganz = plan.StufenBewerten(einteilung.AlsFeld(), new double[Stufeneinteilung.AnzahlKriterien], new double[Stufeneinteilung.AnzahlKriterien]);
            Planbewertung bewertet = Referenzbewertung.Bewerten(staffel, optionen);
            Assert.Equal(ganz.CAnzahl + Gerechtigkeit.Zuschlag(Gerechtigkeit.Lasten(bewertet), wieMeinl: true), kette.BesterWert % 1_000_000L);
            Assert.Equal(ganz.CAnzahl, einteilung.Zaehlen(bewertet).CAnzahl);
            return (kette.BesterWert % 1_000_000L, Meinlwertung.Strafpunkte(Referenzbewertung.Bewerten(staffel, optionen)).Punkte);
        }

        // Dheim spielt freitags und gleich am Samstag danach wieder (1 Tag, viermal der kleinste Preis) oder erst eine Woche später.
        (long Suche, int Meinl) eng = Wert(8);
        (long Suche, int Meinl) weit = Wert(15);
        Assert.True(eng.Suche > weit.Suche);
        Assert.Equal((eng.Meinl - weit.Meinl) / 123.5, eng.Suche - weit.Suche, 3.0);
    }

    /// <summary>
    /// Die Punkte je nach Verband und Klasse (28.12.2026), abgelesen an der Verstoßliste und an 30 Plänen: 398 Punkte je Wechsel in der 4.
    /// Kreisklasse mit DTTB, 494 mit BaTTV; in der Verbandsoberliga 33.120 je Auswärtskoppel.
    /// </summary>
    [Fact]
    public void Der_Massstab_haengt_an_Verband_und_Koppelterminen()
    {
        Meinlmassstab ohne = Meinlmassstab.Dttb(mitKoppeln: false);
        Assert.Equal((100, 199, 793, 991), (ohne.Punkte(1), ohne.Punkte(2), ohne.Punkte(8), ohne.Punkte(10)));
        Meinlmassstab mit = Meinlmassstab.Dttb(mitKoppeln: true);
        Assert.Equal((67, 133, 530, 663, 3312), (mit.Punkte(1), mit.Punkte(2), mit.Punkte(8), mit.Punkte(10), mit.Punkte(50)));
        Assert.Equal((124, 247, 988, 1235, 3704), (Meinlmassstab.Standard.Punkte(1), Meinlmassstab.Standard.Punkte(2), Meinlmassstab.Standard.Punkte(8), Meinlmassstab.Standard.Punkte(10), Meinlmassstab.Standard.Punkte(30)));

        Assert.Equal((141, 282, 1127, 1409), (Meinlmassstab.Ttvwh(false).Punkte(1), Meinlmassstab.Ttvwh(false).Punkte(2), Meinlmassstab.Ttvwh(false).Punkte(8), Meinlmassstab.Ttvwh(false).Punkte(10)));

        Assert.Equal((124, 1235, 2470, 382, 3817), (Meinlmassstab.Bttv(false).Punkte(1), Meinlmassstab.Bttv(false).Punkte(10), Meinlmassstab.Bttv(false).Punkte(20), Meinlmassstab.Bttv(true).Punkte(5), Meinlmassstab.Bttv(true).Punkte(50)));

        Staffel staffel = Laden();
        Staffel einfach = staffel with { Mannschaften = [.. staffel.Mannschaften.Select(m => m with { Nachbarmannschaften = [] })] };
        Assert.Equal(ohne, Verbandsprofil.Massstab(Verband.Finden("dttb"), einfach));
        Assert.Equal(Meinlmassstab.Standard, Verbandsprofil.Massstab(Verband.Finden("battv"), einfach));
        Assert.EndsWith(";M:14", Verbandsprofil.EinteilungWieMeinl(Verband.Finden("dttb"))!.Text(), StringComparison.Ordinal);
    }

    /// <summary>Meinl zählt den Wechsel nur beim ersten Spiel eines Tages: Nach zwei Heimspielen an einem Tag ist das nächste eine lange Serie, davor nicht.</summary>
    [Fact]
    public void Lange_Serien_zaehlen_im_DTTB_wie_bei_Meinl()
    {
        static Spiel Am(int tag, int stunde, string gast) => new(new DateTime(2025, 11, tag, stunde, 0, 0, DateTimeKind.Unspecified), "Dheim", gast, string.Empty);
        string text = Verbandsprofil.EinteilungWieMeinl(Verband.Finden("dttb"))!.Text();
        (int Wechsel, int Serie, int Enge) Zaehlen(params Spiel[] plan)
        {
            Zusatzverstoesse z = Referenzbewertung.Bewerten(Laden() with { Kriterienstufen = text, BestehenderSpielplan = plan }, Berechnungsoptionen.Standard with { Mindestabstand = 5 }).Zusatz!;
            return (z.WechselFenster!.Sum(), z.WechselSerie!.Sum(), z.DichteTage!.Sum());
        }

        Assert.Equal((1, 0, 0), Zaehlen(Am(1, 18, "Bdorf"), Am(8, 14, "Astadt"), Am(8, 18, "Bdorf II")));
        Assert.Equal((1, 1, 0), Zaehlen(Am(1, 14, "Bdorf"), Am(1, 18, "Astadt"), Am(8, 18, "Bdorf II")));

        // Am Tag darauf: zwei Paare von Spielen mit je vier fehlenden Tagen.
        Assert.Equal(8, Zaehlen(Am(8, 14, "Bdorf"), Am(8, 18, "Astadt"), Am(9, 18, "Bdorf II")).Enge);

        // Auswärts am Samstag und am Sonntag ohne Koppelwunsch, bei der Gastmannschaft dazu vier Tage.
        Spiel zweites = Am(9, 18, "Astadt") with { Heim = "Bdorf" };
        Assert.Equal(4 + Meinlwertung.AuswaertsAmWochenende, Zaehlen(Am(8, 18, "Astadt"), zweites).Enge);
    }

    /// <summary>Die Untergrenze der Ausweichtermine: Paarungen ohne gemeinsamen Haupttermin und die zweiten Spiele wegen „im Wechsel mit“.</summary>
    [Fact]
    public void So_viele_Ausweichtermine_sind_mindestens_noetig()
    {
        Stufeneinteilung einteilung = Verbandsprofil.EinteilungNachVereinswuenschen();
        Staffel staffel = Laden();
        int Grenze(Func<Mannschaft, Mannschaft> aendern) =>
            Ausweichgrenze.Berechnen(staffel with { Mannschaften = [.. staffel.Mannschaften.Select(aendern)] }, Berechnungsoptionen.Standard, einteilung);
        Assert.Equal(0, Grenze(m => m));

        // Dheim hat Haupttermine nur freitags, Astadt spielt nur am Wochenende: Dieses eine Heimspiel braucht einen Ausweichtermin.
        Assert.Equal(1, Grenze(m => m.Name != "Dheim" ? m : m with { Heimspieltermine = [.. m.Heimspieltermine.Select(t => t with { Ausweichtermin = t.Zeitpunkt.DayOfWeek == DayOfWeek.Saturday })] }));

        // Sechs Wochen, Haupttermine nur samstags, bei Bdorf auch sonntags als Ausweichtermin: Bdorf und Bdorf II haben ohne die beiden Spiele
        // gegeneinander acht Spiele in vier Wochen, also spielen beide in allen vier Wochen, jedes Mal eine am Sonntag.
        Assert.Equal(4, Grenze(m =>
        {
            Heimspieltermin[] samstags = [.. m.Heimspieltermine.Where(t => t.Zeitpunkt.DayOfWeek == DayOfWeek.Saturday).Take(6)];
            return m with { Heimspieltermine = m.Name == "Bdorf" ? [.. samstags, .. samstags.Select(t => t with { Zeitpunkt = t.Zeitpunkt.AddDays(1), Ausweichtermin = true })] : samstags };
        }));
    }

    /// <summary>CP-SAT beweist die Pflicht: Genau ein Heimtag der Damen lässt sich nicht erfüllen, und so zählt auch die Bewertung.</summary>
    [HighsFact]
    public void Der_Loeser_beweist_was_moeglich_ist()
    {
        Staffel staffel = Laden();
        Schrankenbericht bericht = Ligaschranke.Berechnen(
            staffel, Berechnungsoptionen.Standard, new Cpsatbruecke(2), TimeSpan.FromSeconds(20), Verbandsprofil.EinteilungNachVereinswuenschen(), mitVarianten: false, mitStufeC: false);
        Assert.Equal(1, bericht.SchrankeA);

        Planbewertung b = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = bericht.Plan }, Berechnungsoptionen.Standard);
        Assert.Equal(1, Anzahl(b, "Astadt"));
        Assert.Equal(1, b.Mannschaften.Sum(m => m.JeKostenart[(int)MannschaftsKostenart.GleicheHeimtermine].Anzahl));
    }

    private static string[] Wuensche(Staffel s) => [.. s.Mannschaften.SelectMany(m => m.Nachbarmannschaften.Select(n => $"{m.Name}/{n.Name}/{n.Geschlecht}/{n.Wunsch}")).Order(StringComparer.Ordinal)];

    private static int Anzahl(Planbewertung b, string name) => b.Mannschaften.Single(m => m.Name == name).JeKostenart[(int)MannschaftsKostenart.GleicheHeimtermine].Anzahl;

    private static Mannschaft Mannschaft(Staffel s, string name) => s.Mannschaften.Single(m => m.Name == name);

    /// <summary>Vier Mannschaften, Hin- und Rückrunde: Astadt (nur Sa/So) zusammen mit den Damen, Bdorf II im Wechsel mit Bdorf, Dheim freitags.</summary>
    private static Staffel Laden()
    {
        static string Termine(DayOfWeek tag, string zeit)
        {
            var xml = new StringBuilder();
            foreach ((DateOnly von, int wochen) in new[] { (new DateOnly(2025, 9, 1), 12), (new DateOnly(2026, 1, 12), 12) })
            {
                for (int i = 0; i < wochen * 7; i++)
                {
                    DateOnly t = von.AddDays(i);
                    xml.Append(t.DayOfWeek == tag ? $"<homeGame secondary=\"false\" day=\"{t:dd.MM.yyyy}\" time=\"{zeit}\"/>" : string.Empty);
                }
            }

            return xml.ToString();
        }

        static string Team(string name, string verein, int nummer, string attribute, string termine, string rest) =>
            $"<team gender=\"Herren\" clubId=\"{verein}\" number=\"{nummer}\" id=\"{verein}{nummer}\" {attribute}><name>{name}</name><gameDays>{termine}</gameDays>{rest}</team>";

        string damen = string.Concat(new[] { "06.09.2025", "20.09.2025", "24.01.2026", "07.02.2026" }.Select(t => $"<game day=\"{t}\" time=\"15:00\" homeTeam=\"Astadt\" guestTeam=\"Fremd\"/>"));
        string xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?><TT name=\"Probe\" mid=\"15.12.2025\" from=\"01.09.2025\" until=\"01.05.2026\" gender=\"Herren\" id=\"1\">"
            + "<mandatoryGameDays mon=\"false\" fri=\"false\" sat=\"true\" sun=\"true\"/><teams>"
            + Team("Astadt", "1", 1, "mandatoryGameDaysOnly=\"true\"", Termine(DayOfWeek.Saturday, "18:00"), $"<sisterTeams><team gender=\"Damen\" number=\"1\"><name>Astadt</name>{damen}</team></sisterTeams><together gender=\"Damen\" number=\"1\"/>")
            + Team("Bdorf", "2", 1, string.Empty, Termine(DayOfWeek.Saturday, "18:00"), string.Empty)
            + Team("Bdorf II", "2", 2, string.Empty, Termine(DayOfWeek.Saturday, "18:00"), "<avoid gender=\"Herren\" number=\"1\"/>")
            + Team("Dheim", "4", 1, string.Empty, Termine(DayOfWeek.Saturday, "17:00") + Termine(DayOfWeek.Friday, "20:00"), "<sisterTeams><team gender=\"Herren\" number=\"2\"><name>Dheim II</name></team></sisterTeams><avoid gender=\"Herren\" number=\"2\"/>")
            + "</teams></TT>";
        using var strom = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return StaffelAbbildung.AusPlanDaten(ClickTtNachPlanDaten.Erzeugen(ClickTtLeser.Lesen(strom)));
    }
}
