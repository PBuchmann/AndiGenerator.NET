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
        Assert.All(bild.Staende, s => Assert.Equal(s.Plan - s.Grenze, s.Luecke.Sum(), 6));

        // Bei 20 s sind von 8 Koppeln 6 bewiesen, bei 30 s alle; am Ende bleibt keine Lücke.
        Assert.Equal([5000, 2400, 200], bild.Staende[2].Luecke.Skip(1).Take(3).Select(l => Math.Round(l)));
        Assert.Equal([0, 1200, 100], bild.Staende[3].Luecke.Skip(1).Take(3).Select(l => Math.Round(l)));
        Assert.False(bild.HatOffene);
        Assert.Equal("Auswärtskoppel, Lange Heim-/Auswärtsserien, 2 Spiele pro Woche", bild.AmZiel);
        Assert.Equal("Letzte Verbesserung vor 30 s: Auswärtskoppel −2, Lange Heim-/Auswärtsserien −30, 2 Spiele pro Woche −2", bild.Zuletzt);
    }

    [Fact]
    public void Der_Ausschnitt_folgt_dem_Ende()
    {
        Kurvenbild bild = Bild() with { Ende = TimeSpan.FromSeconds(35) };
        bild = bild with { Staende = [.. bild.Staende.Take(4)] };
        Kurvenausschnitt ganz = bild.Ausschnitt(ganz: true, 1);
        Assert.Equal((TimeSpan.Zero, 1.0), (ganz.Von, ganz.Hoehe(31_400)));
        Assert.InRange(ganz.Hoehe(22_600) - ganz.Hoehe(21_300), 0.1, 0.6); // auch ganz rechts bleibt die Lücke sichtbar
        Kurvenausschnitt nah = bild.Ausschnitt(ganz: false, 1);
        Assert.Equal(14, nah.Von.TotalSeconds, 6); // mindestens 60 % der Rechenzeit sind zu sehen (Peter, 01.01.2027: mehr von der Kurve)
        Assert.InRange(nah.Hoehe(22_600), 0.4, 0.6); // über dem Plan bleibt Platz für die früheren
        Assert.InRange(nah.Hoehe(21_300), 0.05, 0.3);
        Assert.InRange(bild.Ausschnitt(ganz: false, 4).Hoehe(22_600), 0.55, 0.7);
        Assert.True(bild.Ausschnitt(ganz: false, 4).Hoehe(21_300) < 0); // so nah ist die Grenze nicht mehr zu sehen
    }

    [Fact]
    public void Maus_auf_der_Kurve_nennt_das_Ziel()
    {
        Kurvenbild bild = Bild();
        bild = bild with { Staende = [.. bild.Staende.Take(4)], Schichten = [.. bild.Schichten.Select(s => s.Name == "Lange Heim-/Auswärtsserien" ? s with { Grenze = 10 } : s)] };
        Kurvenausschnitt a = bild.Ausschnitt(ganz: false, 1);
        double Mitte(int stand) => (a.Hoehe(bild.Staende[stand].Plan) + a.Hoehe(bild.Staende[stand].Grenze)) / 2;
        (string text, int schicht) = bild.Hinweis(3, Mitte(3), a, 0.01);
        Assert.Equal(["Lange Heim-/Auswärtsserien", "Güte", "jetzt: 20, höchstens etwa 10 weniger"], text.Split(Environment.NewLine));
        Assert.Equal(2, schicht);
        Assert.StartsWith("So gut ist kein Plan", bild.Hinweis(3, 0.01, a, 0.01).Text, StringComparison.Ordinal);
        Assert.Empty(bild.Hinweis(3, 0.99, a, 0.01).Text);
        Assert.StartsWith("Besserer Plan nach 0:20 min", bild.Hinweis(2, a.Hoehe(22_600), a, 0.01).Text, StringComparison.Ordinal);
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
        return Kurvenbau.Bilden(
            verlauf,
            [(Koppel, "Wünsche", new Zielfarbe(Zielart.Wunsch, 0)), (Serie, "Güte", new Zielfarbe(Zielart.Guete, 0)), (Eng, "Güte", new Zielfarbe(Zielart.Guete, 1))],
            ("Gültige Termine", "Pflicht", new Zielfarbe(Zielart.Pflicht, 0)),
            ("Verteilung", new Zielfarbe(Zielart.Verteilung, 0)),
            TimeSpan.FromSeconds(50));

        void Aufnehmen(Dictionary<Kostenkriterium, int> anzahl, int sekunden) => verlauf.Aufnehmen(
            new List<Spiel>(),
            new Planmerkmale(0, 0, 0, 0, anzahl),
            0,
            new Planpunkte(new Dictionary<Kostenkriterium, double> { [Koppel] = 2500 * anzahl[Koppel], [Serie] = 120 * anzahl[Serie], [Eng] = 100 * anzahl[Eng] }, 0, []),
            TimeSpan.FromSeconds(sekunden));
    }

    private static Dictionary<Kostenkriterium, int> Anzahl(int koppeln, int serien, int enge) => new() { [Koppel] = koppeln, [Serie] = serien, [Eng] = enge };
}
