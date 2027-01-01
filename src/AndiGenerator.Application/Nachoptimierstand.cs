// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;

namespace AndiGenerator.Application;

/// <summary>Der Stand einer <see cref="Nachoptimierung"/>.</summary>
/// <param name="Zeit">So lange rechnet sie.</param>
/// <param name="SeitVerbesserung">So lange fand sie nichts Besseres.</param>
/// <param name="Plan">Der beste Plan.</param>
/// <param name="Merkmale">Seine Kennzahlen.</param>
/// <param name="Neu">Ob er besser ist als der, von dem sie ausging.</param>
public sealed record Nachoptimierstand(TimeSpan Zeit, TimeSpan SeitVerbesserung, IReadOnlyList<Spiel> Plan, Planmerkmale Merkmale, bool Neu);
