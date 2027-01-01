// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Presentation;

/// <summary>
/// Verteilt, was der Löser bewiesen hat, auf die Ziele des jetzigen Plans: wie viele Verstöße es bei jedem mindestens bleiben (Peter,
/// 01.01.2027: „Es sollte, wenn möglich, klar werden, wo die Grenzen liegen.“).
/// </summary>
public static class Zielgrenzen
{
    /// <summary>Mit welchen Zielen zusammen die Grenze eines Kriteriums gilt.</summary>
    /// <param name="grenzen">Die Grenzen je Gruppe von Kriterien.</param>
    /// <param name="kriterium">Das Kriterium.</param>
    /// <param name="anzahl">Die Verstöße des Plans je Kriterium.</param>
    /// <returns>Die anderen Kriterien derselben Gruppe, gegen die es sich tauschen lässt; leer, wenn die Grenze für dieses allein gilt.</returns>
    public static IReadOnlyList<Kostenkriterium> Partner(IReadOnlyList<Gruppengrenze> grenzen, Kostenkriterium kriterium, IReadOnlyDictionary<Kostenkriterium, int> anzahl)
    {
        ArgumentNullException.ThrowIfNull(grenzen);
        ArgumentNullException.ThrowIfNull(anzahl);
        return
        [
            .. grenzen.Where(g => g.Gewichte.ContainsKey(kriterium))
                .SelectMany(g => g.Gewichte.Where(e => e.Key != kriterium && Vorn(e.Value) == Vorn(g.Gewichte[kriterium]) && anzahl.GetValueOrDefault(e.Key) > 0))
                .Select(e => e.Key)
                .Distinct(),
        ];
    }

    /// <summary>Verteilt die Grenzen.</summary>
    /// <param name="grenzen">Die Grenzen je Gruppe von Kriterien.</param>
    /// <param name="bewiesen">Kriterien, bei denen es zusammen bewiesen nicht besser geht, und wie oft sie dann vorkommen.</param>
    /// <param name="anzahl">Die Verstöße des Plans je Kriterium.</param>
    /// <returns>Je Kriterium die Grenze, höchstens so hoch wie der Plan; nicht gerundet, damit die Summe einer Gruppe stimmt.</returns>
    public static IReadOnlyDictionary<Kostenkriterium, double> Verteilen(IEnumerable<Gruppengrenze> grenzen, IReadOnlyDictionary<Kostenkriterium, int> bewiesen, IReadOnlyDictionary<Kostenkriterium, int> anzahl)
    {
        ArgumentNullException.ThrowIfNull(grenzen);
        ArgumentNullException.ThrowIfNull(bewiesen);
        ArgumentNullException.ThrowIfNull(anzahl);
        var ergebnis = new Dictionary<Kostenkriterium, double>();
        foreach (Gruppengrenze g in grenzen)
        {
            double rest = g.Wert;

            // Was vorangeht, wiegt mehr als alles Übrige der Gruppe zusammen: Erst wenn dort die Grenze erreicht ist, bleibt für das Übrige etwas.
            foreach (IGrouping<bool, KeyValuePair<Kostenkriterium, int>> teil in g.Gewichte.GroupBy(e => Vorn(e.Value)).OrderByDescending(t => t.Key))
            {
                double summe = teil.Sum(e => (double)e.Value * anzahl.GetValueOrDefault(e.Key));
                double hier = teil.Key ? Math.Floor(rest / Stufeneinteilung.Vorangewicht) * Stufeneinteilung.Vorangewicht : rest;
                double anteil = summe <= 0 ? 0 : Math.Clamp(hier / summe, 0, 1);
                foreach (Kostenkriterium k in teil.Select(e => e.Key))
                {
                    ergebnis[k] = Math.Max(ergebnis.GetValueOrDefault(k), anteil * anzahl.GetValueOrDefault(k));
                }

                rest = hier < summe ? 0 : Math.Max(0, rest - summe);
            }
        }

        foreach ((Kostenkriterium k, int mindestens) in bewiesen)
        {
            ergebnis[k] = Math.Max(ergebnis.GetValueOrDefault(k), Math.Min(mindestens, anzahl.GetValueOrDefault(k)));
        }

        return ergebnis;
    }

    private static bool Vorn(int gewicht) => gewicht >= Stufeneinteilung.Vorangewicht;
}
