// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Die Kurve mit Plan und bewiesener Grenze auf der Seite „Ihr Plan“ (Peter, 01.01.2027).</summary>
public sealed class KurvenbildTests
{
    private const Kostenkriterium Koppel = Kostenkriterium.Auswaertskoppel;
    private const Kostenkriterium Serie = Kostenkriterium.WechselSerie;
    private const Kostenkriterium Eng = Kostenkriterium.ZweiSpieleProWoche;
    private const int Voran = Stufeneinteilung.Vorangewicht;

    private static readonly Dictionary<Kostenkriterium, int> Gewichte = new() { [Koppel] = Voran, [Serie] = 50, [Eng] = 30 };

    private static readonly Dictionary<Kostenkriterium, int> Nichts = [];

    [Fact]
    public void Erst_die_Koppeln_dann_teilen_sich_die_uebrigen_die_Grenze()
    {
        // Der Plan: 8 Koppeln, 20 Serien, 6 enge Spiele = 1180 nach den Koppeln.
        Dictionary<Kostenkriterium, int> plan = Anzahl(8, 20, 6);
        IReadOnlyDictionary<Kostenkriterium, double> g = Zielgrenzen.Verteilen([new Gruppengrenze(Gewichte, (6 * Voran) + 900)], Nichts, plan);
        Assert.Equal((6.0, 0.0, 0.0), (g[Koppel], g[Serie], g[Eng])); // 900 Punkte sind noch keine siebte Koppel
        g = Zielgrenzen.Verteilen([new Gruppengrenze(Gewichte, (8 * Voran) + 590)], Nichts, plan);
        Assert.Equal((8.0, 10.0, 3.0), (g[Koppel], g[Serie], g[Eng])); // die Hälfte von 1180
        g = Zielgrenzen.Verteilen([], new Dictionary<Kostenkriterium, int> { [Serie] = 20, [Eng] = 4, [Kostenkriterium.ParalleleSpiele] = 3 }, plan);
        Assert.Equal((20.0, 4.0, 0.0), (g[Serie], g[Eng], g[Kostenkriterium.ParalleleSpiele])); // bewiesen mit einem besseren Plan

        // Die Grenze der Koppeln gilt für sie allein, die der Serien nur zusammen mit den engen Spielen.
        Gruppengrenze[] grenzen = [new Gruppengrenze(Gewichte, 9 * Voran)];
        Assert.Empty(Zielgrenzen.Partner(grenzen, Koppel, plan));
        Assert.Equal([Eng], Zielgrenzen.Partner(grenzen, Serie, plan));
        Assert.Empty(Zielgrenzen.Partner(grenzen, Serie, Anzahl(8, 20, 0)));
    }

    [Fact]
    public void Plan_sinkt_Grenze_steigt_und_Bewiesenes_faellt_weg()
    {
        Kurvenbild bild = Bild();
        Assert.Equal([0, 10, 20, 30, 40], bild.Staende.Select(s => s.Zeit.TotalSeconds));
        Assert.Equal([31_400, 31_400, 22_600, 22_600, 22_600], bild.Staende.Select(s => s.Plan));
        Assert.Equal([0, 15_000, 15_000, 21_300, 22_600], bild.Staende.Select(s => Math.Round(s.Grenze)));
        Assert.Equal("Letzte Verbesserung vor 30 s: Auswärtskoppeln −2, Lange Serien −30, 2 Spiele pro Woche −2", bild.Zuletzt);
        Assert.Equal(("Dieser Lauf: 22.600", "Bewiesene Grenze: 22.600"), (bild.Plantext, bild.Grenztext));
    }

    [Fact]
    public void Der_Ausschnitt_folgt_dem_Ende()
    {
        Kurvenbild bild = Bild() with { Ende = TimeSpan.FromSeconds(35) };
        bild = bild with { Staende = [.. bild.Staende.Take(4)] };
        Kurvenausschnitt a = bild.Ausschnitt();
        Assert.Equal(14, a.Von.TotalSeconds, 6); // mindestens 60 % der Rechenzeit sind zu sehen (Peter, 01.01.2027: mehr von der Kurve)
        Assert.InRange(a.Hoehe(22_600), 0.4, 0.6); // über dem Plan bleibt Platz für die früheren
        Assert.InRange(a.Hoehe(21_300), 0.05, 0.3);

        // Ist die Lücke zu, wird nicht beliebig vergrößert.
        bild = Bild();
        a = bild.Ausschnitt();
        Assert.InRange(a.Oben - a.Unten, 20, 50);
    }

    [Fact]
    public void Die_Maus_sagt_was_eine_Linie_bedeutet()
    {
        Kurvenbild bild = Bild();
        bild = bild with { Staende = [.. bild.Staende.Take(4)] };
        Kurvenausschnitt a = bild.Ausschnitt();
        Assert.Equal(["Nach 0:20 min: 22.600 Strafpunkte", "Auswärtskoppeln −2, Lange Serien −30, 2 Spiele pro Woche −2"], Zeilen(2, a.Hoehe(22_600)));
        Assert.Equal(["Hier kann noch ein besserer Plan liegen:", "höchstens 1.300 Strafpunkte weniger"], Zeilen(3, a.Hoehe(22_000)));
        Assert.Equal(["Weniger als 21.300 Strafpunkte geht bewiesen nicht,", "ohne dass ein wichtigeres Ziel schlechter wird."], Zeilen(3, a.Hoehe(21_000)));
        Assert.Empty(bild.Hinweis(3, a.Hoehe(23_500), a, 0.01));

        string[] Zeilen(int stand, double hoehe) => bild.Hinweis(stand, hoehe, a, 0.01).Split(Environment.NewLine);
    }

    /// <summary>Nach 10 s sind 6 Koppeln bewiesen, nach 20 s kommt ein besserer Plan, nach 30 s die Hälfte vom Rest, nach 40 s alles.</summary>
    private static Kurvenbild Bild()
    {
        var verlauf = new Zielverlauf();
        Aufnehmen(Anzahl(10, 50, 4), 0);
        verlauf.GrenzenAufnehmen([new Gruppengrenze(Gewichte, 6 * Voran)], Nichts, TimeSpan.FromSeconds(10));
        Aufnehmen(Anzahl(8, 20, 2), 20);
        verlauf.GrenzenAufnehmen([new Gruppengrenze(Gewichte, (8 * Voran) + 530)], Nichts, TimeSpan.FromSeconds(30));
        verlauf.GrenzenAufnehmen([new Gruppengrenze(Gewichte, (8 * Voran) + 1060)], Anzahl(8, 20, 2), TimeSpan.FromSeconds(40));
        return Kurvenbau.Bilden(verlauf, [Koppel, Serie, Eng], TimeSpan.FromSeconds(50));

        void Aufnehmen(Dictionary<Kostenkriterium, int> anzahl, int sekunden) => verlauf.Aufnehmen(
            new List<Spiel>(),
            new Planmerkmale(0, 0, 0, 0, anzahl),
            0,
            new Planpunkte(new Dictionary<Kostenkriterium, double> { [Koppel] = 2500 * anzahl[Koppel], [Serie] = 120 * anzahl[Serie], [Eng] = 100 * anzahl[Eng] }, 0, []),
            TimeSpan.FromSeconds(sekunden));
    }

    private static Dictionary<Kostenkriterium, int> Anzahl(int koppeln, int serien, int enge) => new() { [Koppel] = koppeln, [Serie] = serien, [Eng] = enge };
}
