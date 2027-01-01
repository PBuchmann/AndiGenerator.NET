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
/// Höchstpause und 5 Tagen Mindestabstand statt eines Wochenendes dazwischen. Der DTTB (19 Pläne aus vier Klassen, 28.12.2026) hat 14 Tage
/// Höchstpause und wertet auch Koppeln; wie viele Punkte ein Tag kostet, sagt der <see cref="Meinlmassstab"/>.
/// </summary>
public static class Meinlwertung
{
    /// <summary>So viele Tage darf eine Pause bei den meisten Verbänden dauern.</summary>
    public const int StandardHoechstpause = 14;

    /// <summary>
    /// Was Auswärtsspiele am Samstag und am Sonntag kosten, wenn diese Koppel nicht gewünscht ist, in letzten Spieltagen: Meinl zählt sie
    /// zusätzlich als „zu viele Spiele an einem Tag“ (80.000 Punkte im DTTB; belegt an acht Plänen der Verbandsoberliga).
    /// </summary>
    public const int AuswaertsAmWochenende = 120;

    /// <summary>Ab diesem Preis ist ein Verstoß so teuer, dass der Löser ihn vor allem Übrigen senkt: Serien, Auswärtskoppeln, ungleich viele Heimspiele.</summary>
    public const int Teuer = 100;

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
    /// <returns>Der Preis; 0, wenn Meinl es nicht zählt.</returns>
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

        // Nur im BTTV (2.470 Punkte, Verstoßliste vom 28.12.2026); bei BaTTV und HTTV zeigt Meinl sie nur an, dort sind sie abgewählt.
        Kostenkriterium.ParalleleSpiele => 20,

        // 69.566 Punkte je fehlendem Pflichtspiel (BaTTV, elf Pläne).
        Kostenkriterium.Pflichtspieltage => 563,
        Kostenkriterium.WechselSerie => 996,

        // Koppeln in BTTV, DTTB und TTVWH; im BaTTV sind sie abgewählt. Die unbedingte Heimkoppel ist Pflicht, ihr
        // Preis zählt nur für die Last der Mannschaft.
        Kostenkriterium.Auswaertskoppel when meinl == Meinlwerte.Mindestabstand => 500,
        Kostenkriterium.Heimkoppel when meinl == Meinlwerte.Mindestabstand => 900,
        Kostenkriterium.HeimkoppelWennMoeglich when meinl == Meinlwerte.Mindestabstand => 10,
        _ => 0,
    };

    /// <summary>
    /// Was ein Verstoß gegen die Pflicht im Verhältnis zu den übrigen kostet: ein fehlendes Pflichtspiel 80.000 Punkte, ein Spiel einer
    /// unbedingten Heimkoppel 60.000, ein Sperrtermin in Klassen mit Koppeln 18.500 (DTTB und TTVWH, im BTTV im selben Verhältnis). Was
    /// Meinl gar nicht erst zulässt, zählt wie das Teuerste.
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Der Preis, gemessen an einem Sperrtermin.</returns>
    public static int Pflichtpreis(Kostenkriterium k) => k switch
    {
        Kostenkriterium.Heimkoppel => 3,
        Kostenkriterium.Sperrtermine or Kostenkriterium.SperrtermineViele => 1,
        _ => 4,
    };

    /// <summary>
    /// Die Strafpunkte eines Plans wie beim eigenen Rechnen des Meinl-Generators (mit Ausweichterminen, die er beim Bewerten eines
    /// vorhandenen Plans nicht zählt).
    /// </summary>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <param name="massstab">Der Maßstab des Verbands; ohne Angabe der von BaTTV und HTTV.</param>
    /// <returns>Die Punkte mit dem Zuschlag für Gerechtigkeit und dieser Zuschlag.</returns>
    public static (int Punkte, int Gerechtigkeit) Strafpunkte(Planbewertung bewertung, Meinlmassstab? massstab = null)
    {
        Planpunkte p = Aufteilung(bewertung, massstab);
        return ((int)Math.Round(p.JeKriterium.Values.Sum()) + (int)p.Verteilung, (int)p.Verteilung);
    }

    /// <summary>Wie sich die Strafpunkte auf die Kriterien und die Mannschaften verteilen (Peter, 29.12.2026: für die Kurve auf der Seite „Ihr Plan“).</summary>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <param name="massstab">Der Maßstab des Verbands; ohne Angabe der von BaTTV und HTTV.</param>
    /// <returns>Die Punkte; ihre Summe ist die von <see cref="Strafpunkte"/>.</returns>
    public static Planpunkte Aufteilung(Planbewertung bewertung, Meinlmassstab? massstab = null)
    {
        ArgumentNullException.ThrowIfNull(bewertung);
        Meinlmassstab m = massstab ?? Meinlmassstab.Standard;
        Meinlwerte meinl = bewertung.Zusatz?.Meinl ?? Meinlwerte.Nein;
        double Punkte(Kostenkriterium k) => Meinlwertung.Punkte(k, meinl, m);
        double[] anzahl = Stufeneinteilung.Anzahlen(bewertung).Anzahl;

        // Zu enge Spiele zählen nach ihren fehlenden Tagen.
        double[] dicht = [.. Enumerable.Range(0, bewertung.Mannschaften.Count).Select(t => (double)m.Punkte(10) * (bewertung.Zusatz?.DichteTage?[t] ?? 0))];
        var je = Enum.GetValues<Kostenkriterium>().ToDictionary(k => k, k => anzahl[(int)k] * Punkte(k));
        je[Kostenkriterium.DreiTageAbstand] = dicht.Sum();
        List<IReadOnlyDictionary<Kostenkriterium, double>> mannschaften = [.. Enumerable.Range(0, bewertung.Mannschaften.Count).Select(t =>
        {
            Dictionary<Kostenkriterium, double> eigene = Gerechtigkeit.Verstoesse(bewertung, t).ToDictionary(v => v.Key, v => v.Value * Punkte(v.Key));
            eigene[Kostenkriterium.DreiTageAbstand] = dicht[t];
            return eigene;
        })];
        double[] lasten = [.. mannschaften.Select(l => l.Values.Sum())];
        double mittel = lasten.Length == 0 ? 0 : lasten.Average();
        int zuschlag = lasten.Length == 0 ? 0 : (int)(Math.Sqrt(lasten.Average(l => (l - mittel) * (l - mittel))) / 2);
        return new Planpunkte(je, zuschlag, mannschaften);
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
    private static double Punkte(Kostenkriterium k, Meinlwerte meinl, Meinlmassstab m) => k switch
    {
        // Die Hallenbelegung kennt Meinl mit Mindestabstand (BaTTV, DTTB) nicht.
        Kostenkriterium.Hallenbelegung when meinl == Meinlwerte.Mindestabstand => 0,
        Kostenkriterium.GleicheHeimtermine or Kostenkriterium.Hallenbelegung => m.ZuVieleSpiele,
        Kostenkriterium.Pflichtspieltage => m.Pflichtspiel,
        Kostenkriterium.Heimkoppel => m.Heimkoppel,

        // Je enger, desto teurer (Zusatzverstoesse.DichteTage).
        Kostenkriterium.DreiTageAbstand => 0,
        Kostenkriterium.ParalleleSpiele => m.MitParallelen ? m.Punkte(20) : 0,

        // In seiner Liste zählt eine lange Serie so viel wie 500 halbe Wechsel, statt des einen, der sie sonst wäre.
        Kostenkriterium.WechselSerie => 498 * m.Punkte(2),

        // Der Wechsel zählt dort doppelt zum halben Preis.
        Kostenkriterium.WechselFenster => 2 * m.Punkte(2),

        // Eine Paarung hat ein Gewicht von 8 Zehnteln; gezählt wird sie bei beiden Mannschaften.
        Kostenkriterium.AbstandHeimAuswaerts => m.Punkte(8) / 2.0,
        Kostenkriterium.Auswaertskoppel when Preis(k, meinl) > 0 => 10 * m.Punkte(50),
        _ => Preis(k, meinl) == 0 ? 0 : m.Punkte(Preis(k, meinl)),
    };
}
