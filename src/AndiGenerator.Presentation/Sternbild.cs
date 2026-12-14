// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Der Stern zum Abwägen (Peter, 25.11.2026): die Achsen und der gewählte Punkt.</summary>
/// <param name="Achsen">Die Achsen in der Reihenfolge der Einteilung (erst Soll, dann Kann).</param>
/// <param name="Gewaehlt">Der gewählte Punkt, oder <c>null</c>.</param>
public sealed record Sternbild(IReadOnlyList<Sternachsenbild> Achsen, Sternpunkt? Gewaehlt);
