// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Presentation;

/// <summary>Der beste Plan eines früheren Laufs, nach den heutigen Daten und Einstellungen bewertet.</summary>
/// <param name="Datei">Der gespeicherte Lauf.</param>
/// <param name="Plan">Seine Spiele.</param>
/// <param name="Bewertung">Ihre Bewertung.</param>
/// <param name="Merkmale">Ihre Kennzahlen.</param>
internal sealed record FruehererPlan(Laufplan Datei, IReadOnlyList<Spiel> Plan, Planbewertung Bewertung, Planmerkmale Merkmale)
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Wie ein Lauf heißt: sein eigener Name, der Wunsch beim Nachoptimieren oder sein Zeitpunkt.</summary>
    /// <param name="lauf">Der Lauf.</param>
    /// <param name="heute">Der heutige Tag.</param>
    /// <returns>Zum Beispiel „Lauf von heute, 14:20“.</returns>
    public static string Bezeichnung(Laufplan lauf, DateOnly heute)
    {
        ArgumentNullException.ThrowIfNull(lauf);
        if (lauf.Name.Length > 0)
        {
            return lauf.Name;
        }

        if (lauf.Wunsch.Length > 0)
        {
            return lauf.Wunsch;
        }

        string tag = (heute.DayNumber - DateOnly.FromDateTime(lauf.Zeitpunkt).DayNumber) switch
        {
            0 => "von heute",
            1 => "von gestern",
            _ => "vom " + lauf.Zeitpunkt.ToString("d.M.", Deutsch),
        };
        return $"Lauf {tag}, {lauf.Zeitpunkt.ToString("H:mm", Deutsch)}";
    }
}
