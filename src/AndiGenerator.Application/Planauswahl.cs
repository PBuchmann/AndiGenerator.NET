// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>
/// Welche Pläne der normale Modus zur Wahl stellt (Peter, 16.12.2026): Ein Plan, den ein anderer in allem erreicht (Pflicht
/// nicht schlechter, Wünsche, Wechsel, 3-Tage-Abstand, 2 Spiele pro Woche und lange Spielpausen je höchstens um die Toleranz schlechter), fällt
/// weg – so bleiben nur Pläne, die sich wirklich unterscheiden. Alle Wünsche zu erfüllen ist ein eigener Vorteil ohne Toleranz (Peter,
/// 23.12.2026: In der Kreisliga B hörte „Wünsche zuerst“ mit 0 offenen Wünschen und Pausen 4 wegen „Ausgewogen“ mit 2 und 10 auf). Erreichen sich zwei gegenseitig, bleibt der mit dem früheren <see cref="Schwerpunkt"/>.
/// Hat ein Plan fast keine Verstöße mehr, ist er eindeutig der beste: Dann bleibt nur er.
/// </summary>
public static class Planauswahl
{
    /// <summary>Die Toleranz: 10 %, mindestens 2 (wie beim Hochstufen).</summary>
    /// <param name="wert">Der Wert des Plans, der wegfallen soll.</param>
    /// <returns>So viel schlechter darf der andere sein.</returns>
    public static int Toleranz(int wert) => Grenzversuch.Wunschtoleranz(wert);

    /// <summary>Ob <paramref name="a"/> alles erreicht, was <paramref name="b"/> erreicht (bis auf die Toleranz).</summary>
    /// <param name="a">Der eine Plan.</param>
    /// <param name="b">Der andere.</param>
    /// <returns><c>true</c>, wenn <paramref name="b"/> neben <paramref name="a"/> nichts Eigenes bietet.</returns>
    public static bool Erreicht(Planmerkmale a, Planmerkmale b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return a.Pflicht <= b.Pflicht
            && (b.Wuensche == 0 ? a.Wuensche == 0 : a.Wuensche <= b.Wuensche + Toleranz(b.Wuensche))
            && a.Wechsel <= b.Wechsel + Toleranz(b.Wechsel)
            && Je(a, Kostenkriterium.DreiTageAbstand) <= Je(b, Kostenkriterium.DreiTageAbstand) + Toleranz(Je(b, Kostenkriterium.DreiTageAbstand))
            && Je(a, Kostenkriterium.ZweiSpieleProWoche) <= Je(b, Kostenkriterium.ZweiSpieleProWoche) + Toleranz(Je(b, Kostenkriterium.ZweiSpieleProWoche))
            && Je(a, Kostenkriterium.Spielverteilung) <= Je(b, Kostenkriterium.Spielverteilung) + Toleranz(Je(b, Kostenkriterium.Spielverteilung));

        // 3-Tage-Abstand und 2 Spiele pro Woche getrennt (Peter, 18.12.2026: die Pläne drücken sie unterschiedlich stark).
        static int Je(Planmerkmale m, Kostenkriterium k) => m.Anzahl.GetValueOrDefault(k);
    }

    /// <summary>Ob ein Plan fast keine Verstöße hat (dann ist er eindeutig der beste).</summary>
    /// <param name="m">Der Plan.</param>
    /// <param name="mannschaften">Die Zahl der Mannschaften.</param>
    /// <returns><c>true</c> bei Pflicht 0, höchstens 2 Wünschen höchstens einem Wechsel-, einem halben Abstandsverstoß und einer Woche zu langer Pausen je Mannschaft.</returns>
    public static bool FastOhneVerstoesse(Planmerkmale m, int mannschaften)
    {
        ArgumentNullException.ThrowIfNull(m);
        return m.Pflicht == 0 && m.Wuensche <= Toleranz(0) && m.Wechsel <= mannschaften && m.Doppelbelastungen <= mannschaften / 2
            && m.Anzahl.GetValueOrDefault(Kostenkriterium.Spielverteilung) <= 7 * mannschaften;
    }

    /// <summary>Wählt die Pläne aus.</summary>
    /// <param name="plaene">Je Schwerpunkt die Kennzahlen seines Plans.</param>
    /// <param name="mannschaften">Die Zahl der Mannschaften.</param>
    /// <returns>Je Schwerpunkt, ob er bleibt, und sonst, welcher ihn erreicht.</returns>
    public static IReadOnlyList<Planwahl> Auswaehlen(IReadOnlyList<(Schwerpunkt Schwerpunkt, Planmerkmale Merkmale)> plaene, int mannschaften)
    {
        ArgumentNullException.ThrowIfNull(plaene);
        var sortiert = plaene.OrderBy(p => p.Schwerpunkt).ToList();

        // Mit offenen Wünschen ist ein Plan nicht eindeutig der beste, solange ein anderer alle erfüllt.
        bool alleErfuellt = sortiert.Exists(p => p.Merkmale is { Pflicht: 0, Wuensche: 0 });
        if (sortiert.FirstOrDefault(p => FastOhneVerstoesse(p.Merkmale, mannschaften) && (p.Merkmale.Wuensche == 0 || !alleErfuellt)) is { Merkmale: not null } eindeutig)
        {
            return [.. sortiert.Select(p => p.Schwerpunkt == eindeutig.Schwerpunkt
                ? new Planwahl(p.Schwerpunkt, true, null, "fast ohne Verstöße")
                : new Planwahl(p.Schwerpunkt, false, eindeutig.Schwerpunkt, "fast ohne Verstöße"))];
        }

        var ergebnis = new List<Planwahl>();
        foreach ((Schwerpunkt s, Planmerkmale m) in sortiert)
        {
            // Wegfallen, wenn ein anderer alles erreicht – bei gegenseitigem Erreichen nur gegen einen früheren.
            (Schwerpunkt S, Planmerkmale M)? besser = sortiert
                .Where(o => o.Schwerpunkt != s && Erreicht(o.Merkmale, m) && (o.Schwerpunkt < s || !Erreicht(m, o.Merkmale)))
                .Select(o => ((Schwerpunkt, Planmerkmale)?)o)
                .FirstOrDefault();
            ergebnis.Add(besser is { } b ? new Planwahl(s, false, b.S, "erreicht alles") : new Planwahl(s, true, null, string.Empty));
        }

        return ergebnis;
    }
}
