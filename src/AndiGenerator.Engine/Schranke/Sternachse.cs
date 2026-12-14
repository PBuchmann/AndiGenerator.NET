// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Engine.Schranke;

/// <summary>Eine Achse des Sterns (<see cref="Ligaschranke.Stern"/>): der Plan und je Stufe eine Rechnung.</summary>
/// <param name="Kriterium">Das Kriterium.</param>
/// <param name="Plan">Seine Verstöße im Plan.</param>
/// <param name="Rechnungen">Die fertigen Rechnungen in der Reihenfolge der Stufen (abgebrochene fehlen).</param>
public sealed record Sternachse(Kostenkriterium Kriterium, int Plan, IReadOnlyList<Sternrechnung> Rechnungen);
