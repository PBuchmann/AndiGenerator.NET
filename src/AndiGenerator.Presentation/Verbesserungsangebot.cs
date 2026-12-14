// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Was bei einem Kriterium noch ginge und was es kostet, in einem Satz, mit dem gerechneten Plan zum Ansehen.</summary>
/// <param name="Text">Z. B. „Bis 7-mal – dafür 1 × Spiel auf einem Sperrtermin mehr“.</param>
/// <param name="Punkt">Der gerechnete Plan.</param>
public sealed record Verbesserungsangebot(string Text, Sternpunkt Punkt)
{
    /// <summary>Holt den Preis in Worten (um gleich teure Angebote zusammenzufassen).</summary>
    public string Preis { get; init; } = string.Empty;
}
