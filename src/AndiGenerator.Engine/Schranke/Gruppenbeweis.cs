// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Engine.Schranke;

/// <summary>
/// Der bewiesen beste Wert einiger Kriterien zusammen, bei bestmöglicher Pflicht (Peter, 31.12.2026), nach der Wertung wie
/// Meinl bei ihrer billigsten Mischung (<see cref="Meinlwertung.Pflichtpreis"/>): Kein Plan hat gewichtet weniger. Ein
/// einzelnes Kriterium kann weniger haben, dann hat ein anderes mehr.
/// </summary>
/// <param name="Gewichte">Die Kriterien und was ein Verstoß wiegt.</param>
/// <param name="Wert">Die kleinste mögliche Summe.</param>
public sealed record Gruppenbeweis(IReadOnlyDictionary<Kostenkriterium, int> Gewichte, int Wert)
{
    /// <summary>Ob ein Plan ihn erreicht.</summary>
    /// <param name="anzahl">Die Verstöße des Plans je Kriterium.</param>
    /// <returns><c>true</c>, wenn es bei diesen Kriterien zusammen nicht besser geht.</returns>
    public bool Erreicht(IReadOnlyDictionary<Kostenkriterium, int> anzahl)
    {
        ArgumentNullException.ThrowIfNull(anzahl);
        return Gewichte.Sum(g => g.Value * anzahl.GetValueOrDefault(g.Key)) <= Wert;
    }
}
