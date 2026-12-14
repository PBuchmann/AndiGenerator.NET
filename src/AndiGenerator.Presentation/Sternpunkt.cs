// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Presentation;

/// <summary>Ein Punkt im Stern (Peter, 25.11.2026): ein gerechneter Plan, der ein Kriterium verbessert, mit allen Werten.</summary>
/// <param name="Kriterium">Das Kriterium (die Achse).</param>
/// <param name="Stufe">Was er kosten durfte (bei „ohne Nachteil“ nach der Bewertung geprüft).</param>
/// <param name="Werte">Die Verstöße je Kriterium (Bewertung).</param>
/// <param name="Plan">Der Plan.</param>
public sealed record Sternpunkt(Kostenkriterium Kriterium, Sternstufe Stufe, IReadOnlyDictionary<Kostenkriterium, int> Werte, IReadOnlyList<Spiel> Plan)
{
    /// <summary>Holt die Verstöße des Kriteriums der Achse.</summary>
    public int Wert => Werte.GetValueOrDefault(Kriterium);
}
