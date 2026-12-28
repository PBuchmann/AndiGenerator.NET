// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Persistence.ClickTt;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Persistence.Tests;

/// <summary>
/// Der Wechsel H/A zählt steigend (Peter, 29.10.2026): Heim–Heim 1, drei in Folge 3, vier 6 – als Zuschlag zur Anzahl des
/// Originals (Kostentabelle und Diagramm). In den Stufen ist er durch den Wechsel im Fenster ersetzt (Peter, 30.11. und
/// 01.12.2026). Die Heim/Auswärts-Bilanz ist entfernt; gespeicherte Einteilungen, die sie
/// oder den Wechsel H/A nennen, bleiben lesbar.
/// </summary>
public sealed class WechselSteigendTests
{
    [Theory]
    [InlineData("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml", false)]
    [InlineData("R04_1__Kreisklasse_Gruppe_A (1).xml", true)]
    [InlineData("R07_2__Kreisklasse_Gruppe_A (1).xml", false)]
    [InlineData("R10_3__Kreisklasse (11).xml", true)]
    [InlineData("R11_4__Kreisklasse (5).xml", true)]
    [InlineData("R14_Bezirksliga_Rheinhessen_Nord (1).xml", true)]
    public void Der_Zuschlag_macht_aus_jeder_Folge_die_steigende_Zaehlung(string datei, bool mitFolgenAbDrei)
    {
        // Je Mannschaft die Spiele ihres Plans nach Datum, Folgen gleicher Art.
        Staffel staffel = Laden(datei);
        Planbewertung b = Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard);
        int einfach = b.Mannschaften.Sum(m => m.JeKostenart[(int)MannschaftsKostenart.WechselHeimAuswaerts].Anzahl);
        int steigend = 0;
        int ohneZuschlag = 0;
        int fenster = 0;
        foreach (Mannschaft m in staffel.Mannschaften)
        {
            List<Spiel> spiele = [.. staffel.BestehenderSpielplan
                .Where(s => s.Zeitpunkt is not null && (s.Heim == m.Name || s.Gast == m.Name))
                .OrderBy(s => s.Zeitpunkt)];
            List<bool> folge = [.. spiele.Select(s => s.Heim == m.Name)];
            fenster += Fenster(spiele.Select(s => (DateOnly.FromDateTime(s.Zeitpunkt!.Value), s.Heim == m.Name ? 1 : -1)).ToList());
            int laenge = 1;
            for (int i = 1; i < folge.Count; i++)
            {
                laenge = folge[i] == folge[i - 1] ? laenge + 1 : 1;
                steigend += laenge - 1;
                ohneZuschlag += laenge > 1 ? 1 : 0;
            }
        }

        Assert.Equal(ohneZuschlag, einfach);
        Assert.Equal(mitFolgenAbDrei, steigend > einfach);
        Assert.Equal(steigend - einfach, b.Zusatz!.Wechselzuschlag!.Sum());
        (double[] anzahl, _) = Stufeneinteilung.Anzahlen(b);
        Assert.Equal(0, anzahl[(int)Kostenkriterium.WechselHeimAuswaerts]);
        Assert.Equal(Wechselregel.Streng, Wechselregeln.Wirksam(staffel)); // keine Koppeltermine: streng (Peter, 14.12.2026)
        Assert.Equal(ohneZuschlag, anzahl[(int)Kostenkriterium.WechselFenster]);
        Assert.Equal(steigend - ohneZuschlag, anzahl[(int)Kostenkriterium.WechselSerie]); // ab dem dritten in Folge (Peter, 23.12.2026)
        Staffel imFenster = staffel with { Kriterienstufen = (Stufeneinteilung.Standard with { Wechsel = Wechselregel.Fenster }).Text() };
        (double[] fensterAnzahl, _) = Stufeneinteilung.Anzahlen(Referenzbewertung.Bewerten(imFenster, Berechnungsoptionen.Standard));
        Assert.Equal(fenster, fensterAnzahl[(int)Kostenkriterium.WechselFenster]);
        Assert.Equal(steigend - ohneZuschlag, fensterAnzahl[(int)Kostenkriterium.WechselSerie]); // bei beiden Regeln ab dem dritten Spiel (Peter, 24.12.2026)
    }

    /// <summary>Die Fensterzählung nachgerechnet (ohne Koppeln): je Kalenderwoche der Überschuss über 1 in ihrer Richtung, Fenster fünf Wochen.</summary>
    [Fact]
    public void Die_Fensterzaehlung_zaehlt_Doppel_auch_ueber_Pausen()
    {
        static List<(DateOnly, int)> Folge(string art, int abstand = 7) =>
            [.. art.Select((c, i) => (new DateOnly(2026, 9, 5).AddDays(i * abstand), c == 'H' ? 1 : -1))];

        Assert.Equal(0, Fenster(Folge("HAHAHA")));
        Assert.Equal(1, Fenster(Folge("HAAH")));
        Assert.Equal(3, Fenster(Folge("HHH")));
        Assert.Equal(2, Fenster(Folge("HHAA")));
        Assert.Equal(2, Fenster(Folge("HHAHAHA"))); // H H A H: in vier Wochen 3 zu 1
        Assert.Equal(1, Fenster(Folge("HHAHAHA", 14))); // alle zwei Wochen: H H A H sind mehr als fünf Wochen
        Assert.Equal(1, Fenster(Folge("HH", 3))); // zwei Heimspiele in einer Woche
        Assert.Equal(0, Fenster(Folge("HA", 3)));
        Assert.Equal(1, Fenster(Folge("HH", 28))); // drei Wochen spielfrei dazwischen
        Assert.Equal(0, Fenster(Folge("HH", 35)));
    }

    [Fact]
    public void Gespeicherte_Einteilungen_mit_der_Bilanz_und_dem_Wechsel_bleiben_lesbar()
    {
        Stufeneinteilung gelesen = Stufeneinteilung.AusText("A:Hallenbelegung;B:Sperrtermine,HeimAuswaertsBilanz;C:WechselHeimAuswaerts");

        Assert.Equal([Kostenkriterium.Hallenbelegung], gelesen.A);
        Assert.Equal([Kostenkriterium.Sperrtermine, Kostenkriterium.SperrtermineViele], gelesen.B); // viele seit 15.12.2026
        Assert.Equal(Kostenkriterium.WechselFenster, gelesen.C[0]);
        Assert.Equal([Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie], Stufeneinteilung.AusText("A:Hallenbelegung;B:LangeSerie").B); // „Serie über 3“ vom 30.11.2026, lange Serien dahinter (16.12.2026)
        Assert.Equal(0, Kriteriengrenzen.Lesen("LangeSerie=0")[Kostenkriterium.WechselFenster]);
        Assert.DoesNotContain(Kostenkriterium.WechselHeimAuswaerts, gelesen.C);
        Assert.Same(gelesen, gelesen.Einstufen(Kostenkriterium.WechselHeimAuswaerts, Stufe.A));
        Assert.DoesNotContain("WechselHeimAuswaerts", Stufeneinteilung.Standard.Vervollstaendigt().Text(), StringComparison.Ordinal);
        Assert.DoesNotContain("Bilanz", Stufeneinteilung.Standard.Text(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Die Wechselregel nach der Klasse (Peter, 14.12.2026): streng, solange höchstens ein Viertel der Mannschaften Koppeltermine
    /// hat, sonst im Fenster; der Heim/Auswärts-Wechsel steht in beiden Fällen vorn in C.
    /// </summary>
    /// <param name="datei">Die Staffel.</param>
    /// <param name="regel">Die erwartete Regel.</param>
    [Theory]
    [InlineData("R04_1__Kreisklasse_Gruppe_A (1).xml", Wechselregel.Streng)]
    [InlineData("R22_Verbandsliga_Rheinland_Süd-West.xml", Wechselregel.Streng)]
    [InlineData("R21_Verbandsoberliga (1).xml", Wechselregel.Fenster)]
    public void Die_Klasse_bestimmt_die_Wechselregel_und_ihren_Platz(string datei, Wechselregel regel)
    {
        Staffel staffel = Laden(datei) with { Kriterienstufen = string.Empty };

        Assert.Equal(regel, Wechselregeln.Wirksam(staffel));
        Stufeneinteilung e = Stufeneinteilung.FuerStaffel(staffel);
        Assert.Equal(Kostenkriterium.WechselFenster, e.C[0]);

        // Gewählt schlägt die Klasse.
        Wechselregel andere = regel == Wechselregel.Streng ? Wechselregel.Fenster : Wechselregel.Streng;
        Assert.Equal(andere, Wechselregeln.Wirksam(staffel with { Kriterienstufen = (e with { Wechsel = andere }).Text() }));
    }

    [Fact]
    public void Der_Vorrang_der_Vorgaben_wird_gespeichert_und_wiegt_mehr()
    {
        Assert.DoesNotContain("V:", Stufeneinteilung.Standard.Text(), StringComparison.Ordinal);
        Stufeneinteilung gelesen = Stufeneinteilung.AusText((Stufeneinteilung.Standard with { Vorrang = Vorgabenvorrang.VorParallelen }).Text());

        Assert.Equal(Vorgabenvorrang.VorParallelen, gelesen.Vorrang);
        Assert.Equal(50, gelesen.Vorgabengewicht(Kostenkriterium.WechselSerie));
        Assert.Equal(1, gelesen.Vorgabengewicht(Kostenkriterium.ParalleleSpiele));
        Assert.Null(Stufeneinteilung.Lesen("A:Hallenbelegung;V:Unsinn"));

        // In der Abkühlsuche zählt nur eine Vorgabe so, kein gewöhnliches Kriterium des Feinschliffs.
        var gewichte = new Abkuehlgewichte(gelesen, [Kostenkriterium.WechselSerie, Kostenkriterium.DreiTageAbstand], Berechnungsoptionen.Standard);
        Assert.Equal(50, gewichte.Vorgabengewichte[Array.IndexOf(gewichte.Kriterien, Kostenkriterium.WechselSerie)]);
        Assert.Equal(1, gewichte.Vorgabengewichte[Array.IndexOf(gewichte.Kriterien, Kostenkriterium.WechselFenster)]);
        Assert.All(new Abkuehlgewichte(gelesen, [], Berechnungsoptionen.Standard).Vorgabengewichte, g => Assert.Equal(1, g));
    }

    [Fact]
    public void Die_Wechselregel_wird_mit_der_Einteilung_gespeichert()
    {
        Stufeneinteilung fenster = Stufeneinteilung.Standard with { Wechsel = Wechselregel.Fenster };

        Assert.EndsWith(";W:Fenster", fenster.Text(), StringComparison.Ordinal);
        Stufeneinteilung gelesen = Stufeneinteilung.AusText(fenster.Text());
        Assert.Equal(Wechselregel.Fenster, gelesen.Wechsel);
        Assert.Equal(fenster.Text(), gelesen.Text());
        Assert.Equal(Wechselregel.Fenster, gelesen.Einstufen(Kostenkriterium.Sperrtermine, Stufe.A).Wechsel);

        Assert.Equal(Wechselregel.Streng, Stufeneinteilung.AusText((gelesen with { Wechsel = Wechselregel.Streng }).Text()).Wechsel);
        Assert.DoesNotContain(";W:", Stufeneinteilung.Standard.Text(), StringComparison.Ordinal);
        Assert.Null(Stufeneinteilung.Lesen("A:Hallenbelegung;W:Quatsch"));
    }

    private static int Fenster(List<(DateOnly Tag, int Richtung)> termine)
    {
        // Je Kalenderwoche (Montag bis Sonntag) Heim- und Auswärtstermine.
        var wochen = termine.GroupBy(t => t.Tag.DayNumber / 7)
            .Select(g => (Woche: g.Key, Heim: g.Count(t => t.Richtung > 0), Auswaerts: g.Count(t => t.Richtung < 0)))
            .ToList();
        int verstoesse = 0;
        for (int w = 0; w < wochen.Count; w++)
        {
            int summe = 0;
            int heimUeber = 0;
            int auswaertsUeber = 0;
            for (int w1 = w; w1 >= 0 && wochen[w].Woche - wochen[w1].Woche < 5; w1--)
            {
                summe += wochen[w1].Heim - wochen[w1].Auswaerts;
                heimUeber = Math.Max(heimUeber, summe - 1);
                auswaertsUeber = Math.Max(auswaertsUeber, -summe - 1);
            }

            verstoesse += (wochen[w].Heim > 0 ? heimUeber : 0) + (wochen[w].Auswaerts > 0 ? auswaertsUeber : 0);
        }

        return verstoesse;
    }

    private static Staffel Laden(string datei)
    {
        string pfad = Path.Combine(Testdaten.Referenz, "eingabe", datei);
        DatenKnoten stand = ClickTtNachPlanDaten.Laden(pfad);
        return StaffelAbbildung.AusPlanDaten(stand);
    }
}
