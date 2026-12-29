// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Der Verlauf hinter der Summenkurve der Seite „Ihr Plan“.</summary>
public sealed class ZielverlaufTests
{
    [Fact]
    public void Kurve_sinkt_und_endet_beim_jetzigen_Plan()
    {
        var verlauf = new Zielverlauf();
        IReadOnlyList<Spiel> erster = new List<Spiel>();
        verlauf.Aufnehmen(erster, Merkmale(9), 2, Punkte(100), TimeSpan.Zero);
        verlauf.Aufnehmen(erster, Merkmale(8), 2, Punkte(80), TimeSpan.FromSeconds(2)); // derselbe Plan
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(5), 0, Punkte(60), TimeSpan.FromSeconds(3));
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(4), 0, Punkte(40), TimeSpan.FromSeconds(4));
        Assert.Equal([104, 60, 40], verlauf.Punkte.Select(p => p.Summe));

        // Besser im Rang, aber mehr Punkte: Was darunter lag, fällt weg, sonst zeigte die Kurve einen anderen Plan als die Tabelle.
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(7), 0, Punkte(50), TimeSpan.FromSeconds(6));
        Assert.Equal([104, 60, 50], verlauf.Punkte.Select(p => p.Summe));

        // In der letzten Minute von 60 auf 50; vorher war noch kein Plan der Suche da.
        Assert.Null(verlauf.LetzteMinute(TimeSpan.FromSeconds(30)));
        Assert.Equal(1 / 6.0, verlauf.LetzteMinute(TimeSpan.FromSeconds(64))!.Value, 6);
        Assert.Equal(0, verlauf.LetzteMinute(TimeSpan.FromSeconds(90)));
        Assert.Equal((9, 2), (verlauf.Erster!.Anzahl[Kostenkriterium.ZweiSpieleProWoche], verlauf.ErsterOhneTermin));
    }

    [Fact]
    public void Maus_auf_der_Kurve_nennt_das_Ziel()
    {
        static Summenschicht Schicht(string name, params double[] werte) => new(name, "Güte", new Zielfarbe(Zielart.Guete, 0), werte);
        var bild = new Summenbild([TimeSpan.Zero, TimeSpan.FromSeconds(5)], TimeSpan.FromSeconds(9), [Schicht("unten", 0.6, 0.3), Schicht("dünn", 0.01, 0), Schicht("oben", 0.39, 0.1)], "t", "s", "z");
        Assert.Equal(0, bild.Schichtnummer(0, 0.5, 0.02));
        Assert.Equal(1, bild.Schichtnummer(0, 0.59, 0.02)); // eine dünne Schicht fängt auch daneben
        Assert.Equal(2, bild.Schichtnummer(0, 0.9, 0.02));
        Assert.Equal(2, bild.Schichtnummer(1, 0.6, 0.02)); // die dünne ist hier weg
        Assert.Equal(-1, bild.Schichtnummer(1, 0.7, 0.02));
        Assert.Equal(3, bild.Grenze(1, 0.3) / (bild.Grenze(1, 0.4) - bild.Grenze(1, 0.3)), 6); // 30 zu 10, trotz der gedehnten Skala
        Assert.Equal(["unten", "Güte", "hier: 60 von 100 %", "jetzt: 30 von 40 %"], bild.Hinweis(0, 0).Split(Environment.NewLine));
        Assert.EndsWith("jetzt: 300 von 400 Strafpunkten", (bild with { Punkte = 1000 }).Hinweis(0, 1), StringComparison.Ordinal);
    }

    [Fact]
    public void Der_spaete_Teil_wird_vergroessert()
    {
        var farben = new Dictionary<Kostenkriterium, Zielfarbe> { [Kostenkriterium.ZweiSpieleProWoche] = new(Zielart.Guete, 0) };
        var verlauf = new Zielverlauf();
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(90), 0, Punkte(1_000_000), TimeSpan.Zero);
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(40), 0, Punkte(500_000), TimeSpan.FromSeconds(20));
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(19), 0, Punkte(120_000), TimeSpan.FromSeconds(60));
        Assert.Null(Feinbild.Bilden(verlauf.Punkte, farben, true, TimeSpan.FromSeconds(200))); // seitdem nichts Besseres
        verlauf.Aufnehmen(new List<Spiel>(), Merkmale(13), 0, Punkte(100_000), TimeSpan.FromSeconds(110));
        Assert.Null(Feinbild.Bilden(verlauf.Punkte, farben, true, TimeSpan.FromSeconds(80)));

        Feinbild bild = Feinbild.Bilden(verlauf.Punkte, farben, true, TimeSpan.FromSeconds(160))!;
        Assert.Equal("Seit 1:00 min vergrößert", bild.Titel);
        Assert.Equal([0, 0.5], bild.Punkte.Select(p => p.X));
        Assert.True(bild.Punkte[0].Y > 0.8 && bild.Punkte[1].Y is > 0 and < 0.2);
        Assert.Equal(("19 → 13", true), (Assert.Single(bild.Aenderungen).Text, bild.Aenderungen[0].Besser));
        Assert.StartsWith("nach 1:50 min: etwa 100.000", bild.Punkte[1].Hinweis, StringComparison.Ordinal);
        Assert.Contains("100.000", bild.Hoehen.Select(m => m.Text));
        Assert.InRange(bild.Hoehen.Count, 3, 7);
        Assert.Contains("10 %", Feinbild.Bilden(verlauf.Punkte, farben, false, TimeSpan.FromSeconds(160))!.Hoehen.Select(m => m.Text));

        // Mit genug Verbesserungen dicht am jetzigen Plan beginnt sie erst nach dem großen Sprung.
        foreach (int i in Enumerable.Range(1, 5))
        {
            verlauf.Aufnehmen(new List<Spiel>(), Merkmale(13), 0, Punkte(80_000 - (100 * i)), TimeSpan.FromSeconds(120 + i));
        }

        Assert.Equal("Seit 2:01 min vergrößert", Feinbild.Bilden(verlauf.Punkte, farben, true, TimeSpan.FromSeconds(280))!.Titel);
    }

    private static Planpunkte Punkte(double p) => new(new Dictionary<Kostenkriterium, double> { [Kostenkriterium.ZweiSpieleProWoche] = p }, 0, []);

    private static Planmerkmale Merkmale(int zweiSpiele) =>
        new(0, 0, 0, 0, new Dictionary<Kostenkriterium, int> { [Kostenkriterium.ZweiSpieleProWoche] = zweiSpiele });
}
