// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Ein konkretes Problem eines Plans für den Klassenleiter (Peter, 17.11.2026), z. B. „2 × Halle überbelegt“ – mit seinem
/// Gewicht (Muss, Soll, Kann) für die Farbe des Punkts davor.
/// </summary>
/// <param name="Text">Das Problem mit Anzahl.</param>
/// <param name="Stufe">Wie wichtig es ist (Muss, Soll, Kann).</param>
public sealed record Normalpunkt(string Text, Stufe Stufe)
{
    /// <summary>Holt das Gewicht in einem Wort („Muss“, „Soll“, „Kann“).</summary>
    public string Gewicht => Kriteriumserklaerung.Gewicht(Stufe);

    /// <summary>Holt einen Wert, der angibt, ob es ein Muss-Kriterium ist.</summary>
    public bool IstSchwer => Stufe == Stufe.A;

    /// <summary>Holt einen Wert, der angibt, ob das Problem mittel wiegt.</summary>
    public bool IstMittel => Stufe == Stufe.B;
}
