// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Application;

/// <summary>
/// Prüft, ob eine <c>.modifications</c>-Datei zum click-TT-Import gehört, neben dem sie liegt (normaler Modus, Peter
/// 23.11.2026): Die Datei heißt wie der Import; lädt jemand die Klasse in einer neuen Saison unter demselben Namen herunter,
/// lägen sonst die Korrekturen einer früheren Planung daneben. Die Änderungsdatei enthält alle Termine der Klasse
/// (Heimspieltage, Sperrtermine, Spiele der Nachbarmannschaften), deshalb verrät die Saison ihre Herkunft; dazu müssen die
/// meisten ihrer Mannschaften im Import vorkommen.
/// </summary>
public static class Korrekturabgleich
{
    /// <summary>
    /// So weit dürfen Termine vor Beginn bzw. nach Ende der Runde liegen (Vorbereitung, Nachholtermine). Nach hinten gilt
    /// mindestens ein Jahr ab Rundenbeginn: click-TT exportiert eine Doppelrunde der Jugend z. B. nur bis Dezember, die
    /// Korrekturen reichen bis in die Rückrunde. Die Termine der Vorsaison liegen trotzdem fast alle davor.
    /// </summary>
    public const int SpielraumTage = 60;

    /// <summary>So viele der Termine müssen in der Runde liegen (in Prozent).</summary>
    public const int MindestanteilProzent = 90;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Prüft, ob die Korrekturen zum Import passen.</summary>
    /// <param name="import">Der Import (Knoten <c>plan</c> mit <c>from</c> und <c>until</c>).</param>
    /// <param name="korrekturen">Die Änderungsdatei (Wurzel wie gelesen).</param>
    /// <returns><c>null</c>, wenn sie passen; sonst der Grund in einem Satz.</returns>
    public static string? Grund(DatenKnoten import, DatenKnoten korrekturen)
    {
        ArgumentNullException.ThrowIfNull(import);
        ArgumentNullException.ThrowIfNull(korrekturen);
        if (Datum(import.Lesen("from")) is DateOnly von && Datum(import.Lesen("until")) is DateOnly bis)
        {
            List<DateOnly> termine = [.. Knoten(korrekturen).SelectMany(k => k.Attribute).Select(a => Datum(a.Value)).OfType<DateOnly>()];
            DateOnly ab = von.AddDays(-SpielraumTage);
            DateOnly bisEnde = bis.AddDays(SpielraumTage) > von.AddYears(1) ? bis.AddDays(SpielraumTage) : von.AddYears(1);
            int drin = termine.Count(t => t >= ab && t <= bisEnde);
            if (termine.Count > 0 && drin * 100 < termine.Count * MindestanteilProzent)
            {
                return string.Create(
                    Deutsch,
                    $"Die Korrekturen aus dem Expertenmodus gehören zu einer anderen Saison (Termine vom {termine.Min():dd.MM.yyyy} bis {termine.Max():dd.MM.yyyy}, die Runde beginnt am {von:dd.MM.yyyy}) – sie werden nicht verwendet");
            }
        }

        var mannschaften = import.KinderMitNamen("team").Select(t => t.Lesen("teamname")).ToHashSet(StringComparer.Ordinal);
        List<string> genannt =
        [
            .. Knoten(korrekturen)
                .Where(k => k.Name == "team" && k.Status != KnotenStatus.Neu && k.Eltern?.Name == "plan")
                .Select(k => k.Lesen("teamname")),
        ];
        List<string> fremd = [.. genannt.Where(n => !mannschaften.Contains(n))];
        return genannt.Count > 0 && fremd.Count * 2 > genannt.Count
            ? $"Die Korrekturen aus dem Expertenmodus nennen Mannschaften, die es in dieser Klasse nicht gibt (z. B. {string.Join(", ", fremd.Take(3))}) – sie werden nicht verwendet"
            : null;
    }

    private static IEnumerable<DatenKnoten> Knoten(DatenKnoten wurzel)
    {
        yield return wurzel;
        foreach (DatenKnoten kind in wurzel.Kinder.SelectMany(Knoten))
        {
            yield return kind;
        }
    }

    private static DateOnly? Datum(string wert) =>
        wert.Length >= 10 && DateOnly.TryParseExact(wert.AsSpan(0, 10), "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly d)
            ? d
            : null;
}
