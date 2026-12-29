// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Eine Mannschaft in der Aufstellung eines Kriteriums (Klick auf eine Zahl der Seite „Ihr Plan“).</summary>
/// <param name="Mannschaft">Die Mannschaft.</param>
/// <param name="Anzahl">Ihre Verstöße.</param>
/// <param name="Balken">Der Balken, je Ziel ein Stück in seiner Farbe, in allen Plänen im selben Maßstab.</param>
/// <param name="Marken">Die Tage oder Wünsche.</param>
public sealed record Verstosszeile(string Mannschaft, int Anzahl, IReadOnlyList<Balkenstueck> Balken, IReadOnlyList<Verstossmarke> Marken);
