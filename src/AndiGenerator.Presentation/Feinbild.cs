// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Der späte Teil der Summenkurve, vergrößert (Peter, 29.12.2026: Die Entwicklung nach etwa zwei Minuten war „sehr unübersichtlich“): Gegen
/// den zufälligen Anfang ist alles Spätere ein flacher Strich. Die Achse beginnt hier nicht bei null, deshalb eine Linie ohne Fläche, und
/// darunter steht in Zahlen, was sich seitdem geändert hat.
/// </summary>
/// <param name="Titel">Ab wann die Vergrößerung gilt.</param>
/// <param name="Punkte">Die Verbesserungen; die erste ist der Beginn, die letzte der jetzige Plan.</param>
/// <param name="Hoehen">Die Marken links.</param>
/// <param name="Zeiten">Die Marken unten.</param>
/// <param name="Aenderungen">Was sich seitdem geändert hat, das Gewichtigste zuerst.</param>
public sealed record Feinbild(string Titel, IReadOnlyList<Feinpunkt> Punkte, IReadOnlyList<Achsenmarke> Hoehen, IReadOnlyList<Achsenmarke> Zeiten, IReadOnlyList<Feinaenderung> Aenderungen)
{
    /// <summary>Die Vergrößerung beginnt beim ersten Plan, der höchstens so viel mehr wiegt als der jetzige: Davor sieht man alles in der ganzen Kurve.</summary>
    private const double Hoechstens = 1.5;

    /// <summary>Gibt es schon genug Verbesserungen näher am jetzigen Plan, beginnt sie erst dort; sonst drückte ein großer Sprung am Anfang auch sie flach.</summary>
    private const double Enger = 1.25;

    /// <summary>So viele Pläne müssen dafür im engeren Teil liegen.</summary>
    private const int Genug = 5;

    /// <summary>So viele Änderungen passen unter die Kurve.</summary>
    private const int Gezeigt = 8;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private static readonly TimeSpan Mindestdauer = TimeSpan.FromSeconds(30);

    /// <summary>Bildet die Vergrößerung.</summary>
    /// <param name="staende">Die Stände der Summenkurve; der erste ist der zufällige Plan.</param>
    /// <param name="farben">Die Farbe je Ziel.</param>
    /// <param name="inPunkten">Ob Strafpunkte gezeigt werden, sonst Prozent vom Anfang.</param>
    /// <param name="ende">Die Rechenzeit jetzt.</param>
    /// <returns>Das Bild, oder <c>null</c>, solange es nichts zu vergrößern gibt.</returns>
    public static Feinbild? Bilden(IReadOnlyList<Summenpunkt> staende, IReadOnlyDictionary<Kostenkriterium, Zielfarbe> farben, bool inPunkten, TimeSpan ende)
    {
        ArgumentNullException.ThrowIfNull(staende);
        ArgumentNullException.ThrowIfNull(farben);
        if (staende.Count < 3 || staende[^1].Summe <= 0)
        {
            return null;
        }

        Summenpunkt[] Ab(double grenze) => [.. staende.Skip(1).SkipWhile(p => p.Summe > grenze * staende[^1].Summe)];
        Summenpunkt[] teil = Ab(Enger);
        if (teil.Length < Genug || (ende - teil[0].Zeit).TotalSeconds < ende.TotalSeconds / 3)
        {
            teil = Ab(Hoechstens);
        }

        TimeSpan beginn = teil[0].Zeit;
        double dauer = (ende - beginn).TotalSeconds;
        if (teil.Length < 2 || dauer < Mindestdauer.TotalSeconds)
        {
            return null;
        }

        double faktor = inPunkten ? 1 : 100 / staende[0].Summe;
        double oben = teil[0].Summe * faktor;
        double unten = teil[^1].Summe * faktor;
        double rand = 0.08 * (oben - unten);
        (double von, double bis) = (Math.Max(0, unten - (2 * rand)), oben + rand);
        double schritt = Schritt(bis - von);
        string Wert(double w) => inPunkten ? w.ToString("N0", Deutsch) : w.ToString("0.##", Deutsch) + " %";

        var punkte = new List<Feinpunkt>();
        for (int i = 0; i < teil.Length; i++)
        {
            List<string> zeilen = [$"nach {Uhr(teil[i].Zeit)}: {(inPunkten ? "etwa " : string.Empty)}{Wert(teil[i].Summe * faktor)}"];
            if (i > 0)
            {
                zeilen.AddRange(Aendern(teil[i - 1], teil[i], farben).Select(a => $"{a.Name} {a.Text}"));
            }

            punkte.Add(new Feinpunkt(Math.Clamp((teil[i].Zeit - beginn).TotalSeconds / dauer, 0, 1), ((teil[i].Summe * faktor) - von) / (bis - von), string.Join(Environment.NewLine, zeilen)));
        }

        int erste = (int)Math.Ceiling(von / schritt);
        int letzte = (int)Math.Floor(bis / schritt);
        return new Feinbild(
            $"Seit {Uhr(beginn)} vergrößert",
            punkte,
            [.. Enumerable.Range(erste, Math.Max(0, letzte - erste + 1)).Select(n => new Achsenmarke(((n * schritt) - von) / (bis - von), Wert(n * schritt)))],
            Zeitmarken(beginn, ende),
            [.. Aendern(teil[0], teil[^1], farben).Take(Gezeigt)]);
    }

    private static IEnumerable<Feinaenderung> Aendern(Summenpunkt vorher, Summenpunkt jetzt, IReadOnlyDictionary<Kostenkriterium, Zielfarbe> farben) =>
        from f in farben
        let a = vorher.Anzahl.GetValueOrDefault(f.Key)
        let b = jetzt.Anzahl.GetValueOrDefault(f.Key)
        where a != b
        orderby Math.Abs(jetzt.Punkte.JeKriterium.GetValueOrDefault(f.Key) - vorher.Punkte.JeKriterium.GetValueOrDefault(f.Key)) descending
        select new Feinaenderung(Planqualitaet.Name(f.Key), f.Value, string.Create(Deutsch, $"{a:N0} → {b:N0}"), b < a);

    /// <summary>Marken zu vollen Minuten (bei kurzer Dauer halben), höchstens etwa sechs; dicht am Rand keine, dort stehen Beginn und Ende.</summary>
    private static List<Achsenmarke> Zeitmarken(TimeSpan beginn, TimeSpan ende)
    {
        double dauer = (ende - beginn).TotalSeconds;
        double schritt = new double[] { 10, 30, 60, 120, 300, 600, 1800, 3600 }.FirstOrDefault(s => dauer / s <= 6, 7200);
        var marken = new List<Achsenmarke> { new(0, Uhr(beginn)) };
        for (double t = Math.Ceiling(beginn.TotalSeconds / schritt) * schritt; t < ende.TotalSeconds; t += schritt)
        {
            double stelle = (t - beginn.TotalSeconds) / dauer;
            if (stelle is > 0.1 and < 0.88)
            {
                marken.Add(new Achsenmarke(stelle, Uhr(TimeSpan.FromSeconds(t))));
            }
        }

        marken.Add(new Achsenmarke(1, "jetzt " + Uhr(ende)));
        return marken;
    }

    /// <summary>Ein runder Abstand (1, 2 oder 5 mal eine Zehnerpotenz) für drei bis sechs Marken.</summary>
    private static double Schritt(double spanne)
    {
        double zehner = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(1e-6, spanne))));
        double rest = spanne / zehner;
        return zehner * (rest < 2 ? 0.5 : 1) * (rest >= 5 ? 2 : 1);
    }

    private static string Uhr(TimeSpan zeit) => string.Create(Deutsch, $"{(int)zeit.TotalMinutes}:{zeit.Seconds:00} min");
}
