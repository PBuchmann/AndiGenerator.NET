// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Eine Woche einer Mannschaft in der Saisonmatrix: ihre Spiele und die sichtbaren Verstöße daran.</summary>
/// <param name="Montag">Der Montag der Woche.</param>
/// <param name="Spiele">Die Spiele der Woche.</param>
/// <param name="Marken">Die sichtbaren Verstöße.</param>
/// <param name="Verstoesse">Alle Verstöße der Woche, auch ausgeblendete (zum Vergleich mit dem vorigen Plan).</param>
/// <param name="Geloest">Hier hatte der vorige Plan mehr Verstöße (grün aufblitzen).</param>
public sealed record Saisonzelle(DateOnly Montag, IReadOnlyList<Saisonspiel> Spiele, IReadOnlyList<Saisonmarke> Marken, int Verstoesse, bool Geloest);
