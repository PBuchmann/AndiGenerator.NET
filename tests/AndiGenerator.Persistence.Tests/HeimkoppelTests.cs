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
