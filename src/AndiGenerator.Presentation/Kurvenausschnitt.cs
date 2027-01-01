// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Was von der Kurve zu sehen ist.</summary>
/// <param name="Von">Ab dieser Rechenzeit.</param>
/// <param name="Oben">Der Wert am oberen Rand.</param>
/// <param name="Unten">Der Wert am unteren Rand.</param>
/// <param name="Mitte">Beim ganzen Verlauf die Mitte zwischen Plan und Grenze, von der aus die Skala nach beiden Seiten gestaucht ist, sonst <c>null</c>.</param>
/// <param name="Weite">So weit ist die Skala um die Mitte herum fast gleichmäßig.</param>
public sealed record Kurvenausschnitt(TimeSpan Von, double Oben, double Unten, double? Mitte = null, double Weite = 1)
{
    /// <summary>Wie hoch ein Wert steht.</summary>
    /// <param name="wert">Der Wert.</param>
    /// <returns>0 am unteren, 1 am oberen Rand; außerhalb darüber oder darunter.</returns>
    public double Hoehe(double wert) => (Gestaucht(wert) - Gestaucht(Unten)) / Math.Max(1e-9, Gestaucht(Oben) - Gestaucht(Unten));

    private double Gestaucht(double wert) => Mitte is { } m ? Math.Sign(wert - m) * Math.Log2(1 + (Math.Abs(wert - m) / Weite)) : wert;
}
