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

    private static Planpunkte Punkte(double p) => new(new Dictionary<Kostenkriterium, double> { [Kostenkriterium.ZweiSpieleProWoche] = p }, 0, []);

    private static Planmerkmale Merkmale(int zweiSpiele) =>
        new(0, 0, 0, 0, new Dictionary<Kostenkriterium, int> { [Kostenkriterium.ZweiSpieleProWoche] = zweiSpiele });
}
