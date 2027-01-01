// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Was von der Kurve zu sehen ist.</summary>
/// <param name="Von">Ab dieser Rechenzeit.</param>
/// <param name="Oben">Der Wert am oberen Rand.</param>
/// <param name="Unten">Der Wert am unteren Rand.</param>
public sealed record Kurvenausschnitt(TimeSpan Von, double Oben, double Unten)
{
    /// <summary>Wie hoch ein Wert steht.</summary>
    /// <param name="wert">Der Wert.</param>
    /// <returns>0 am unteren, 1 am oberen Rand; außerhalb darüber oder darunter.</returns>
    public double Hoehe(double wert) => (wert - Unten) / Math.Max(1e-9, Oben - Unten);
}
