// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Die Liste „Pläne im Vergleich“ der Seite „Ihr Plan“ (Peter, 01.01.2027).</summary>
public sealed class LaufvergleichTests
{
    [Fact]
    public void Je_Ziel_eine_Spalte_gemessen_am_gezeigten_Plan()
    {
        var laufplan = new Laufplan("a.xml", string.Empty, new DateTime(2027, 1, 1, 14, 20, 0, DateTimeKind.Local), TimeSpan.FromSeconds(310), false, []);
        (Kostenkriterium, Zielfarbe)[] ziele =
        [
            (Kostenkriterium.Pflichtspieltage, new Zielfarbe(Zielart.Pflicht, 1)),
            (Kostenkriterium.Heimkoppel, new Zielfarbe(Zielart.Pflicht, 2)),
            (Kostenkriterium.Auswaertskoppel, new Zielfarbe(Zielart.Wunsch, 0)),
            (Kostenkriterium.WechselSerie, new Zielfarbe(Zielart.Guete, 0)),
            (Kostenkriterium.ParalleleSpiele, new Zielfarbe(Zielart.Wunsch, 1)),
        ];
        Kostenkriterium[] pflicht = [Kostenkriterium.Pflichtspieltage, Kostenkriterium.Heimkoppel];
        var grenzen = new Dictionary<Kostenkriterium, int> { [Kostenkriterium.Auswaertskoppel] = 7, [Kostenkriterium.WechselSerie] = 21 };
        Vergleichsplan jetzt = new("Dieser Lauf", "rechnet noch", 1, Merkmale(8, 22, 2, 0), Punkte(8, 22, 2), [.. pflicht, Kostenkriterium.Auswaertskoppel], null) { Rechnet = true };
        Vergleichsplan frueher = new("Lauf", "5:10 min", 0, Merkmale(9, 20, 2, 0), Punkte(9, 20, 2), pflicht, laufplan);
        Laufvergleich v = Laufvergleich.Bilden([jetzt, frueher], 1, ziele, (2, grenzen), [Kostenkriterium.WechselSerie]);

        // Der Plan mit allen Spielen hat weniger Strafpunkte und steht oben; die Maus sagt, woraus sie bestehen.
        Assert.Equal([("Lauf", "246.000", true), ("Dieser Lauf", "100.241.100", false)], v.Zeilen.Select(z => (z.Name, z.Punkte, z.Bester)));
        Assert.Equal(
            ["246.000 Strafpunkte, weniger ist besser:", "200.000  2 × Pflichtspieltage", "45.000  9 × Auswärtskoppeln", "1.000  20 × Lange Serien"],
            v.Zeilen[0].Punktehinweis.Split(Environment.NewLine));
        Assert.Contains("100.000.000  1 ohne gültigen Termin", v.Zeilen[1].Punktehinweis, StringComparison.Ordinal);
        Assert.Equal(("240.300", "246.000", "–"), (v.MitGrenze(240_300.4, 246_000).Grenzpunkte, v.MitGrenze(250_000, 246_000).Grenzpunkte, v.Grenzpunkte));

        // Die Pflicht ist eine Summe, mit den Spielen ohne gültigen Termin; was kein Plan verfehlt, fehlt.
        Assert.Equal(["Pflicht", "Auswärtskoppel", "Lange Heim-/Auswärtsserien"], v.Spalten.Select(s => s.Name));
        Assert.Equal(["Pflicht", "Auswärts-" + Environment.NewLine + "koppeln", "Lange Serien"], v.Spalten.Select(s => s.Kopf));
        Assert.Equal([false, false, true], v.Spalten.Select(s => s.Gewaehlt));
        Assert.Equal([new("3", 1, true), new("8", -1, true), new("22", 2, false)], v.Zeilen[1].Zellen);
        Assert.Equal([new("2", 0, true), new("9", 0, false), new("20", 0, false)], v.Zeilen[0].Zellen);
        Assert.Equal((false, true, true, false), (v.Zeilen[1].Gezeigt, v.Zeilen[0].Gezeigt, v.Zeilen[1].Rechnet, v.Zeilen[0].Rechnet));
        Assert.Equal(["2", "7", "20"], v.Grenzen.Select(g => g.Zahl)); // nie mehr, als ein Plan der Liste hat

        // Zu viele Pläne: Die schlechteren ohne Namen fehlen, bis man sie sehen will; der gezeigte und die mit Namen nie.
        Vergleichsplan Plan(int i, string name) => frueher with { Lauf = laufplan with { Pfad = i + ".xml", Name = name } };
        v = Laufvergleich.Bilden([jetzt, Plan(1, string.Empty), Plan(2, string.Empty), Plan(3, "Meiner"), Plan(4, string.Empty)], 4, ziele, (null, grenzen), [], 4);
        Assert.Equal(["1.xml", "3.xml", "4.xml", null], v.Zeilen.Select(z => z.Lauf?.Pfad));
        Assert.Equal((1, "1 weiteren Plan zeigen", "–"), (v.Weitere, v.Weiteretext, v.Grenzen[0].Zahl));

        Assert.Equal("Lauf von heute, 14:20", FruehererPlan.Bezeichnung(laufplan, new DateOnly(2027, 1, 1)));
        Assert.Equal("Lauf von gestern, 14:20", FruehererPlan.Bezeichnung(laufplan, new DateOnly(2027, 1, 2)));
        Assert.Equal("Lauf vom 1.1., 14:20", FruehererPlan.Bezeichnung(laufplan, new DateOnly(2027, 2, 2)));
        Assert.Equal("Weniger Serien", FruehererPlan.Bezeichnung(laufplan with { Name = "Weniger Serien" }, new DateOnly(2027, 1, 1)));
    }

    /// <summary>Was nur den Feinschliff betrifft oder doppelt dasteht, nimmt den Spalten sonst den Platz (Peter, 01.01.2027: „unübersichtlich“).</summary>
    [Fact]
    public void Feinschliff_und_Doppeltes_bleiben_weg()
    {
        (Kostenkriterium, Zielfarbe)[] ziele =
        [
            (Kostenkriterium.DreiTageAbstand, new Zielfarbe(Zielart.Guete, 0)),
            (Kostenkriterium.ZweiSpieleProWoche, new Zielfarbe(Zielart.Feinschliff, 0)),
            (Kostenkriterium.Spielverteilung, new Zielfarbe(Zielart.Feinschliff, 1)),
        ];
        Vergleichsplan erster = Plan(9, 9);
        Assert.Equal(["Pflicht", "Mindestabstand"], Namen([erster], mitFeinschliff: false));
        Assert.Equal(["Pflicht", "Mindestabstand", "Lange Spielpausen"], Namen([erster, Plan(8, 8)], mitFeinschliff: true));
        Assert.Equal(["Pflicht", "Mindestabstand", "2 Spiele pro Woche", "Lange Spielpausen"], Namen([erster, Plan(8, 7)], mitFeinschliff: true));
        Laufvergleich v = Laufvergleich.Bilden([erster], 0, ziele, (null, new Dictionary<Kostenkriterium, int>()), [], mitFeinschliff: false);
        Assert.Equal((true, false), (v.HatFeinschliff, v.Zeilen[0].Bester)); // allein ist keiner der beste
        v = Laufvergleich.Bilden([erster], 0, ziele.Skip(1), (null, new Dictionary<Kostenkriterium, int>()), [], mitFeinschliff: false);
        Assert.Equal((false, 3), (v.HatFeinschliff, v.Spalten.Count)); // gibt es nur ihn, bleibt er zu sehen

        string[] Namen(Vergleichsplan[] plaene, bool mitFeinschliff) =>
            [.. Laufvergleich.Bilden(plaene, 0, ziele, (null, new Dictionary<Kostenkriterium, int>()), [], mitFeinschliff: mitFeinschliff).Spalten.Select(s => s.Name)];

        static Vergleichsplan Plan(int abstand, int woche) => new(
            "Plan",
            string.Empty,
            0,
            new Planmerkmale(0, 0, 0, 0, new Dictionary<Kostenkriterium, int> { [Kostenkriterium.DreiTageAbstand] = abstand, [Kostenkriterium.ZweiSpieleProWoche] = woche, [Kostenkriterium.Spielverteilung] = 300 }),
            new Planpunkte(new Dictionary<Kostenkriterium, double> { [Kostenkriterium.DreiTageAbstand] = 30 * abstand }, 3, []),
            [],
            null);
    }

    private static Planpunkte Punkte(int koppeln, int serien, int pflicht) => new(
        new Dictionary<Kostenkriterium, double>
        {
            [Kostenkriterium.Pflichtspieltage] = 100_000 * pflicht,
            [Kostenkriterium.Auswaertskoppel] = 5000 * koppeln,
            [Kostenkriterium.WechselSerie] = 50 * serien,
        },
        0,
        []);

    private static Planmerkmale Merkmale(int koppeln, int serien, int pflicht, int parallele) => new(0, 0, 0, 0, new Dictionary<Kostenkriterium, int>
    {
        [Kostenkriterium.Auswaertskoppel] = koppeln,
        [Kostenkriterium.WechselSerie] = serien,
        [Kostenkriterium.Pflichtspieltage] = pflicht,
        [Kostenkriterium.ParalleleSpiele] = parallele,
    });
}
