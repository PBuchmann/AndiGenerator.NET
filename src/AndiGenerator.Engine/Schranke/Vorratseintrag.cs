// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;

namespace AndiGenerator.Engine.Schranke;

/// <summary>Eine gemerkte Rechnung im <see cref="Schrankenvorrat"/>.</summary>
/// <param name="Schranke">Die beste bekannte Grenze.</param>
/// <param name="Gefunden">Der Wert des besten bekannten Plans, oder <c>null</c>.</param>
/// <param name="Plan">Der beste bekannte Plan, oder <c>null</c>.</param>
internal sealed record Vorratseintrag(int Schranke, int? Gefunden, IReadOnlyList<Spiel>? Plan)
{
    /// <summary>Holt, ob die Rechnung bewiesen ist und ihr Plan bekannt.</summary>
    public bool Bewiesen => Gefunden == Schranke && Plan is { Count: > 0 };
}
