// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>Ein übernommener Schritt ohne Nachteil (<see cref="Sternverbesserung"/>).</summary>
/// <param name="Runde">Die Runde (ab 1).</param>
/// <param name="Kriterium">Das Kriterium, das besser wurde (die Achse der Rechnung).</param>
/// <param name="Vorher">Seine Verstöße vorher.</param>
/// <param name="Nachher">Seine Verstöße nachher.</param>
/// <param name="Plan">Der neue Plan.</param>
public sealed record Sternschritt(int Runde, Kostenkriterium Kriterium, int Vorher, int Nachher, IReadOnlyList<Spiel> Plan);
