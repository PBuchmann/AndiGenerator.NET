// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Kostenkachel: prozentuale Verbesserung seit dem ersten gültigen Plan bzw. seit der letzten Kostenanpassung.</summary>
public sealed class GenerierungsanzeigeTests
{
    [Fact]
    public void Verbesserung_bezieht_sich_nach_einer_Kostenanpassung_auf_den_ersten_Plan_danach()
    {
        var anzeige = new Generierungsanzeige();

        anzeige.Uebernehmen(Stand(30_000_000_000));
        Assert.Equal("Plan hat noch harte Fehler", anzeige.KostenHinweis);

        anzeige.Uebernehmen(Stand(1000));
        Assert.Equal("seit dem ersten gültigen Plan unverändert", anzeige.KostenHinweis);

        anzeige.Uebernehmen(Stand(500));
        Assert.Equal("−50 % seit dem ersten gültigen Plan", anzeige.KostenHinweis);

        anzeige.KostenAngepasst();
        anzeige.Uebernehmen(Stand(2000));
        Assert.Equal("seit der letzten Kostenanpassung unverändert", anzeige.KostenHinweis);

        anzeige.Uebernehmen(Stand(1500));
        Assert.Equal("−25 % seit der letzten Kostenanpassung", anzeige.KostenHinweis);
    }

    [Fact]
    public void Eine_Kachel_zeigt_je_nach_Verfahren_Kosten_oder_Verstoesse()
    {
        var anzeige = new Generierungsanzeige();
        Assert.Equal("Gesamtkosten (bester Plan)", anzeige.Titel);
        anzeige.Uebernehmen(Stand(1000));
        Assert.False(anzeige.ZeigtVerstoesse);
        Assert.Equal("Kostenoptimierung · Gesamtkosten", anzeige.Titel);

        var lenkung = new Lenkungsstand(
            new Stufenwert(0, 14, 14, 0, 290, 1_253_211),
            new Stufenwert(0, 3, 4, 2, 316, 3_680_712),
            new Stufenwert(0, 5, 4, 3, 320, 3_900_000),
            "Glätten WechselHeimAuswaerts",
            "Optimierung Stufe C",
            7,
            1,
            Berechnungsoptionen.Standard,
            ["38 s angehoben: ParalleleSpiele TSV A Hoch"],
            [Kostenkriterium.Spielverteilung]);
        anzeige.Uebernehmen(Stand(1000) with { Lenkung = lenkung });

        Assert.True(anzeige.ZeigtVerstoesse);
        Assert.Equal("Optimierung Stufe C", anzeige.Titel);
        Assert.Equal(Planqualitaet.Name(Kostenkriterium.Spielverteilung), anzeige.Phase);

        // Alle Kriterien werden genannt, auch viele (unten in der Kachel ist Platz).
        Kostenkriterium[] viele = [Kostenkriterium.Hallenbelegung, Kostenkriterium.ParalleleSpiele, Kostenkriterium.Pflichtspieltage, Kostenkriterium.Sperrtermine];
        anzeige.Uebernehmen(Stand(1000) with { Lenkung = lenkung with { Kriterien = viele } });
        Assert.Equal(string.Join(", ", viele.Select(Planqualitaet.Name)), anzeige.Phase);
        Assert.Equal("14 →", anzeige.BasisA);
        Assert.Equal("14 →", anzeige.BasisB);
        Assert.Equal("290 →", anzeige.BasisC);
        Assert.Equal("erster Plan wird bewertet …", anzeige.KostenHinweis);

        anzeige.Uebernehmen(Stand(900));
        Assert.False(anzeige.ZeigtVerstoesse);
        Assert.Equal("Kostenoptimierung · Gesamtkosten", anzeige.Titel);
        Assert.Equal("–", anzeige.VerstossA);
        Assert.Equal(string.Empty, anzeige.Phase);
        Assert.Equal(string.Empty, anzeige.BasisA);
    }

    [Fact]
    public void Verlauf_sammelt_nur_waehrend_gerechnet_wird_und_verdichtet_sich()
    {
        var verlauf = new Suchverlauf();
        verlauf.Hinzufuegen(Stand(1000));
        verlauf.Hinzufuegen(Stand(900) with { Pausiert = true });
        Assert.Single(verlauf.Punkte);

        for (int i = 0; i < Suchverlauf.HoechstePunkte; i++)
        {
            verlauf.Hinzufuegen(Stand(800 - i));
        }

        Assert.True(verlauf.Punkte.Count <= Suchverlauf.HoechstePunkte);
        Assert.Equal(1000, verlauf.Punkte[0].Kosten);
        Assert.Equal(800 - Suchverlauf.HoechstePunkte + 1, verlauf.Punkte[^1].Kosten);
        Assert.True(verlauf.Punkte.Zip(verlauf.Punkte.Skip(1)).All(p => p.First.Sekunden <= p.Second.Sekunden));
    }

    [Fact]
    public void Verlauf_merkt_Verbesserungen_mit_Herkunft_und_Meilensteine()
    {
        Suchverlauf verlauf = Beispielverlauf.Erzeugen();

        // Jede Verbesserung mit Herkunft und Werten danach; die erste aus HiGHS bringt A von 35 auf 10.
        Assert.Equal(18, verlauf.Verbesserungen.Count);
        Assert.Equal(["Inseln", "HiGHS", "Teilneuplanung"], verlauf.Verbesserungen.Select(v => v.Herkunft).Distinct());
        Verlaufsverbesserung highs = verlauf.Verbesserungen.First(v => v.Herkunft == "HiGHS");
        Assert.Equal((78, 10, 29), (highs.Sekunden, highs.A, highs.B));
        Assert.Contains(highs.Aenderungen, a => a.Besser && a.Text.Contains("35 → 10", StringComparison.Ordinal));

        // Meilensteine in zeitlicher Reihenfolge.
        Assert.Equal(["Basisoptimierung fertig", "A bestmöglich", "Festgelegt: Plan B optimal"], verlauf.Meilensteine.Select(m => m.Text));
        Assert.Equal(10, verlauf.Punkte[^1].SchrankeA);
        Assert.True(verlauf.Punkte[^1].Suche > 0.8);
    }

    /// <summary>
    /// Ein Plan mit Spielen ohne gültigen Termin erscheint im Verlauf mit seinen Verstößen, die Spiele ohne Termin zählen extra
    /// (Peter, 12.11.2026): Vorher fiel er weg, und hatte der beste Plan den ganzen Lauf harte Fehler, zeigte der Verlauf die
    /// Kosten statt der Stufen des Automodus.
    /// </summary>
    [Fact]
    public void Plan_mit_Spielen_ohne_Termin_zaehlt_sie_im_Verlauf_extra()
    {
        var verlauf = new Suchverlauf();
        static Optimierungsstand Basis(int a, int harte)
        {
            var lenkung = new Lenkungsstand(null, new Stufenwert(harte, a, 30, 0, 300, 0), null, string.Empty, "Basisoptimierung", 0, 0, Berechnungsoptionen.Standard, []);
            var raum = new Maschinenraum([], [], 0, null, 0, [new(Kostenkriterium.ParalleleSpiele, a, Stufe.A)], 1, BesterHarte: harte);
            return new Optimierungsstand(true, false, 100, 10, 1000, 1, TimeSpan.Zero, null, [], lenkung, raum);
        }

        verlauf.Hinzufuegen(Basis(12, 40), 1);
        verlauf.Hinzufuegen(Basis(40, 0), 2);

        Assert.Equal([12, 40], verlauf.Punkte.Select(p => p.A));
        Assert.Equal([40, 0], verlauf.Punkte.Select(p => p.Harte));
        Assert.All(verlauf.Punkte, p => Assert.Equal("Basisoptimierung", p.Phase));
    }

    /// <summary>
    /// Verstöße über harten Grenzen zählen im Automodus wie harte Fehler, erscheinen im Verlauf aber getrennt von den Spielen
    /// ohne gültigen Termin (Peter, 17.11.2026: Der Verlauf zeigte 4 „ohne gültigen Termin“, die Qualitätsansicht keine – es
    /// waren 4 Sperrtermine über der Grenze 0).
    /// </summary>
    [Fact]
    public void Verstoesse_ueber_harten_Grenzen_sind_keine_Spiele_ohne_Termin()
    {
        var wert = new Stufenwert(4, 14, 200, 0, 214, 0, Ueber: 4);
        Assert.Equal(0, wert.OhneTermin);
        Assert.Contains("davon über harten Grenzen 4", wert.ToString(), StringComparison.Ordinal);

        var verlauf = new Suchverlauf();
        var lenkung = new Lenkungsstand(null, wert, null, string.Empty, "Optimierung Stufe A", 0, 0, Berechnungsoptionen.Standard, []);
        var raum = new Maschinenraum([], [], 0, null, 0, [new(Kostenkriterium.Sperrtermine, 4, Stufe.A)], 1, BesterHarte: wert.OhneTermin, BesterUeber: wert.Ueber);
        verlauf.Hinzufuegen(new Optimierungsstand(true, false, 100, 10, 1000, 1, TimeSpan.Zero, null, [], lenkung, raum), 1);

        Assert.Equal(0, verlauf.Punkte[0].Harte);
        Assert.Equal(4, verlauf.Punkte[0].Ueber);
    }

    private static Optimierungsstand Stand(double kosten) =>
        new(true, false, 100, 10, kosten, 1, TimeSpan.Zero, null, []);
}
