// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace AndiGenerator.Presentation;

/// <summary>Wie oft ein Ziel bewiesen mindestens verfehlt wird, in jedem Plan mit bestmöglicher Pflicht.</summary>
/// <param name="Wert">Die Grenze, oder <c>null</c>, solange nichts bewiesen ist.</param>
public sealed record Laufvergleichsgrenze(int? Wert)
{
    /// <summary>Holt die Zahl; ein Strich, solange nichts bewiesen ist.</summary>
    public string Zahl => Wert?.ToString("N0", CultureInfo.GetCultureInfo("de-DE")) ?? "–";
}
