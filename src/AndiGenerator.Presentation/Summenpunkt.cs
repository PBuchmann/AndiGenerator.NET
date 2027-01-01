// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Ein Plan der Kurve: ab dieser Rechenzeit war er der beste.</summary>
/// <param name="Zeit">Die Rechenzeit.</param>
/// <param name="Punkte">Die Punkte je Kriterium.</param>
/// <param name="OhneTermin">Die Punkte der Spiele ohne gültigen Termin.</param>
/// <param name="Summe">Alles zusammen.</param>
public sealed record Summenpunkt(TimeSpan Zeit, Planpunkte Punkte, double OhneTermin, double Summe)
{
    /// <summary>Holt die Anzahl der Verstöße je Ziel.</summary>
    public IReadOnlyDictionary<Kostenkriterium, int> Anzahl { get; init; } = new Dictionary<Kostenkriterium, int>();
}
