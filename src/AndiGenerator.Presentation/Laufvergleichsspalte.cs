// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.RegularExpressions;

namespace AndiGenerator.Presentation;

/// <summary>Ein Ziel in der Liste „Pläne im Vergleich“.</summary>
/// <param name="Name">Sein Name.</param>
/// <param name="Farbe">Seine Farbe wie in der Kurve.</param>
public sealed partial record Laufvergleichsspalte(string Name, Zielfarbe Farbe)
{
    /// <summary>Holt den Namen mit Trennstellen: Sonst bräche die schmale Spalte lange Wörter mittendrin um.</summary>
    public string Kopf => Fugen().Replace(Name, "-" + Environment.NewLine);

    [GeneratedRegex(@"(?<=\p{L}{5})(?=(koppel|spieltage|abstand|serien|wechsel|belegung)\b)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Fugen();
}
