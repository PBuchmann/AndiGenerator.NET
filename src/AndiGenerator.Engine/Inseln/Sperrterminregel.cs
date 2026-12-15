// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Sperrtermine als Pflicht oder Wunsch je Mannschaft (Peter, 15.12.2026): Meinl sieht Sperrtermine als Pflicht, manche Vereine
/// geben aber Dutzende ein. Sperrt eine Mannschaft mehr als ein Viertel der möglichen Spieltage der Staffel (Tage mit einem
/// Heimspielwunsch irgendeiner Mannschaft), zählen ihre Sperrtermine als Wunsch (<see cref="Kostenkriterium.SperrtermineViele"/>),
/// sonst als <see cref="Kostenkriterium.Sperrtermine"/>.
/// </summary>
public static class Sperrterminregel
{
    /// <summary>Ab mehr als dem so vielten Teil der möglichen Spieltage sind es viele Sperrtermine.</summary>
    public const int Teil = 4;

    /// <summary>Je Mannschaft (in der Reihenfolge der Staffel), ob sie viele Sperrtermine hat.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <returns>Je Mannschaft <c>true</c> bei vielen Sperrterminen.</returns>
    public static bool[] Viele(Staffel staffel)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        HashSet<DateOnly> tage = [.. staffel.Mannschaften.SelectMany(m => m.Heimspieltermine.Select(h => DateOnly.FromDateTime(h.Zeitpunkt)))];
        return [.. staffel.Mannschaften.Select(m => m.Sperrtermine.Distinct().Count(tage.Contains) * Teil > tage.Count)];
    }

    /// <summary>Die Erklärung für eine Mannschaft, z. B. „sperrt 21 von 53 möglichen Spieltagen“.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="mannschaft">Die Mannschaft (Index in der Staffel).</param>
    /// <returns>Der Text.</returns>
    public static string Grund(Staffel staffel, int mannschaft)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        HashSet<DateOnly> tage = [.. staffel.Mannschaften.SelectMany(m => m.Heimspieltermine.Select(h => DateOnly.FromDateTime(h.Zeitpunkt)))];
        int gesperrt = staffel.Mannschaften[mannschaft].Sperrtermine.Distinct().Count(tage.Contains);
        return $"sperrt {gesperrt} von {tage.Count} möglichen Spieltagen";
    }
}
