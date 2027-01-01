// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Engine.Turniere;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Persistence.Tests;

/// <summary>
/// Untere Schranke der Stufe A mit HiGHS (MIGRATIONSPLAN O7, Schritt 1). Allein (nicht neben anderen rechenintensiven Tests):
/// Unter Last beweist HiGHS eine Stufe sonst nicht rechtzeitig.
/// </summary>
[Collection(MessungenSammlung.Name)]
[Trait("Kategorie", "Lang")]
public sealed class LigaschrankeTests
{
    /// <summary>Zeitgrenze je Stufe der Kette (endet, sobald die Stufe bewiesen ist – meist nach Sekundenbruchteilen).</summary>
    private static readonly TimeSpan Kette = TimeSpan.FromSeconds(60);

    /// <summary>Zeitgrenze für Stufe C und Feinschliff (wird meist ganz genutzt).</summary>
    private static readonly TimeSpan StufeC = TimeSpan.FromSeconds(5);

    /// <summary>Die Kriterien, die das Modell der Teilneuplanung genau zählt (nach der Reihenfolge der eigenen Spiele).</summary>
    private static readonly Kostenkriterium[] Genau =
    [
        Kostenkriterium.Spieltaglaenge, Kostenkriterium.Spieltagueberlappung, Kostenkriterium.LetzterSpieltagLaenge,
        Kostenkriterium.LetzterSpieltagUeberlappung, Kostenkriterium.AbstandHeimAuswaerts, Kostenkriterium.Setzliste,
    ];

    /// <summary>
    /// CP-SAT senkt nach A und B den Wechsel bei festen Wünschen: A und B bleiben, der Wechsel wird nicht schlechter; A und B stehen
    /// schon vorher als Zwischenbericht fest.
    /// </summary>
    [HighsFact]
    public void CP_SAT_senkt_den_Wechsel_bei_festen_Wuenschen()
    {
        Staffel staffel = Laden("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml");
        Stufeneinteilung einteilung = Stufeneinteilung.Standard.Vervollstaendigt();
        Schrankenbericht? vorher = null;
        Schrankenbericht nachher = Ligaschranke.Berechnen(
            staffel,
            Berechnungsoptionen.Standard,
            new Cpsatbruecke(4),
            TimeSpan.FromSeconds(20),
            einteilung,
            f => vorher ??= f.Zwischenbericht,
            danach: [[Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie]]);

        Assert.NotNull(vorher);
        double[] alt = Werte(vorher);
        double[] neu = Werte(nachher);
        Assert.Equal(alt[..2], neu[..2]);
        Assert.True(neu[2] <= alt[2], $"Wechsel {alt[2]} -> {neu[2]}");

        double[] Werte(Schrankenbericht b)
        {
            Planbewertung bewertung = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = b.Plan }, Berechnungsoptionen.Standard);
            Stufenwert w = einteilung.Zaehlen(bewertung);
            double[] anzahl = Stufeneinteilung.Anzahlen(bewertung).Anzahl;
            return [w.A, w.B, anzahl[(int)Kostenkriterium.WechselFenster] + anzahl[(int)Kostenkriterium.WechselSerie]];
        }
    }

    /// <summary>
    /// Der Feinschliff nach den Vorgaben wartet, bis die Abkühlsuche stehen geblieben ist (Peter, 27.12.2026); wird die Rechnung vorher
    /// beendet, liefert sie trotzdem den Plan mit Pflicht und Wünschen.
    /// </summary>
    [HighsFact]
    public void CP_SAT_wartet_mit_dem_Feinschliff_auf_die_Abkuehlsuche()
    {
        Staffel staffel = Laden("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml");
        int gefragt = 0;
        bool feinschliff = false;
        Schrankenbericht bericht = Ligaschranke.Berechnen(
            staffel,
            Berechnungsoptionen.Standard,
            new Cpsatbruecke(4),
            TimeSpan.FromSeconds(20),
            Stufeneinteilung.Standard.Vervollstaendigt(),
            f => feinschliff |= f.Text.Contains("Spielverteilung", StringComparison.Ordinal),
            aufhoeren: () => gefragt >= 3,
            danach: [[Kostenkriterium.WechselSerie], [Kostenkriterium.Spielverteilung]],
            feinschliffBeginnt: () =>
            {
                gefragt++;
                return false;
            });

        Assert.True(gefragt >= 3);
        Assert.False(feinschliff);
        Assert.NotEmpty(bericht.Plan);
    }

    /// <summary>
    /// Die Setzliste hat im Original keine Meldungen; hier je verletztem Spiel eine (für die Einzelheiten in der Qualitätsansicht
    /// und die Unterschiede der B-Varianten) – so viele, wie die Bewertung zählt.
    /// </summary>
    [Fact]
    public void Setzliste_meldet_jedes_verletzte_Spiel()
    {
        // Der Plan von R21 ohne Rücksicht auf eine Setzliste; die Mannschaften in ihrer Reihenfolge als Setzliste.
        Staffel r21 = Laden("R21_Verbandsoberliga (1).xml", mitPlan: true);
        Staffel staffel = r21 with { Setzliste = new Setzliste(true, [.. r21.Mannschaften.Select((m, i) => new Setzlisteneintrag(m.Name, i))]) };
        Planbewertung bewertung = Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard);
        IReadOnlyList<Mannschaftsmeldungen> meldungen = Referenzbewertung.MeldungenJeMannschaft(staffel, Berechnungsoptionen.Standard, MannschaftsKostenart.Setzliste);

        Assert.Equal(bewertung.Mannschaften.Select(m => Math.Max(0, m.JeKostenart[(int)MannschaftsKostenart.Setzliste].Anzahl)), meldungen.Select(m => m.Meldungen.Count));
        Assert.Contains(meldungen, m => m.Meldungen.Count > 0);
        Assert.All(meldungen.SelectMany(m => m.Meldungen), t => Assert.Matches(@"^Setzliste: .+ gegen .+ \(\d+ Plätze entfernt\) ist das \d+\. Spiel der Runde – erlaubt bis zum \d+\.$", t));
    }

    /// <summary>
    /// Zeitgrenze nach Fortschritt: HiGHS liest im Rückruf besten Plan und Untergrenze; bei R3 ist jede Stufe schnell bewiesen –
    /// wie mit fester Zeit (<see cref="R3_Schranke_wird_vom_Plan_erreicht"/>).
    /// </summary>
    [HighsFact]
    public void Zeit_nach_Fortschritt_beweist_wie_mit_fester_Zeit()
    {
        Staffel staffel = Laden("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml");
        var regel = new Laufzeitregel(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(15));

        Schrankenbericht bericht = Ligaschranke.Berechnen(staffel, Berechnungsoptionen.Standard, new Highsbruecke(), Kette, zeitStufeC: TimeSpan.FromSeconds(1), laufzeit: regel);

        Assert.Equal(["A1", "A2", "A3", "A4", "A5", "A6", "A7", "B1", "B2", "B3", "B4"], bericht.Stufen.Where(s => s.Stufe[0] != 'C').Select(s => s.Stufe));
        Assert.All(bericht.Stufen.Where(s => s.Stufe[0] != 'C'), s => Assert.True(s.Bewiesen));
    }

    /// <summary>
    /// R3: Zwei parallele Spiele (Stufe B) sind unvermeidbar, und der Plan des Modells erreicht genau das – gültig und mit
    /// denselben Zahlen nach der echten Kostenfunktion. Damit sind A und B dort beweisbar bestmöglich.
    /// </summary>
    [HighsFact]
    public void R3_Schranke_wird_vom_Plan_erreicht()
    {
        Staffel staffel = Laden("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml");

        Schrankenbericht bericht = Ligaschranke.Berechnen(staffel, Berechnungsoptionen.Standard, new Highsbruecke(), Kette, zeitStufeC: StufeC);

        Assert.All(bericht.Hinweise, h => Assert.True(h.StartsWith("Feinschliff", StringComparison.Ordinal) || h.StartsWith("Startplan", StringComparison.Ordinal), h));
        Assert.Equal(["A1", "A2", "A3", "A4", "A5", "A6", "A7", "B1", "B2", "B3", "B4"], bericht.Stufen.Where(s => s.Stufe[0] != 'C').Select(s => s.Stufe));
        Assert.All(bericht.Stufen.Where(s => s.Stufe[0] != 'C'), s => Assert.True(s.Bewiesen));

        // Stufe C (bei bestmöglichem A und B): alles 0, Wechsel H/A ist nicht dabei. Ob HiGHS C in den 5 s beweist, hängt von der
        // Last des Rechners ab (im vollen Testlauf oder neben einer laufenden Generierung oft nicht) – geprüft wird es nicht.
        Assert.All(bericht.Stufen.Where(s => s.Stufe[0] == 'C'), s => Assert.Equal(0, s.Schranke));
        Assert.DoesNotContain(bericht.Stufen, s => s.Kriterium == Kostenkriterium.WechselHeimAuswaerts);
        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0], bericht.Stufen.Where(s => s.Stufe[0] != 'C').Select(s => s.Schranke));
        Assert.Equal((0, 2), (bericht.SchrankeA, bericht.SchrankeB));

        Planbewertung b = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = bericht.Plan }, Berechnungsoptionen.Standard);
        Assert.Equal(0, b.NichtTerminiert + b.UngueltigeSpiele + b.SpieleAnSpielfreienTagen);
        Assert.Equal(0, Anzahl(b, MannschaftsKostenart.Hallenbelegung));
        Assert.Equal(2, Anzahl(b, MannschaftsKostenart.ParalleleSpiele));
        Assert.Equal(0, Anzahl(b, MannschaftsKostenart.Pflichtspieltage));
        Assert.Equal(0, b.VereinsinterneSpieleAmAnfang);

        // Feinschliff: Er macht die gewichteten C-Verstöße nicht mehr (wie weit er kommt, hängt von der Last des Rechners ab –
        // im vollen Testlauf teilt er sich die Kerne; allein erreicht er bei R3 0).
        string fein = Assert.Single(bericht.Hinweise, h => h.StartsWith("Feinschliff (", StringComparison.Ordinal));
        string[] teile = fein[(fein.IndexOf(':', StringComparison.Ordinal) + 1)..].TrimEnd('.').Split('→', StringSplitOptions.TrimEntries);
        Assert.True(int.Parse(teile[1], CultureInfo.InvariantCulture) <= int.Parse(teile[0], CultureInfo.InvariantCulture), fein);
    }

    /// <summary>
    /// R11: Stufe A zählt als Summe (wie im Automodus) – die Reihenfolge innerhalb von A ändert die Schranke nicht. Allein lassen
    /// sich die vereinsinternen Spiele an den Anfang legen; zusammen mit Hallenbelegung, parallelen Spielen und Pflichtspieltagen
    /// in A (bis 07.11.2026 der Standard) sind drei A-Verstöße unvermeidbar.
    /// </summary>
    [HighsFact]
    public void R11_Stufe_A_zaehlt_als_Summe()
    {
        Staffel staffel = Laden("R11_4__Kreisklasse (5).xml");
        Stufeneinteilung hinten = Assert.IsType<Stufeneinteilung>(Stufeneinteilung.Lesen(
            "A:Hallenbelegung,ParalleleSpiele,Pflichtspieltage,VereinsinterneSpieleAmAnfang;B:Auswaertskoppel,Heimkoppel,Sperrtermine,Ausweichtermine"));

        // Die Summe von B ist hier schwer zu beweisen; geprüft wird nur A – die Rechnung endet, sobald B beginnt (sonst rechnet
        // die Kette mit dem besten gefundenen B weiter). 30 s statt 10 s (20.12.2026): im vollen Testlauf teilt sich HiGHS die
        // Kerne und schaffte A in 10 s nicht immer.
        bool beiB = false;
        Schrankenbericht bericht = Ligaschranke.Berechnen(staffel, Berechnungsoptionen.Standard, new Highsbruecke(), TimeSpan.FromSeconds(30), hinten, f => beiB |= f.Schritt >= 2, StufeC, () => beiB);

        Assert.Equal(3, bericht.SchrankeA);
        Assert.Equal(0, bericht.Stufen.Single(s => s.Kriterium == Kostenkriterium.VereinsinterneSpieleAmAnfang).Einzeln);
        Assert.All(bericht.Stufen.Where(s => s.Stufe[0] == 'A'), s => Assert.True(s.Einzeln <= 3));
        Planbewertung b = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = bericht.Plan }, Berechnungsoptionen.Standard);
        Assert.Equal(0, b.NichtTerminiert + b.UngueltigeSpiele);
        Assert.Equal(3, hinten.Zaehlen(b).A);
    }

    /// <summary>Halbrunde: je Paarung ein Spiel in beliebiger Richtung; R08 hat je einen unvermeidbaren Verstoß in A und B.</summary>
    [HighsFact]
    public void Halbrunde_R08()
    {
        Staffel staffel = Laden("R08_2__Kreisklasse_Gruppe_B (1).xml");
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard with { Rundenplanung = Rundenplanung.Halbrunde };

        Schrankenbericht bericht = Ligaschranke.Berechnen(staffel, optionen, new Highsbruecke(), Kette, zeitStufeC: StufeC);

        // Allein ist jedes A-Kriterium vermeidbar, zusammen ist ein Verstoß unvermeidbar; bei bestem A bleibt ein paralleles Spiel (B1).
        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0], bericht.Stufen.Where(s => s.Stufe[0] != 'C').Select(s => s.Schranke));
        Assert.Equal((1, 1), (bericht.SchrankeA, bericht.SchrankeB));
        Planbewertung b = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = bericht.Plan }, optionen);
        Assert.Equal(0, b.NichtTerminiert + b.UngueltigeSpiele);
        Assert.Equal(staffel.Mannschaften.Count * (staffel.Mannschaften.Count - 1) / 2, bericht.Plan.Count);
        Assert.Equal((1, 1), (Stufeneinteilung.Standard.Zaehlen(b).A, Stufeneinteilung.Standard.Zaehlen(b).B));
    }

    /// <summary>Nur Rückrunde: Die Vorrunde des bestehenden Plans bleibt fest, die Rückspiele haben ihre Richtung.</summary>
    [HighsFact]
    public void Rueckrunde_haelt_die_Vorrunde_fest()
    {
        Staffel staffel = Laden("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml", mitPlan: true);
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard with { Rundenplanung = Rundenplanung.NurRueckrunde };

        Schrankenbericht bericht = Ligaschranke.Berechnen(staffel, optionen, new Highsbruecke(), Kette, zeitStufeC: StufeC);

        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0], bericht.Stufen.Where(s => s.Stufe[0] != 'C').Select(s => s.Schranke));
        Assert.Equal(72, bericht.Plan.Count);
        Assert.All(bericht.Plan, s => Assert.Contains(staffel.BestehenderSpielplan, v => (v.Heim == s.Gast && v.Gast == s.Heim) || (v.Heim == s.Heim && v.Gast == s.Gast && v.Zeitpunkt == s.Zeitpunkt)));
        Planbewertung b = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = bericht.Plan }, optionen);
        Assert.Equal(0, b.NichtTerminiert + b.UngueltigeSpiele);
        Assert.Equal(2, Anzahl(b, MannschaftsKostenart.ParalleleSpiele));
    }

    /// <summary>Die Corona-Rückrunde wird nicht unterstützt; der Grund steht in den Hinweisen.</summary>
    [Fact]
    public void Corona_wird_nicht_berechnet()
    {
        Staffel staffel = Laden("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml");

        Schrankenbericht bericht = Ligaschranke.Berechnen(
            staffel,
            Berechnungsoptionen.Standard with { Rundenplanung = Rundenplanung.Corona },
            new Highsbruecke(),
            TimeSpan.FromSeconds(1));

        Assert.Empty(bericht.Stufen);
        Assert.Single(bericht.Hinweise);
    }

    /// <summary>
    /// Welche Kriterien das Modell nicht kennt: bei Hin- und Rückrunde keines (auch Abstand H/A, Setzliste und Pausen sind
    /// modelliert), bei der Doppelrunde Abstand H/A (R23 hat keine Setzliste; vereinsinterne Spiele am Anfang kennt es seit
    /// 08.11.2026 auch dort); bei der Corona-Rückrunde gibt es kein Modell.
    /// </summary>
    [Fact]
    public void Unbekannte_Kriterien_je_Staffel()
    {
        Staffel staffel = Laden("R11_4__Kreisklasse (5).xml");
        Staffel doppel = Laden("R23_Liga für Doppelrunde.xml");

        Assert.Equal([], Ligaschranke.Unbekannt(staffel, Berechnungsoptionen.Standard));
        Assert.Equal(
            [Kostenkriterium.AbstandHeimAuswaerts],
            Ligaschranke.Unbekannt(doppel, Berechnungsoptionen.Standard with { Doppelrunde = true }));
        Assert.Null(Ligaschranke.Unbekannt(staffel, Berechnungsoptionen.Standard with { Rundenplanung = Rundenplanung.Corona }));
    }

    /// <summary>
    /// Teilneuplanung (O7 Schritt 3): Ausschnitte des click-TT-Plans werden neu geplant; A und B werden nicht schlechter, C nur
    /// mehr für weniger B, und der Bericht bewertet den Plan, den er liefert.
    /// </summary>
    [HighsFact]
    public void Neuplanen_macht_A_und_B_nicht_schlechter()
    {
        Staffel staffel = Laden("R11_4__Kreisklasse (5).xml", mitPlan: true);
        var einstellungen = new Neuplanungseinstellungen(TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(2), Startwert: 3);

        Neuplanungsbericht bericht = Ligaschranke.Neuplanen(staffel, staffel.BestehenderSpielplan, Berechnungsoptionen.Standard, new Highsbruecke(), Stufeneinteilung.Standard, einstellungen);

        Assert.True(bericht.Schritte > 0, string.Join(Environment.NewLine, bericht.Protokoll));
        Assert.True(bericht.Nachher.Harte <= bericht.Vorher.Harte && bericht.Nachher.A <= bericht.Vorher.A && bericht.Nachher.B <= bericht.Vorher.B);

        // C darf nur mehr werden, wenn B dafür weniger wird (seit der Wechsel H/A lange Folgen wie die Bewertung zählt, fand R11
        // B 16 → 15 für C 256 → 259).
        Assert.True(bericht.Nachher.B < bericht.Vorher.B || bericht.Nachher.CAnzahl <= bericht.Vorher.CAnzahl, $"{bericht.Vorher} → {bericht.Nachher}");
        Assert.Equal(staffel.BestehenderSpielplan.Count, bericht.Plan.Count);
        Planbewertung b = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = bericht.Plan }, Berechnungsoptionen.Standard);
        Assert.Equal(bericht.Nachher, Stufeneinteilung.Standard.Zaehlen(b));
    }

    /// <summary>
    /// Das Modell der Schranke zählt Spieltage, Abstand Heim/Auswärts, Setzliste und die Pausen der Spielverteilung genau wie
    /// die Bewertung (Spieltage zu lang und überlappend, auch der letzte) – mit Hin- und Rückrunde (R21, R26: mit
    /// Koppelterminen, die Pausen verkürzen) und mit „nur Rückrunde“.
    /// </summary>
    /// <param name="datei">Die Staffel mit Plan.</param>
    /// <param name="rueckrunde">Nur Rückrunde (die Vorrunde des Plans ist fest).</param>
    [HighsTheory]
    [InlineData("R11_4__Kreisklasse (5).xml", false)]
    [InlineData("R16_Bezirksoberliga_Rheinhessen_Nord (1).xml", false)]
    [InlineData("R21_Verbandsoberliga (1).xml", false)]
    [InlineData("R26_Liga mit Koppelterminen.xml", true)]
    [InlineData("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml", false)]
    [InlineData("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml", true)]
    public void Reihenfolge_im_Modell_wie_in_der_Bewertung(string datei, bool rueckrunde)
    {
        Staffel staffel = Laden(datei, mitPlan: true);
        Berechnungsoptionen optionen = rueckrunde ? Berechnungsoptionen.Standard with { Rundenplanung = Rundenplanung.NurRueckrunde } : Berechnungsoptionen.Standard;
        Kostenkriterium[] kriterien = [.. Genau, Kostenkriterium.Spielverteilung];

        Dictionary<Kostenkriterium, int>? modell = Ligaschranke.ImModellZaehlen(staffel, staffel.BestehenderSpielplan, optionen, new Highsbruecke(), kriterien);

        Assert.NotNull(modell);
        Assert.Equal(Echt(staffel, optionen, Genau), Genau.Select(k => modell.GetValueOrDefault(k, -1)));

        // Ein Spiel an einem ungültigen Termin (R26) kennt das Modell nicht: Für die Pausen zählt der Plan dann ohne es.
        Staffel ohneFremde = OhneUngueltige(staffel, optionen);
        Assert.Equal(Echt(ohneFremde, optionen, [Kostenkriterium.Spielverteilung]), [modell[Kostenkriterium.Spielverteilung]]);
    }

    /// <summary>
    /// Heim/Auswärts-Wechsel nach beiden Regeln (Peter, 01. und 14.12.2026): Das Modell zählt ihn genau wie die Bewertung (streng
    /// steigend, im Fenster der Überschuss über 1 in fünf Kalenderwochen; gekoppelte Spiele als ein Termin) – höchstens weniger, sonst
    /// wäre die Grenze von HiGHS falsch. Die Verbandsoberliga hat ein Koppelwochenende mit vier Heimspielen, dort zählt das Modell
    /// nach beiden Regeln eins weniger. Die langen Serien (Peter, 16.12.2026) zählt es genau wie die Bewertung.
    /// </summary>
    /// <param name="datei">Die Staffel mit Plan.</param>
    /// <param name="regel">Die Wechselregel (Peter, 14.12.2026: streng oder im Fenster).</param>
    /// <param name="weniger">So viel zählt das Modell weniger.</param>
    [HighsTheory]
    [InlineData("R16_Bezirksoberliga_Rheinhessen_Nord (1).xml", Wechselregel.Fenster, 0)]
    [InlineData("R21_Verbandsoberliga (1).xml", Wechselregel.Fenster, 1)]
    [InlineData("R16_Bezirksoberliga_Rheinhessen_Nord (1).xml", Wechselregel.Streng, 0)]
    [InlineData("R21_Verbandsoberliga (1).xml", Wechselregel.Streng, 1)]
    public void Wechsel_im_Fenster_im_Modell_wie_in_der_Bewertung(string datei, Wechselregel regel, int weniger)
    {
        Staffel staffel = Laden(datei, mitPlan: true);
        staffel = staffel with { Kriterienstufen = (Stufeneinteilung.AusText(staffel.Kriterienstufen) with { Wechsel = regel }).Text() };
        Planbewertung b = Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard);
        int echt = (int)Stufeneinteilung.Anzahlen(b).Anzahl[(int)Kostenkriterium.WechselFenster];

        int serien = (int)Stufeneinteilung.Anzahlen(b).Anzahl[(int)Kostenkriterium.WechselSerie];

        Dictionary<Kostenkriterium, int>? modell = Ligaschranke.ImModellZaehlen(staffel, staffel.BestehenderSpielplan, Berechnungsoptionen.Standard, new Highsbruecke(), [Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie]);

        Assert.NotNull(modell);
        Assert.Equal(b.Zusatz!.WechselFenster!.Sum(), echt);
        Assert.Equal(echt - weniger, modell[Kostenkriterium.WechselFenster]);
        Assert.Equal(b.Zusatz.WechselSerie!.Sum(), serien);
        Assert.Equal(serien, modell[Kostenkriterium.WechselSerie]);
    }

    /// <summary>
    /// Sperrtermine je Mannschaft als Pflicht oder Wunsch (Peter, 15.12.2026): Das Modell zählt beide Teile wie die Bewertung.
    /// </summary>
    [HighsFact]
    public void Sperrtermine_wenige_und_viele_im_Modell_wie_in_der_Bewertung()
    {
        Staffel staffel = Laden("R21_Verbandsoberliga (1).xml", mitPlan: true);
        double[] echt = Stufeneinteilung.Anzahlen(Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard)).Anzahl;
        Kostenkriterium[] kriterien = [Kostenkriterium.Sperrtermine, Kostenkriterium.SperrtermineViele];

        Dictionary<Kostenkriterium, int>? modell = Ligaschranke.ImModellZaehlen(staffel, staffel.BestehenderSpielplan, Berechnungsoptionen.Standard, new Highsbruecke(), kriterien);

        Assert.NotNull(modell);
        Assert.True(echt[(int)Kostenkriterium.SperrtermineViele] > 0);
        Assert.Equal(kriterien.Select(k => (int)echt[(int)k]), kriterien.Select(k => modell.GetValueOrDefault(k, -1)));
    }

    /// <summary>
    /// Der Stern zum Abwägen (Peter, 25.11.2026): je Stufe ein Plan, der das Kriterium nicht verschlechtert; Muss bleibt
    /// geschützt, und ohne Nachteil wird auch kein anderes Kriterium schlechter (im Modell gezählt).
    /// </summary>
    [HighsFact]
    public void Stern_schuetzt_Muss_und_ohne_Nachteil_alle_anderen()
    {
        Staffel staffel = Laden("R21_Verbandsoberliga (1).xml", mitPlan: true);
        var regel = new Laufzeitregel(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(2));
        Stufeneinteilung e = Stufeneinteilung.Standard.Vervollstaendigt();

        IReadOnlyList<Sternachse>? stern = Ligaschranke.Stern(staffel, Berechnungsoptionen.Standard, new Highsbruecke(), e, staffel.BestehenderSpielplan, regel, 2, nur: [Kostenkriterium.WechselFenster]);

        Assert.NotNull(stern);
        Sternachse achse = Assert.Single(stern);
        Assert.Equal(Enum.GetValues<Sternstufe>(), achse.Rechnungen.Select(r => r.Stufe));
        Sternrechnung ohne = achse.Rechnungen[0];
        Assert.NotEmpty(ohne.Danach);
        Dictionary<Kostenkriterium, int>? vorher = Ligaschranke.ImModellZaehlen(staffel, staffel.BestehenderSpielplan, Berechnungsoptionen.Standard, new Highsbruecke(), ohne.Danach.Keys);
        Assert.NotNull(vorher);
        foreach (Sternrechnung r in achse.Rechnungen.Where(r => r.Danach.Count > 0))
        {
            Assert.True(r.Gefunden <= achse.Plan);
            Assert.All(e.A.Where(r.Danach.ContainsKey), k => Assert.True(r.Danach[k] <= vorher[k], $"{r.Stufe} {k}"));
        }

        Assert.All(ohne.Danach, x => Assert.True(x.Value <= vorher[x.Key], $"{x.Key}: {vorher[x.Key]} → {x.Value}"));
    }

    /// <summary>
    /// Was ohne Nachteil geht, nimmt das Programm selbst (Peter, 25.11.2026): Der Plan danach ist bei keinem Kriterium schlechter
    /// (nach der Bewertung), und jeder Schritt verbessert sein Kriterium.
    /// </summary>
    [HighsFact]
    public void Ohne_Nachteil_wird_kein_Kriterium_schlechter()
    {
        Staffel staffel = Laden("R16_Bezirksoberliga_Rheinhessen_Nord (1).xml", mitPlan: true);
        var regel = new Laufzeitregel(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(2));
        IReadOnlyList<Spiel> plan = staffel.BestehenderSpielplan;

        (IReadOnlyList<Spiel> neu, IReadOnlyList<Sternschritt> schritte) = Sternverbesserung.OhneNachteil(staffel, Berechnungsoptionen.Standard, Stufeneinteilung.Standard, plan, [], regel, 2);

        double[] vorher = Stufeneinteilung.Anzahlen(Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard)).Anzahl;
        double[] nachher = Stufeneinteilung.Anzahlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = neu }, Berechnungsoptionen.Standard)).Anzahl;
        Assert.All(Enumerable.Range(0, vorher.Length).Where(i => Stufeneinteilung.HatAnzahl((Kostenkriterium)i)), i => Assert.True(nachher[i] <= vorher[i], $"{(Kostenkriterium)i}: {vorher[i]} → {nachher[i]}"));
        Assert.All(schritte, x => Assert.True(x.Nachher < x.Vorher));
        Assert.Equal(schritte.Count == 0, ReferenceEquals(neu, plan));
    }

    /// <summary>
    /// Zwei Spiele einer Mannschaft am selben Tag (Koppeltermin) passen ins Modell der Teilneuplanung: Die genäherten Pausen
    /// verlangten dafür früher eine Hilfsvariable ≥ 2 – „Der Plan passt nicht ins Modell“.
    /// </summary>
    [HighsFact]
    public void Neuplanen_nimmt_Plaene_mit_Koppelterminen_an()
    {
        Staffel staffel = Laden("R21_Verbandsoberliga (1).xml", mitPlan: true);
        Assert.Contains(staffel.BestehenderSpielplan.Where(s => s.Zeitpunkt is not null).GroupBy(s => (s.Heim, s.Zeitpunkt!.Value.Date)), g => g.Count() > 1);
        var einstellungen = new Neuplanungseinstellungen(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2), Startwert: 3);

        Neuplanungsbericht bericht = Ligaschranke.Neuplanen(staffel, staffel.BestehenderSpielplan, Berechnungsoptionen.Standard, new Highsbruecke(), Stufeneinteilung.Standard, einstellungen);

        Assert.True(bericht.Schritte > 0, string.Join(Environment.NewLine, bericht.Protokoll));
    }

    /// <summary>
    /// Alternativen in B: R16 mit parallelen Spielen und Sperrterminen in B. Der Plan der Summe hat 4 parallele Spiele und 4
    /// Sperrtermine; allein gehen 3 parallele Spiele – die Alternative hält sie und zahlt mit einem Sperrtermin mehr. Die Summe B
    /// beginnt mit der besten Alternative und ist bewiesen.
    /// </summary>
    [HighsFact]
    public void Mindestabstand_als_Wunsch_kommt_erst_nach_Stufe_A_ins_Modell_und_zaehlt_trotzdem()
    {
        // Beim DTTB und TTVWH ein Wunsch (Peter, 22.12.2026): Der Plan zählt im Modell so viele wie in der Bewertung.
        Staffel staffel = Laden("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml");
        Stufeneinteilung einteilung = Stufeneinteilung.AusText("A:Hallenbelegung,Sperrtermine;B:DreiTageAbstand,UngleichHeimAuswaerts");
        Schrankenbericht bericht = Ligaschranke.Berechnen(staffel, Berechnungsoptionen.Standard, new Highsbruecke(), TimeSpan.FromSeconds(10), einteilung, null, mitVarianten: false, mitStufeC: false);

        Stufenwert wert = einteilung.Zaehlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = bericht.Plan }, Berechnungsoptionen.Standard));
        Assert.Equal(0, wert.Harte);
        Assert.Contains(bericht.Stufen, x => x.Kriterium == Kostenkriterium.DreiTageAbstand && x.Stufe[0] == 'B');
        Assert.True(bericht.SummeB!.Schranke <= wert.B, $"Schranke {bericht.SummeB.Schranke}, Plan {wert.B}");
        Assert.Equal(bericht.SummeB.Gefunden, wert.B);
    }

    [HighsFact]
    public void Alternativen_in_B_halten_ein_Kriterium_bestmoeglich()
    {
        Staffel staffel = Laden("R16_Bezirksoberliga_Rheinhessen_Nord (1).xml");
        Stufeneinteilung einteilung = Stufeneinteilung.AusText("A:Hallenbelegung;B:ParalleleSpiele,Sperrtermine,Auswaertskoppel,Heimkoppel,Ausweichtermine,Pflichtspieltage");

        var zwischen = new List<Schrankenbericht>();
        void Melden(Schrankenfortschritt f)
        {
            if (f.Zwischenbericht is { } z)
            {
                zwischen.Add(z);
            }
        }

        Schrankenbericht bericht = Ligaschranke.Berechnen(staffel, Berechnungsoptionen.Standard, new Highsbruecke(), Kette, einteilung, Melden, StufeC);

        Assert.Equal((0, 8), (bericht.SchrankeA, bericht.SchrankeB));

        // Vorn der Plan für die Summe in B (bewiesen: „Plan B optimal“), dann die Varianten mit Vorrang (allein bewiesen). Welche
        // es gibt, hängt davon ab, welchen Plan der Summe HiGHS in der Zeit findet (unter Last ein anderer) – mit Vorrang für
        // parallele Spiele ist meist eine dabei.
        IReadOnlyList<Planalternative> varianten = bericht.Alternativen ?? [];
        Assert.Null(varianten[0].Kriterium);
        Assert.Equal("Plan B optimal", varianten[0].Name);
        Assert.All(varianten, a => Assert.True(a.Bewiesen));
        Assert.All(varianten.Skip(1), a => Assert.Contains(a.Kriterium!.Value, einteilung.B));

        // Schon vor der Stufe C kommt ein Bericht mit A, B und den Varianten (zum Wählen, während C rechnet).
        Schrankenbericht vorC = Assert.Single(zwischen);
        Assert.Equal((0, 8), (vorC.SchrankeA, vorC.SchrankeB));
        Assert.DoesNotContain(vorC.Stufen, x => x.Stufe[0] == 'C');
        Assert.Equal("Plan B optimal", (vorC.Alternativen ?? [])[0].Name);
        foreach (Planalternative alternative in varianten.Skip(1))
        {
            Planbewertung b = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = alternative.Plan }, Berechnungsoptionen.Standard);
            Assert.Equal(0, b.NichtTerminiert + b.UngueltigeSpiele + Anzahl(b, MannschaftsKostenart.Hallenbelegung));
            Assert.True(einteilung.Zaehlen(b).B >= 8);
            if (alternative.Kriterium == Kostenkriterium.ParalleleSpiele)
            {
                Assert.Equal(3, Anzahl(b, MannschaftsKostenart.ParalleleSpiele));
            }
        }

        // Nachbessern (Teilneuplanung je Variante): Das Kriterium der Variante bleibt bei seinem Wert, und keine Variante wird
        // nach Stufen schlechter.
        Schrankenbericht nachgebessert = Ligaschranke.VariantenNachbessern(staffel, Berechnungsoptionen.Standard, new Highsbruecke(), einteilung, bericht, TimeSpan.FromSeconds(5));
        IReadOnlyList<Planalternative> neu = nachgebessert.Alternativen ?? [];
        Assert.Equal(varianten.Select(v => v.Name), neu.Select(v => v.Name));
        for (int i = 0; i < varianten.Count; i++)
        {
            Planbewertung vorher = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = varianten[i].Plan }, Berechnungsoptionen.Standard);
            Planbewertung nachher = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = neu[i].Plan }, Berechnungsoptionen.Standard);
            Assert.False(Stufenvergleich.Besser(einteilung.Zaehlen(vorher), einteilung.Zaehlen(nachher)), varianten[i].Name);
            if (varianten[i].Kriterium == Kostenkriterium.ParalleleSpiele)
            {
                Assert.True(Anzahl(nachher, MannschaftsKostenart.ParalleleSpiele) <= 3);
            }
        }
    }

    /// <summary>
    /// Startlösung: Mit dem Plan einer ersten Rechnung als bestem Plan der Generierung kommt dieselbe Schranke heraus, und der
    /// Plan ist in A und B nicht schlechter. Die Schranke sinkt bei einer neuen Rechnung desselben Modells nie (Gedächtnis).
    /// </summary>
    [HighsFact]
    public void Startplan_der_Generierung_wird_genutzt()
    {
        Staffel staffel = Laden("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml");
        Schrankenbericht erste = Ligaschranke.Berechnen(staffel, Berechnungsoptionen.Standard, new Highsbruecke(), Kette, zeitStufeC: StufeC);
        int gefragt = 0;

        Schrankenbericht zweite = Ligaschranke.Berechnen(staffel, Berechnungsoptionen.Standard, new Highsbruecke(), Kette, zeitStufeC: StufeC, startplan: () =>
        {
            gefragt++;
            return erste.Plan;
        });

        Assert.Equal(3, gefragt);
        Assert.Equal((erste.SchrankeA, erste.SchrankeB), (zweite.SchrankeA, zweite.SchrankeB));
        Assert.All(zweite.Stufen.Zip(erste.Stufen), p => Assert.True(p.First.Schranke >= p.Second.Schranke, p.First.Stufe));
        Stufeneinteilung e = Stufeneinteilung.Standard.Vervollstaendigt();
        Stufenwert vorher = e.Zaehlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = erste.Plan }, Berechnungsoptionen.Standard));
        Stufenwert nachher = e.Zaehlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = zweite.Plan }, Berechnungsoptionen.Standard));
        Assert.True((nachher.Harte, nachher.A, nachher.B).CompareTo((vorher.Harte, vorher.A, vorher.B)) <= 0, $"{vorher} → {nachher}");
    }

    /// <summary>
    /// Die Teilneuplanung des Automodus mit einer HiGHS-Linie: Sie beginnt nach der Basisoptimierung, plant Ausschnitte neu und
    /// meldet den Stand für den Leitstand; die Linie rechnet A und B zusammen. Beenden bricht HiGHS ab.
    /// </summary>
    /// <returns>Der Testlauf.</returns>
    [HighsFact]
    public async Task Teilneuplanung_mit_Linie_plant_Ausschnitte_und_endet_sofort()
    {
        Staffel staffel = Laden("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml", mitPlan: true);
        Optimierungseinstellungen einstellungen = Optimierungseinstellungen.Standard with
        {
            Kerne = 1,
            Startwert = 11,
            Automodus = true,
            AutoOhneGrundlauf = true,
        };
        using var optimierer = new Inseloptimierer(staffel, Berechnungsoptionen.Standard, einstellungen);
        optimierer.Rechnen(5_000);
        Assert.NotNull(optimierer.BesterGelenkt());

        var planer = new Teilneuplaner(optimierer, staffel, Berechnungsoptionen.Standard, new Highsbruecke(), Stufeneinteilung.Standard, arbeiter: 1, linienloeser: _ => new Highsbruecke(), linien: 1);
        Assert.Equal("wartet auf das Ende der Basisoptimierung · 1 HiGHS-Linien", planer.Stand.Zustand);
        planer.Starten();
        var uhr = System.Diagnostics.Stopwatch.StartNew();
        while (planer.Stand.Ausschnitte < 2 && uhr.Elapsed < TimeSpan.FromSeconds(90))
        {
            await Task.Delay(200);
        }

        Teilneuplanungsstand stand = planer.Stand;
        Assert.True(stand.Ausschnitte >= 2, stand.Zustand);
        Assert.DoesNotContain("Fehler", stand.Zustand, StringComparison.Ordinal);
        Assert.NotEmpty(stand.Verlauf ?? []);
        Assert.NotEmpty(stand.Groessen ?? []);

        uhr.Restart();
        planer.Dispose();
        planer.Dispose();
        Assert.True(uhr.Elapsed < TimeSpan.FromSeconds(5), $"Beenden dauerte {uhr.Elapsed}.");
    }

    private static int Anzahl(Planbewertung b, MannschaftsKostenart art) => b.Mannschaften.Sum(m => Math.Max(0, m.JeKostenart[(int)art].Anzahl));

    /// <summary>Die Verstöße je Kriterium nach der Bewertung (Spieltage aus den Zusatzzahlen).</summary>
    private static IEnumerable<int> Echt(Staffel staffel, Berechnungsoptionen optionen, IEnumerable<Kostenkriterium> kriterien)
    {
        Planbewertung b = Referenzbewertung.Bewerten(staffel, optionen);
        Zusatzverstoesse z = b.Zusatz!;
        return kriterien.Select(k => k switch
        {
            Kostenkriterium.Spieltaglaenge => z.SpieltageLaenge,
            Kostenkriterium.Spieltagueberlappung => z.SpieltageUeberlappung,
            Kostenkriterium.LetzterSpieltagLaenge => z.LetzterLaenge,
            Kostenkriterium.LetzterSpieltagUeberlappung => z.LetzterUeberlappung,
            Kostenkriterium.Spielverteilung => z.Spielverteilung.Sum(),
            Kostenkriterium.AbstandHeimAuswaerts => z.HinRueckAusserhalb!.Sum(),
            _ => b.Mannschaften.Sum(m => Math.Max(0, m.JeKostenart[(int)k].Anzahl)),
        });
    }

    private static Staffel OhneUngueltige(Staffel staffel, Berechnungsoptionen optionen)
    {
        double Ungueltig(IReadOnlyList<Spiel> plan) => Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen).UngueltigeSpiele;
        IReadOnlyList<Spiel> alle = staffel.BestehenderSpielplan;
        double voll = Ungueltig(alle);
        return voll == 0 ? staffel : staffel with { BestehenderSpielplan = [.. alle.Where(s => Ungueltig([.. alle.Where(x => !ReferenceEquals(x, s))]) >= voll)] };
    }

    private static Staffel Laden(string datei, bool mitPlan = false)
    {
        string pfad = Path.Combine(Testdaten.Referenz, "eingabe", datei);
        DatenKnoten stand = ClickTtNachPlanDaten.Laden(pfad);
        string aenderungen = Path.ChangeExtension(pfad, ".modifications");
        if (File.Exists(aenderungen))
        {
            stand.Zusammenfuehren(PlanDatenDatei.Laden(aenderungen));
        }

        Staffel staffel = StaffelAbbildung.AusPlanDaten(stand);
        return mitPlan ? staffel : staffel with { BestehenderSpielplan = [] };
    }
}
