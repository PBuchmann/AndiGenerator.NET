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
        Vergleichsplan jetzt = new("Dieser Lauf", "rechnet noch", 1, Merkmale(8, 22, 2, 0), [.. pflicht, Kostenkriterium.Auswaertskoppel], null) { Rechnet = true };
        Vergleichsplan frueher = new("Lauf", "5:10 min", 0, Merkmale(9, 20, 2, 0), pflicht, laufplan);
        Laufvergleich v = Laufvergleich.Bilden([jetzt, frueher], 1, ziele, (2, grenzen), [Kostenkriterium.WechselSerie]);

        // Die Pflicht ist eine Summe, mit den Spielen ohne gültigen Termin; was kein Plan verfehlt, fehlt.
        Assert.Equal(["Pflicht", "Auswärtskoppel", "Lange Heim-/Auswärtsserien"], v.Spalten.Select(s => s.Name));
        Assert.Equal(["Pflicht", "Auswärts-" + Environment.NewLine + "koppeln", "Lange Serien"], v.Spalten.Select(s => s.Kopf));
        Assert.Equal([false, false, true], v.Spalten.Select(s => s.Gewaehlt));
        Assert.Equal([new("3", 1, false, true), new("8", -1, true, true), new("22", 2, false, false)], v.Zeilen[0].Zellen);
        Assert.Equal([new("2", 0, true, true), new("9", 0, false, false), new("20", 0, true, false)], v.Zeilen[1].Zellen);
        Assert.Equal((false, true, true, false), (v.Zeilen[0].Gezeigt, v.Zeilen[1].Gezeigt, v.Zeilen[0].Rechnet, v.Zeilen[1].Rechnet));
        Assert.Equal(["2", "7", "20"], v.Grenzen.Select(g => g.Zahl)); // nie mehr, als ein Plan der Liste hat

        // Zu viele Pläne: Die ältesten ohne Namen fehlen, bis man sie sehen will; der gezeigte und die mit Namen nie.
        Vergleichsplan Plan(int i, string name) => frueher with { Lauf = laufplan with { Pfad = i + ".xml", Name = name } };
        v = Laufvergleich.Bilden([jetzt, Plan(1, string.Empty), Plan(2, string.Empty), Plan(3, "Meiner"), Plan(4, string.Empty)], 4, ziele, (null, grenzen), [], 4);
        Assert.Equal([null, "1.xml", "3.xml", "4.xml"], v.Zeilen.Select(z => z.Lauf?.Pfad));
        Assert.Equal((1, "1 weiteren Plan zeigen", "–"), (v.Weitere, v.Weiteretext, v.Grenzen[0].Zahl));

        Assert.Equal("Lauf von heute, 14:20", FruehererPlan.Bezeichnung(laufplan, new DateOnly(2027, 1, 1)));
        Assert.Equal("Lauf von gestern, 14:20", FruehererPlan.Bezeichnung(laufplan, new DateOnly(2027, 1, 2)));
        Assert.Equal("Lauf vom 1.1., 14:20", FruehererPlan.Bezeichnung(laufplan, new DateOnly(2027, 2, 2)));
        Assert.Equal("Weniger Serien", FruehererPlan.Bezeichnung(laufplan with { Name = "Weniger Serien" }, new DateOnly(2027, 1, 1)));
    }

    private static Planmerkmale Merkmale(int koppeln, int serien, int pflicht, int parallele) => new(0, 0, 0, 0, new Dictionary<Kostenkriterium, int>
    {
        [Kostenkriterium.Auswaertskoppel] = koppeln,
        [Kostenkriterium.WechselSerie] = serien,
        [Kostenkriterium.Pflichtspieltage] = pflicht,
        [Kostenkriterium.ParalleleSpiele] = parallele,
    });
}
