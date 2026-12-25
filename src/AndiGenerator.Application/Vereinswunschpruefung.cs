// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;

namespace AndiGenerator.Application;

/// <summary>
/// Sagt vor der Planung, was sich von den Wünschen „zusammen mit“ und „im Wechsel mit“ erfüllen lässt (Peter, 25.12.2026): was noch
/// nicht prüfbar ist, weil die andere Mannschaft keine Spiele hat, und welche Tage sicher fehlen.
/// </summary>
public static class Vereinswunschpruefung
{
    /// <summary>Je Wunsch eine Zeile.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen (geplante Runden).</param>
    /// <returns>Die Zeilen; leer ohne Wünsche.</returns>
    public static IReadOnlyList<string> Zeilen(Staffel staffel, Berechnungsoptionen optionen)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        return [.. staffel.Mannschaften.SelectMany(m => m.Nachbarmannschaften.Where(n => n.Wunsch != Vereinswunsch.Keiner).Select(n => Zeile(staffel, optionen, m, n)))];
    }

    private static string Zeile(Staffel staffel, Berechnungsoptionen optionen, Mannschaft mannschaft, Nachbarmannschaft andere)
    {
        string art = andere.Wunsch == Vereinswunsch.Zusammen ? "zusammen mit" : "im Wechsel mit";
        string text = $"{mannschaft.Name} {art} {andere.Name} ({andere.Geschlecht})";
        if (andere.Geschlecht == staffel.Geschlecht && staffel.Mannschaften.Any(m => m.Name == andere.Name))
        {
            return text + (andere.Wunsch == Vereinswunsch.Zusammen ? ": dieselbe Staffel, wird gemeinsam geplant" : ": dieselbe Staffel, kein gemeinsamer Spieltag außer gegeneinander");
        }

        HashSet<DateOnly> tage = [.. andere.Spiele.Where(s => s.Heim == andere.Name).Select(s => DateOnly.FromDateTime(s.Zeitpunkt))];
        if (tage.Count == 0)
        {
            return text + ": noch nicht prüfbar, die Mannschaft hat noch keine Heimspiele";
        }

        int fehlen = andere.Wunsch == Vereinswunsch.Zusammen ? SicherFehlend(staffel, optionen, mannschaft, tage) : 0;
        return fehlen == 0 ? $"{text}: {tage.Count} Heimtage" : $"{text}: {tage.Count} Heimtage, davon mindestens {fehlen} nicht erfüllbar";
    }

    /// <summary>Heimtage der anderen Mannschaft ohne eigenen Heimtermin (oder gesperrt) und die über der Zahl der eigenen Heimspiele.</summary>
    private static int SicherFehlend(Staffel staffel, Berechnungsoptionen optionen, Mannschaft mannschaft, HashSet<DateOnly> tage)
    {
        if (optionen.Rundenplanung != Rundenplanung.Beide || optionen.Doppelrunde)
        {
            return 0;
        }

        int moeglich = mannschaft.Heimspieltermine.Select(t => DateOnly.FromDateTime(t.Zeitpunkt)).Distinct().Count(t => tage.Contains(t) && !mannschaft.Sperrtermine.Contains(t));
        return tage.Count - Math.Min(moeglich, staffel.Mannschaften.Count - 1);
    }
}
