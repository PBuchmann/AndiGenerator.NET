// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Die Wertung des Meinl-Generators im HTTV (Peter, 25.12.2026: „die selbe Bewertung wie Meinl“) für das Verfahren „zusammen/im Wechsel
/// mit“, ermittelt aus zwölf bewerteten Plänen. Gesucht wird mit ganzen Zahlen, gemessen an einem Tag zu langer Pause (124 Punkte).
/// Im BaTTV gelten dieselben Preise (elf Pläne der 4. Kreisklasse vom 27.12.2026, auf höchstens 30 Punkte genau), nur mit 21 statt 14 Tagen
/// Höchstpause und 5 Tagen Mindestabstand statt eines Wochenendes dazwischen.
/// </summary>
public static class Meinlwertung
{
    /// <summary>So viele Tage darf eine Pause bei den meisten Verbänden dauern.</summary>
    public const int StandardHoechstpause = 14;

    /// <summary>
    /// So viele Tage liegen Hin- und Rückspiel mindestens auseinander: eine Woche weniger als vom ersten Heimtermin bis zum Beginn der
    /// Rückrunde. Belegt an zwölf Plänen aus drei Klassen: Von 90 Tagen zählen 78 noch und 83 nicht mehr, von 96 Tagen 85 und 90, von
    /// 101 Tagen 93 und 94.
    /// </summary>
    /// <param name="tageVorrunde">Die Tage vom ersten Heimtermin bis zum Beginn der Rückrunde.</param>
    /// <returns>Die Tage; ein kleinerer Abstand ist ein Verstoß.</returns>
    public static int TageHinRueck(int tageVorrunde) => Math.Max(0, tageVorrunde - 7);

    /// <summary>
    /// Was zwei zu enge Spiele kosten, in letzten Spieltagen (1.235 Punkte): mit einem Wochenende dazwischen (HTTV) bei 2 Tagen 10, bei
    /// 5 Tagen 7; mit einem Mindestabstand von 5 Tagen (BaTTV) bei 2 Tagen 3, bei 4 Tagen 1.
    /// </summary>
    /// <param name="tage">Die Tage zwischen den Spielen.</param>
    /// <param name="mindestabstand">Der Mindestabstand in Tagen.</param>
    /// <param name="wochenendeDazwischen">Ob statt dessen ein Wochenende dazwischen liegen muss.</param>
    /// <returns>Der Preis.</returns>
    public static int DichterAbstand(int tage, int mindestabstand, bool wochenendeDazwischen) => Math.Max(0, (wochenendeDazwischen ? 12 : mindestabstand) - tage);

    /// <summary>Der Preis eines Verstoßes, gemessen an einem Tag zu langer Pause.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="meinl">Welche Regel für enge Spiele gilt; ohne Angabe die des HTTV.</param>
    /// <returns>Der Preis; 0, wenn Meinl es im HTTV nicht zählt.</returns>
    public static int Preis(Kostenkriterium k, Meinlwerte meinl = Meinlwerte.JeWoche) => k switch
    {
        Kostenkriterium.Spielverteilung => 1,

        // Je Paarung 8; gezählt wird sie bei beiden Mannschaften.
        Kostenkriterium.AbstandHeimAuswaerts or Kostenkriterium.WechselFenster => 4,
        Kostenkriterium.LetzterSpieltagLaenge => 10,
        Kostenkriterium.Ausweichtermine => 30,

        // Bei einem Mindestabstand zählt nicht jedes Spiel gleich, sondern jeder fehlende Tag (EngeSpiele). Mit 100 je Spiel blieb die Suche
        // in schlechteren Plänen stehen (27.12.2026, 4. Kreisklasse, je drei Läufe: 179.200 bis 185.600 Punkte statt 174.300 bis 176.700).
        Kostenkriterium.DreiTageAbstand => meinl == Meinlwerte.Mindestabstand ? 10 : 100,
        Kostenkriterium.UngleichHeimAuswaerts or Kostenkriterium.GleicheHeimtermine or Kostenkriterium.Hallenbelegung
            or Kostenkriterium.Sperrtermine or Kostenkriterium.SperrtermineViele => 280,

        // Meinl zeigt sie nur an; hier zählen sie, wenn der Staffelleiter sie beachten will (Peter, 27.12.2026): so viel wie eine Paarung
        // mit zu nahem Hin- und Rückspiel.
        Kostenkriterium.ParalleleSpiele => 8,

        // 69.566 Punkte je fehlendem Pflichtspiel (BaTTV, elf Pläne).
        Kostenkriterium.Pflichtspieltage => 563,
        Kostenkriterium.WechselSerie => 996,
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
        double[] dicht = [.. Enumerable.Range(0, bewertung.Mannschaften.Count).Select(t => 1235.0 * (bewertung.Zusatz?.DichteTage?[t] ?? 0))];
        double summe = Enum.GetValues<Kostenkriterium>().Sum(k => anzahl[(int)k] * Punkte(k)) + dicht.Sum();
        double[] lasten = [.. Enumerable.Range(0, bewertung.Mannschaften.Count).Select(t => Gerechtigkeit.Verstoesse(bewertung, t).Sum(v => v.Value * Punkte(v.Key)) + dicht[t])];
        double mittel = lasten.Length == 0 ? 0 : lasten.Average();
        int zuschlag = lasten.Length == 0 ? 0 : (int)Math.Round(Math.Sqrt(lasten.Average(l => (l - mittel) * (l - mittel))) / 2);
        return ((int)Math.Round(summe) + zuschlag, zuschlag);
    }

    /// <summary>
    /// Was in der Summe des Feinschliffs für zu enge Spiele zählt: bei einem Mindestabstand die fehlenden Tage, damit die Suche genau wie
    /// Meinl rechnet (Peter, 27.12.2026: Seine Punkte wurden im Lauf manchmal wieder schlechter), sonst die Zahl der Spiele.
    /// </summary>
    /// <param name="stufe">Die Stufe des Kriteriums.</param>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="meinl">Welche Regel gilt.</param>
    /// <param name="anzahl">Seine Verstöße.</param>
    /// <param name="fehlendeTage">Die fehlenden Tage (<see cref="DichterAbstand"/>), oder <c>null</c>, wenn sie nicht ermittelt sind.</param>
    /// <returns>Die Zahl, die mit dem Preis multipliziert wird.</returns>
    internal static double EngeSpiele(Stufe stufe, Kostenkriterium k, Meinlwerte meinl, double anzahl, int? fehlendeTage) =>
        k == Kostenkriterium.DreiTageAbstand && meinl == Meinlwerte.Mindestabstand && stufe == Stufe.C ? fehlendeTage ?? anzahl : anzahl;

    /// <summary>Der Preis eines Verstoßes in Meinls Punkten.</summary>
    private static double Punkte(Kostenkriterium k) => k switch
    {
        Kostenkriterium.Spielverteilung => 124,
        Kostenkriterium.AbstandHeimAuswaerts or Kostenkriterium.WechselFenster => 494,
        Kostenkriterium.LetzterSpieltagLaenge => 1235,
        Kostenkriterium.Ausweichtermine => 3704,
        Kostenkriterium.GleicheHeimtermine => 34783,

        // Je enger, desto teurer (Zusatzverstoesse.DichteTage).
        Kostenkriterium.DreiTageAbstand => 0,
        Kostenkriterium.ParalleleSpiele => 0,
        _ => Preis(k) * 123.5,
    };
}
