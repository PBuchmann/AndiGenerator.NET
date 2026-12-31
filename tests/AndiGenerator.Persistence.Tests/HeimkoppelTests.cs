// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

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

/// <summary>
/// Heimkoppel „unbedingt“ und „wenn möglich“ (Peter, 12.11.2026): click-TT meldet <c>coupleGame="hard"</c> bzw. <c>"soft"</c>.
/// Die Kostentabelle rechnet wie im Original beide zusammen (unbedingt 1, wenn möglich ¼); der Automodus zählt sie getrennt –
/// „unbedingt“ als Heimkoppel (Standard B), „wenn möglich“ als eigenes Kriterium (Standard C).
/// </summary>
public sealed class HeimkoppelTests
{
    private const string R21 = "R21_Verbandsoberliga (1).xml";

    [Fact]
    public void Unbedingt_und_wenn_moeglich_zaehlen_getrennt()
    {
        Staffel staffel = Laden(R21);
        Assert.NotEmpty(staffel.BestehenderSpielplan);
        Planbewertung b = Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard);
        IReadOnlyList<Koppelstand> koppeln = b.Zusatz!.Koppeln!;
        Assert.Equal(b.Mannschaften.Count, koppeln.Count);

        // Gewünscht wie im Original (je Runde gedeckelt), nur nach Art getrennt; verfehlt mindestens so viele wie im Original
        // (ein erfüllter Wunsch „wenn möglich“ gleicht keinen verfehlten „unbedingt“ mehr aus).
        int original = b.Mannschaften.Sum(m => Math.Max(0, m.JeKostenart[(int)MannschaftsKostenart.Heimkoppel].Anzahl));
        Assert.Equal(b.Mannschaften.Sum(m => Math.Max(0, m.JeKostenart[(int)MannschaftsKostenart.Heimkoppel].Gesamtzahl)), koppeln.Sum(k => k.SollHart + k.SollWeich));
        Assert.True(koppeln.Sum(k => k.SollHart) > 0 && koppeln.Sum(k => k.SollWeich) > 0, "Die Staffel soll beide Arten haben.");
        Assert.True(koppeln.Sum(k => k.Hart + k.Weich) >= original);
        Assert.All(koppeln, k => Assert.True(k.Hart <= k.SollHart && k.Weich <= k.SollWeich));

        (double[] anzahl, _) = Stufeneinteilung.Anzahlen(b);
        Assert.Equal(koppeln.Sum(k => k.Hart), anzahl[(int)Kostenkriterium.Heimkoppel]);
        Assert.Equal(koppeln.Sum(k => k.Weich), anzahl[(int)Kostenkriterium.HeimkoppelWennMoeglich]);

        // Die Qualitätsansicht zeigt beide Zeilen: „unbedingt“ in B, „wenn möglich“ in C.
        IReadOnlyList<Qualitaetskriterium> zeilen = Planqualitaet.Kriterien(b);
        Qualitaetskriterium hart = Assert.Single(zeilen, z => z.Kriterium == Kostenkriterium.Heimkoppel);
        Qualitaetskriterium weich = Assert.Single(zeilen, z => z.Kriterium == Kostenkriterium.HeimkoppelWennMoeglich);
        Assert.StartsWith("B", hart.Stufe, StringComparison.Ordinal);
        Assert.Equal("Heimkoppel unbedingt", hart.Name);
        Assert.Equal((koppeln.Sum(k => k.Hart), koppeln.Sum(k => k.SollHart)), (hart.Anzahl, hart.Gesamtzahl));
        Assert.StartsWith("C", weich.Stufe, StringComparison.Ordinal);
        Assert.Equal("Heimkoppel wenn möglich", weich.Name);
        Assert.Equal((koppeln.Sum(k => k.Weich), koppeln.Sum(k => k.SollWeich)), (weich.Anzahl, weich.Gesamtzahl));
    }

    [Fact]
    public void Der_Automodus_zaehlt_wie_die_Bewertung()
    {
        // KernPlan.StufenBewerten (Automodus) und das Zählziel der Suche zählen dieselben Zahlen wie die Bewertung.
        Staffel staffel = Laden(R21);
        Planbewertung b = Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard);
        (double[] erwartet, _) = Stufeneinteilung.Anzahlen(b);
        Stufe[] stufen = Stufeneinteilung.Standard.Vervollstaendigt().AlsFeld();
        var plan = new KernPlan(RefPlan.Laden(staffel, Berechnungsoptionen.Standard)) { Zaehlziel = new Zaehlziel(stufen) };
        plan.Sortieren();
        double wert = plan.Kosten();
        double[] anzahl = new double[Stufeneinteilung.AnzahlKriterien];
        Stufenwert stufenwert = plan.StufenBewerten(stufen, anzahl, new double[Stufeneinteilung.AnzahlKriterien]);

        Assert.Equal(erwartet[(int)Kostenkriterium.Heimkoppel], anzahl[(int)Kostenkriterium.Heimkoppel]);
        Assert.Equal(erwartet[(int)Kostenkriterium.HeimkoppelWennMoeglich], anzahl[(int)Kostenkriterium.HeimkoppelWennMoeglich]);
        Assert.Equal((stufenwert.Harte * 1e12) + (stufenwert.A * 1e9) + (stufenwert.B * 1e6) + stufenwert.CAnzahl, Math.Floor(wert));
    }

    // Mannschaften, Koppeln „unbedingt“ und „wenn möglich“ in Vor- und Rückrunde, erwartet dieselben gedeckelt.
    [Theory]
    [InlineData(12, false, new[] { 3, 4 }, new[] { 0, 0 }, new[] { 3, 2 }, new[] { 0, 0 })]
    [InlineData(12, true, new[] { 3, 4 }, new[] { 0, 0 }, new[] { 2, 2 }, new[] { 0, 0 })]
    [InlineData(12, false, new[] { 2, 2 }, new[] { 2, 2 }, new[] { 2, 2 }, new[] { 1, 0 })]
    [InlineData(10, false, new[] { 3, 3 }, new[] { 1, 1 }, new[] { 2, 2 }, new[] { 0, 0 })]
    [InlineData(8, false, new[] { 0, 1 }, new[] { 3, 3 }, new[] { 0, 1 }, new[] { 2, 0 })]
    public void Nicht_mehr_Koppeln_als_Heimspiele_hergeben(int mannschaften, bool wieOriginal, int[] hoch, int[] weich, int[] hochErwartet, int[] weichErwartet)
    {
        Koppelgrenze.Deckeln(hoch, weich, mannschaften, wieOriginal);
        Assert.Equal(hochErwartet, hoch);
        Assert.Equal(weichErwartet, weich);
    }

    [Fact]
    public void Wenn_moeglich_steht_im_Standard_in_C()
    {
        Stufeneinteilung standard = Stufeneinteilung.Standard;
        Assert.Contains(Kostenkriterium.Heimkoppel, standard.B);
        Assert.Contains(Kostenkriterium.HeimkoppelWennMoeglich, standard.C);
        Assert.True(Stufeneinteilung.HatAnzahl(Kostenkriterium.HeimkoppelWennMoeglich));
        Stufeneinteilung gelesen = Stufeneinteilung.AusText("A:Hallenbelegung;B:Heimkoppel,HeimkoppelWennMoeglich");
        Assert.Contains(Kostenkriterium.HeimkoppelWennMoeglich, gelesen.B);
    }

    [HighsFact]
    public void Nicht_beruecksichtigt_zaehlt_nirgends()
    {
        // Bewertung, Suche und HiGHS lassen ein Kriterium weg, das der Verband nicht prüft (Peter, 22.12.2026).
        Staffel staffel = Laden(R21);
        Gewichtung[] je = [.. Berechnungsoptionen.Standard.JeKostenart];
        je[(int)MannschaftsKostenart.Heimkoppel] = Gewichtung.NichtBeruecksichtigen;
        je[(int)MannschaftsKostenart.ParalleleSpiele] = Gewichtung.NichtBeruecksichtigen;
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard with { JeKostenart = je };
        Kostenkriterium[] ohne = [Kostenkriterium.Heimkoppel, Kostenkriterium.HeimkoppelWennMoeglich, Kostenkriterium.ParalleleSpiele];
        (double[] vorher, _) = Stufeneinteilung.Anzahlen(Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard));
        Assert.All(ohne, k => Assert.True(vorher[(int)k] > 0, k.ToString()));

        Planbewertung b = Referenzbewertung.Bewerten(staffel, optionen);
        (double[] bewertung, _) = Stufeneinteilung.Anzahlen(b);
        (double[] schnell, _) = Stufeneinteilung.Anzahlen(Kernbewertung.Bewerten(staffel, optionen));
        double[] suche = new double[Stufeneinteilung.AnzahlKriterien];
        new KernPlan(RefPlan.Laden(staffel, optionen)).StufenBewerten(Stufeneinteilung.Standard.Vervollstaendigt().AlsFeld(), suche, new double[Stufeneinteilung.AnzahlKriterien]);
        Dictionary<Kostenkriterium, int>? modell = Ligaschranke.ImModellZaehlen(staffel, staffel.BestehenderSpielplan, optionen, new Highsbruecke(), [.. ohne, Kostenkriterium.UngleichHeimAuswaerts]);
        Assert.NotNull(modell);
        Assert.All(ohne, k => Assert.Equal((0, 0, 0, 0), ((int)bewertung[(int)k], (int)schnell[(int)k], (int)suche[(int)k], modell.GetValueOrDefault(k))));
        Assert.Equal(vorher[(int)Kostenkriterium.Sperrtermine], bewertung[(int)Kostenkriterium.Sperrtermine]);

        Stufeneinteilung inC = Stufeneinteilung.Standard with { A = [], B = [], C = ohne };
        Assert.DoesNotContain(Planqualitaet.Kriterien(b, inC), q => q.Kriterium is { } k && ohne.Contains(k));
    }

    [HighsFact]
    public void Das_Modell_von_HiGHS_zaehlt_hoechstens_so_viele()
    {
        // Eine untere Schranke darf nie mehr Verstöße zählen als die Bewertung (sonst wäre sie falsch bewiesen).
        Staffel staffel = Laden(R21);
        Planbewertung b = Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard);
        (double[] echt, _) = Stufeneinteilung.Anzahlen(b);
        Dictionary<Kostenkriterium, int>? modell = Ligaschranke.ImModellZaehlen(
            staffel,
            staffel.BestehenderSpielplan,
            Berechnungsoptionen.Standard,
            new Highsbruecke(),
            [Kostenkriterium.Heimkoppel, Kostenkriterium.HeimkoppelWennMoeglich]);

        Assert.NotNull(modell);
        Assert.True(modell[Kostenkriterium.Heimkoppel] <= echt[(int)Kostenkriterium.Heimkoppel]);
        Assert.True(modell[Kostenkriterium.HeimkoppelWennMoeglich] <= echt[(int)Kostenkriterium.HeimkoppelWennMoeglich]);
    }

    [HighsTheory]
    [InlineData("false", "13.09.2026 10:00;12.09.2026 18:00", 1, 0)]
    [InlineData("false", "05.09.2026 18:00;06.09.2026 10:00", 1, 0)]
    [InlineData("true", "05.09.2026 18:00;06.09.2026 10:00", 1, 1)]
    [InlineData("false", "13.09.2026 10:00;13.09.2026 14:00", 0, 0)]
    [InlineData("false", "12.09.2026 18:00;13.09.2026 10:00;13.09.2026 14:00", 0, null)]
    public void Nur_zwei_Heimspiele_an_einem_Tag_erfuellen_den_Wunsch(string noDoubleDays, string spiele, int verfehlt, int? zuKurz)
    {
        // Ein Doppelwochenende erfüllt keinen Koppelwunsch, zwei Heimspiele am gewünschten Tag schon – auch mit einem weiteren am
        // Tag davor. Erlaubt ist es trotzdem und dann kein Verstoß gegen den Mindestabstand (Peter, 22.12.2026).
        string[] gegner = ["B", "C", "D", "E"];
        string plan = string.Concat(spiele.Split(';').Select((z, i) => $"""<game day="{z[..10]}" time="{z[11..]}" homeTeam="A" guestTeam="{gegner[i]}"/>"""));
        string teams = string.Concat(gegner.Select((g, i) => $"""<team clubId="{i + 2}" id="{i + 2}" number="1"><name>{g}</name><gameDays><homeGame day="{3 + i:00}.10.2026" time="18:00"/></gameDays></team>"""));
        string xml = $"""
            <?xml version="1.0" encoding="utf-8"?>
            <TT name="Test" id="1" gender="Erwachsene" from="17.08.2026" until="09.05.2027" mid="07.12.2026"><existingSchedule>{plan}</existingSchedule><teams>
            <team clubId="1" id="1" number="1" noDoubleDays="{noDoubleDays}"><name>A</name><gameDays>
            <homeGame day="05.09.2026" time="18:00"/><homeGame day="06.09.2026" time="10:00"/>
            <homeGame day="12.09.2026" time="18:00"/><homeGame day="13.09.2026" time="10:00" coupleGame="soft"/>
            </gameDays></team>{teams}</teams></TT>
            """;
        Staffel staffel = StaffelAbbildung.AusPlanDaten(ClickTtNachPlanDaten.Erzeugen(ClickTtLeser.Lesen(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)))));
        Planbewertung b = Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard);

        Assert.Equal(new Koppelstand(0, verfehlt, 0, 1), b.Zusatz!.Koppeln![0]);
        Assert.Equal(verfehlt, b.Mannschaften[0].JeKostenart[(int)MannschaftsKostenart.Heimkoppel].Anzahl);
        if (zuKurz is int erwartet)
        {
            Assert.Equal(erwartet, b.Mannschaften[0].JeKostenart[(int)MannschaftsKostenart.DreiTageAbstand].Anzahl);
        }

        Dictionary<Kostenkriterium, int>? modell = Ligaschranke.ImModellZaehlen(staffel, staffel.BestehenderSpielplan, Berechnungsoptionen.Standard, new Highsbruecke(), [Kostenkriterium.HeimkoppelWennMoeglich]);
        Assert.True(modell is null || modell[Kostenkriterium.HeimkoppelWennMoeglich] == verfehlt);
    }

    /// <summary>
    /// Koppelspieltage zu Hause nacheinander (Peter, 28.12.2026): Beim RTTVR sind zwei erlaubt, ab dem dritten zählt eine lange Serie. Beim
    /// „Besten Plan“ der übrigen Verbände zählt wie bei Meinl jeder Spieltag, der auf zwei Heimspiele folgt.
    /// </summary>
    /// <param name="tage">So viele Koppelspieltage nacheinander.</param>
    /// <param name="rttvr">Die langen Serien beim RTTVR.</param>
    /// <param name="wieMeinl">Die langen Serien bei den übrigen Verbänden.</param>
    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(2, 0, 1)]
    [InlineData(3, 1, 2)]
    public void Zwei_Koppelspieltage_nacheinander_sind_nur_beim_RTTVR_keine_Serie(int tage, int rttvr, int wieMeinl)
    {
        string[] tag = ["05.09.2026", "12.09.2026", "19.09.2026"];
        string[] gegner = ["B", "C", "D", "E", "F", "G"];
        string plan = string.Concat(gegner.Take(2 * tage).Select((g, i) => $"""<game day="{tag[i / 2]}" time="{(i % 2 == 0 ? "14:00" : "18:00")}" homeTeam="A" guestTeam="{g}"/>"""));
        string teams = string.Concat(gegner.Select((g, i) => $"""<team clubId="{i + 2}" id="{i + 2}" number="1"><name>{g}</name><gameDays><homeGame day="{3 + i:00}.10.2026" time="18:00"/></gameDays></team>"""));
        string heim = string.Concat(tag.Select(t => $"""<homeGame day="{t}" time="14:00" coupleGame="soft"/>"""));
        string xml = $"""
            <?xml version="1.0" encoding="utf-8"?>
            <TT name="Test" id="1" gender="Erwachsene" from="17.08.2026" until="09.05.2027" mid="07.12.2026"><existingSchedule>{plan}</existingSchedule><teams>
            <team clubId="1" id="1" number="1"><name>A</name><gameDays>{heim}</gameDays></team>{teams}</teams></TT>
            """;
        Staffel staffel = StaffelAbbildung.AusPlanDaten(ClickTtNachPlanDaten.Erzeugen(ClickTtLeser.Lesen(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)))));
        foreach ((string kennung, int erwartet) in new[] { ("rttvr", rttvr), ("dttb", wieMeinl) })
        {
            Staffel s = staffel with { Kriterienstufen = Verbandsprofil.Gewaehlt(Verband.Finden(kennung), null).Text() };
            Assert.Equal(erwartet, Referenzbewertung.Bewerten(s, Berechnungsoptionen.Standard).Zusatz!.WechselSerie!.Sum());

            // Der Löser zählt genauso.
            Dictionary<Kostenkriterium, int>? modell = Ligaschranke.ImModellZaehlen(s, s.BestehenderSpielplan, Berechnungsoptionen.Standard, new Highsbruecke(), [Kostenkriterium.WechselSerie]);
            Assert.True(modell is null || modell[Kostenkriterium.WechselSerie] == erwartet);
        }
    }

    private static Staffel Laden(string datei)
    {
        string pfad = Path.Combine(Testdaten.Referenz, "eingabe", datei);
        DatenKnoten stand = ClickTtNachPlanDaten.Laden(pfad);
        string aenderungen = Path.ChangeExtension(pfad, ".modifications");
        if (File.Exists(aenderungen))
        {
            stand.Zusammenfuehren(PlanDatenDatei.Laden(aenderungen));
        }

        return StaffelAbbildung.AusPlanDaten(stand);
    }
}
