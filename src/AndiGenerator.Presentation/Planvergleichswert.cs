// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Ein Wert der Vergleichstabelle.</summary>
/// <param name="Text">Die Zahl, z. B. „12“, „–“ solange es keinen Plan gibt.</param>
/// <param name="Beste">Ob es der beste Wert der Zeile ist (hervorgehoben; nur, wenn sich die Pläne unterscheiden).</param>
public sealed record Planvergleichswert(string Text, bool Beste);
