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
    public void Unterschiede_stehen_zum_gezeigten_Plan_und_Gleiches_steht_darunter()
    {
        var laufplan = new Laufplan("a.xml", string.Empty, new DateTime(2027, 1, 1, 14, 20, 0, DateTimeKind.Local), TimeSpan.FromSeconds(310), false, []);
        Laufvergleich v = Laufvergleich.Bilden(
            [("Dieser Lauf", "rechnet noch", Merkmale(8, 22, 2, 0), null), ("Lauf", "5:10 min", Merkmale(9, 20, 2, 0), laufplan)],
            1,
            [
                (Kostenkriterium.Auswaertskoppel, new Zielfarbe(Zielart.Wunsch, 0)),
                (Kostenkriterium.WechselSerie, new Zielfarbe(Zielart.Guete, 0)),
                (Kostenkriterium.Pflichtspieltage, new Zielfarbe(Zielart.Pflicht, 0)),
                (Kostenkriterium.ParalleleSpiele, new Zielfarbe(Zielart.Wunsch, 1)),
            ]);
        Assert.Equal(["Auswärtskoppel", "Lange Heim-/Auswärtsserien"], v.Spalten.Select(s => s.Name));
        Assert.Equal("Auswärts-" + Environment.NewLine + "koppel", v.Spalten[0].Kopf);
        Assert.Equal("Pflichtspieltage 2", v.Gleich);
        Assert.Equal([new("8", "−1", true, true), new("22", "+2", false, false)], v.Zeilen[0].Zellen);
        Assert.Equal([new("9", string.Empty, false, false), new("20", string.Empty, false, true)], v.Zeilen[1].Zellen);
        Assert.Equal((false, true, false, true), (v.Zeilen[0].Gezeigt, v.Zeilen[1].Gezeigt, v.Zeilen[0].IstFrueher, v.Zeilen[1].IstFrueher));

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
