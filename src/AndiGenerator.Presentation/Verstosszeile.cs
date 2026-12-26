// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Eine Mannschaft in der Aufstellung eines Kriteriums (Klick auf eine Zahl der Seite „Pläne zur Wahl“).</summary>
/// <param name="Mannschaft">Die Mannschaft.</param>
/// <param name="Anzahl">Ihre Verstöße.</param>
/// <param name="Balken">Die Länge des Balkens in Einheiten der Ansicht, in allen Plänen im selben Maßstab.</param>
/// <param name="Marken">Die Tage oder Wünsche.</param>
public sealed record Verstosszeile(string Mannschaft, int Anzahl, double Balken, IReadOnlyList<Verstossmarke> Marken);
