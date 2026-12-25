// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Application;

/// <summary>Welche Mannschaft in einem Plan am schlechtesten wegkommt, in Worten (Peter, 25.12.2026: ein für alle gerechter Plan).</summary>
public static class Mannschaftslast
{
    private const int Hoechstens = 4;

    private static readonly Kostenkriterium[] Koppeln = [Kostenkriterium.Heimkoppel, Kostenkriterium.HeimkoppelWennMoeglich, Kostenkriterium.Auswaertskoppel];

    /// <summary>Die Mannschaft mit der höchsten Last und was sie ausmacht, das Schwerste zuerst.</summary>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <returns>z. B. „Am meisten trifft es TTG Daun-Gerolstein: offene Koppeln 3, lange Serien 2.“; leer, wenn es keine Verstöße gibt.</returns>
    public static string Text(Planbewertung bewertung)
    {
        ArgumentNullException.ThrowIfNull(bewertung);
        int[] lasten = Gerechtigkeit.Lasten(bewertung);
        int hoechste = lasten.Length == 0 ? 0 : lasten.Max();
        if (hoechste == 0)
        {
            return string.Empty;
        }

        int t = Array.IndexOf(lasten, hoechste);
        bool wieMeinl = bewertung.Zusatz?.WieMeinl == true;
        IEnumerable<string> teile = Gerechtigkeit.Verstoesse(bewertung, t)
            .GroupBy(v => Name(v.Key), v => (Anzahl: v.Value, Last: v.Value * Gerechtigkeit.Last(v.Key, wieMeinl)))
            .OrderByDescending(g => g.Sum(v => v.Last))
            .Take(Hoechstens)
            .Select(g => string.Create(CultureInfo.GetCultureInfo("de-DE"), $"{g.Key} {g.Sum(v => v.Anzahl)}"));
        string text = $"Am meisten trifft es {bewertung.Mannschaften[t].Name}: {string.Join(", ", teile)}.";
        return wieMeinl ? string.Create(CultureInfo.GetCultureInfo("de-DE"), $"Wertung wie Meinl: {Meinlwertung.Strafpunkte(bewertung).Punkte:N0} Punkte. {text}") : text;
    }

    private static string Name(Kostenkriterium k) => k switch
    {
        _ when Koppeln.Contains(k) => "offene Koppeln",
        Kostenkriterium.Spielverteilung => "Tage zu lange Pausen",
        _ => Planqualitaet.Name(k),
    };
}
