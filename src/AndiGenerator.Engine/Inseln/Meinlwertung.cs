// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Die Wertung des Meinl-Generators im HTTV (Peter, 25.12.2026: „die selbe Bewertung wie Meinl“) für das Verfahren „zusammen/im Wechsel
/// mit“, ermittelt aus sechs bewerteten Plänen. Gesucht wird mit ganzen Zahlen, gemessen an einem Tag zu langer Pause (124 Punkte).
/// </summary>
public static class Meinlwertung
{
    /// <summary>
    /// So viele Tage liegen Hin- und Rückspiel mindestens auseinander: neun Zehntel der Zeit vom ersten Heimtermin bis zum Beginn der
    /// Rückrunde. Angenähert an acht bewertete Pläne: Von 90 Tagen zählen 78 noch und 83 nicht mehr, von 96 Tagen 85 noch und 90 nicht mehr.
    /// </summary>
    /// <param name="tageVorrunde">Die Tage vom ersten Heimtermin bis zum Beginn der Rückrunde.</param>
    /// <returns>Die Tage; ein kleinerer Abstand ist ein Verstoß.</returns>
    public static int TageHinRueck(int tageVorrunde) => (int)Math.Ceiling(Math.Max(0, tageVorrunde) * 0.9);

    /// <summary>Der Preis eines Verstoßes, gemessen an einem Tag zu langer Pause.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Der Preis; 0, wenn Meinl es im HTTV nicht zählt.</returns>
    public static int Preis(Kostenkriterium k) => k switch
    {
        Kostenkriterium.Spielverteilung => 1,

        // Je Paarung 8; gezählt wird sie bei beiden Mannschaften.
        Kostenkriterium.AbstandHeimAuswaerts or Kostenkriterium.WechselFenster => 4,
        Kostenkriterium.LetzterSpieltagLaenge => 10,
        Kostenkriterium.Ausweichtermine => 30,
        Kostenkriterium.DreiTageAbstand => 100,
        Kostenkriterium.UngleichHeimAuswaerts or Kostenkriterium.GleicheHeimtermine or Kostenkriterium.Hallenbelegung or Kostenkriterium.Pflichtspieltage
            or Kostenkriterium.Sperrtermine or Kostenkriterium.SperrtermineViele => 280,
        Kostenkriterium.WechselSerie => 980,
        _ => 0,
    };

    /// <summary>
    /// Die Strafpunkte eines Plans wie beim eigenen Rechnen des Meinl-Generators (mit Ausweichterminen, die er beim Bewerten eines
    /// vorhandenen Plans nicht zählt).
    /// </summary>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <returns>Die Punkte ohne und mit dem Zuschlag für Gerechtigkeit und dieser Zuschlag.</returns>
    public static (int Punkte, int Gerechtigkeit) Strafpunkte(Planbewertung bewertung)
    {
        ArgumentNullException.ThrowIfNull(bewertung);
        double[] anzahl = Stufeneinteilung.Anzahlen(bewertung).Anzahl;
        double summe = Enum.GetValues<Kostenkriterium>().Sum(k => anzahl[(int)k] * Punkte(k));
        double[] lasten = [.. Enumerable.Range(0, bewertung.Mannschaften.Count).Select(t => Gerechtigkeit.Verstoesse(bewertung, t).Sum(v => v.Value * Punkte(v.Key)))];
        double mittel = lasten.Length == 0 ? 0 : lasten.Average();
        int zuschlag = lasten.Length == 0 ? 0 : (int)Math.Round(Math.Sqrt(lasten.Average(l => (l - mittel) * (l - mittel))) / 2);
        return ((int)Math.Round(summe) + zuschlag, zuschlag);
    }

    /// <summary>Der Preis eines Verstoßes in Meinls Punkten.</summary>
    private static double Punkte(Kostenkriterium k) => k switch
    {
        Kostenkriterium.Spielverteilung => 124,
        Kostenkriterium.AbstandHeimAuswaerts or Kostenkriterium.WechselFenster => 494,
        Kostenkriterium.LetzterSpieltagLaenge => 1235,
        Kostenkriterium.Ausweichtermine => 3704,
        Kostenkriterium.GleicheHeimtermine => 34783,
        _ => Preis(k) * 123.5,
    };
}
