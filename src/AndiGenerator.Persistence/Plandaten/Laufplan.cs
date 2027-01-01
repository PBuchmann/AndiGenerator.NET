// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Persistence.Plandaten;

/// <summary>Der beste Plan eines früheren Laufs (Peter, 01.01.2027: „sollen … immer noch verfügbar sein“).</summary>
/// <param name="Pfad">Der Pfad der Datei.</param>
/// <param name="Name">Ein eigener Name, oder leer: Dann heißt er nach seinem Zeitpunkt.</param>
/// <param name="Zeitpunkt">Wann der Lauf zu Ende war.</param>
/// <param name="Rechenzeit">Wie lange er gerechnet hat.</param>
/// <param name="WieMeinl">Ob nach der Wertung des Meinl-Generators gerechnet wurde.</param>
/// <param name="Spiele">Die Spiele.</param>
public sealed record Laufplan(string Pfad, string Name, DateTime Zeitpunkt, TimeSpan Rechenzeit, bool WieMeinl, IReadOnlyList<GespeichertesSpiel> Spiele)
{
    /// <summary>Holt, was beim Nachoptimieren gewünscht war, z. B. „Lange Serien höchstens 16“; leer bei einem gewöhnlichen Lauf.</summary>
    public string Wunsch { get; init; } = string.Empty;
}
