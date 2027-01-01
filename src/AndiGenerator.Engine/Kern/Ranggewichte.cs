// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Kern;

/// <summary>Was ein Verstoß nach dem Rang seines Kriteriums wiegt; im Feinschliff wiegt er 1 bis 6.</summary>
/// <param name="Pflicht">Ein Verstoß gegen die Pflicht.</param>
/// <param name="Wunsch">Ein offener Wunsch.</param>
/// <param name="Vorgabe">Ein Verstoß gegen die wichtigste Vorgabe (Güte).</param>
/// <param name="VorgabeMindestens">
/// So viel wiegt eine Vorgabe mindestens. Sonst gilt das Verhältnis der Suche (parallele Spiele 1 zu 50 gegen lange Serien): Viele parallele
/// Spiele verdeckten sonst, dass Serien und enge Spiele weniger werden.
/// </param>
public sealed record Ranggewichte(int Pflicht, int Wunsch, int Vorgabe, int VorgabeMindestens)
{
    /// <summary>Holt die Gewichte für die Belastung der Mannschaften: Auch viel Kleines zusammen fällt auf.</summary>
    public static Ranggewichte Belastung { get; } = new(600, 120, 60, 8);

    /// <summary>
    /// Holt die Gewichte für die Kurve (01.01.2027): Wie in der Suche geht das Wichtigere immer vor, sonst stiege sie, wenn eine Koppel zwölf
    /// lange Serien kostet. So schwer darf es sein, weil in der Kurve wegfällt, was bewiesen nicht besser geht.
    /// </summary>
    public static Ranggewichte Streng { get; } = new(12_000, 2_500, 120, 40);
}
