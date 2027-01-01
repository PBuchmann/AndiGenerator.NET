// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>Der Stand einer <see cref="Nachoptimierung"/>.</summary>
/// <param name="Zeit">So lange rechnet sie.</param>
/// <param name="SeitVerbesserung">So lange fand sie nichts Besseres.</param>
/// <param name="Plan">Der beste Plan.</param>
/// <param name="Merkmale">Seine Kennzahlen.</param>
/// <param name="Neu">Ob er besser ist als der, von dem sie ausging.</param>
public sealed record Nachoptimierstand(TimeSpan Zeit, TimeSpan SeitVerbesserung, IReadOnlyList<Spiel> Plan, Planmerkmale Merkmale, bool Neu)
{
    /// <summary>
    /// Holt die Ziele, bei denen es mit diesen Wünschen zusammen bewiesen nicht besser geht; leer, solange nichts bewiesen ist.
    /// </summary>
    public IReadOnlyCollection<Kostenkriterium> Bewiesen { get; init; } = [];

    /// <summary>Holt einen Wert, der angibt, ob bewiesen ist, dass kein Plan die Wünsche einhält.</summary>
    public bool Unmoeglich { get; init; }
}
