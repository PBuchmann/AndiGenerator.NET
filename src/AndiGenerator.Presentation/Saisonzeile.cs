// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Eine Mannschaft in der Saisonmatrix.</summary>
/// <param name="Mannschaft">Der Name.</param>
/// <param name="Hinweise">Wie viele Verstöße die Mannschaft in der Matrix hat (alle Arten, auch ausgeblendete).</param>
/// <param name="Zellen">Je Woche eine Zelle.</param>
public sealed record Saisonzeile(string Mannschaft, int Hinweise, IReadOnlyList<Saisonzelle> Zellen);
