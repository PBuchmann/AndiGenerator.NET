// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Was die Rechenkerne in der letzten Minute getan haben (Seite „Ihr Plan“, solange gerechnet wird).</summary>
/// <param name="Kerne">Je Rechenkern die Abstände seiner Pläne zum besten, alt nach neu: 0 = so gut wie der beste, 1 = doppelt so schwer; <c>NaN</c> = keiner.</param>
/// <param name="Alter">Wie lange jede Messung her ist, in Sekunden.</param>
/// <param name="Dauer">So viele Sekunden zeigt das Bild.</param>
/// <param name="Text">Die Zahlen dazu, z. B. „16 Kerne · 48,3 Mio. Pläne geprüft, 412.000 je Sekunde · 211 Anläufe“.</param>
public sealed record Suchspurbild(IReadOnlyList<IReadOnlyList<double>> Kerne, IReadOnlyList<double> Alter, double Dauer, string Text)
{
    /// <summary>Wie hoch ein Abstand steht (0 bis 1): Die Skala ist logarithmisch, denn die Anläufe beginnen weit oben, und spannend ist es unten.</summary>
    /// <param name="abstand">Der Abstand.</param>
    /// <returns>Die Höhe; 1 ist das Zehnfache des besten Plans oder mehr.</returns>
    public static double Hoehe(double abstand) => Math.Clamp(Math.Log10(1 + (100 * Math.Max(0, abstand))) / 3, 0, 1);
}
