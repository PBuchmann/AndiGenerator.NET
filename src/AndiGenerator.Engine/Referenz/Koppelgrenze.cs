// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Referenz;

/// <summary>
/// Wie viele Heimkoppeln eine Mannschaft höchstens haben kann (22.12.2026): je Halbrunde so viele, wie ihre Heimspiele hergeben, und
/// in Vor- und Rückrunde zusammen nicht mehr als die Hälfte aller Heimspiele. Das Original nimmt je Halbrunde (N − 1) / 4 – bei 8, 12
/// und 16 Mannschaften eine zu wenig.
/// </summary>
internal static class Koppelgrenze
{
    /// <summary>Deckelt die gewünschten Koppeln (halbierte Zahl der Koppeltermine) je Runde, „unbedingt“ zuerst.</summary>
    /// <param name="hoch">Koppeln „unbedingt“ je Runde.</param>
    /// <param name="weich">Koppeln „wenn möglich“ je Runde.</param>
    /// <param name="mannschaften">Zahl der Mannschaften.</param>
    /// <param name="wieOriginal">Mit der Grenze des Originals.</param>
    public static void Deckeln(Span<int> hoch, Span<int> weich, int mannschaften, bool wieOriginal)
    {
        int jeRunde = wieOriginal ? (mannschaften - 1) / 4 : mannschaften / 4;
        for (int i = 0; i < hoch.Length; i++)
        {
            hoch[i] = Math.Min(hoch[i], jeRunde);
            weich[i] = Math.Min(weich[i], jeRunde - hoch[i]);
        }

        // Je zwei Halbrunden hat jede Mannschaft N − 1 Heimspiele: 6 und 5 bei 12 Mannschaften, also 3 und 2 Koppeln, nicht 3 und 3.
        for (int i = 0; !wieOriginal && i + 1 < hoch.Length; i += 2)
        {
            int zuViel = hoch[i] + hoch[i + 1] + weich[i] + weich[i + 1] - ((mannschaften - 1) / 2);
            Kuerzen(ref weich[i + 1], ref zuViel);
            Kuerzen(ref weich[i], ref zuViel);
            Kuerzen(ref hoch[i + 1], ref zuViel);
        }
    }

    private static void Kuerzen(ref int koppeln, ref int zuViel)
    {
        int weg = Math.Clamp(zuViel, 0, koppeln);
        koppeln -= weg;
        zuViel -= weg;
    }
}
