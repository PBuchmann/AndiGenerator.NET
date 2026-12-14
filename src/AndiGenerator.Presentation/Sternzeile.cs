// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Eine Zeile zum gewählten Punkt im Stern: ein Kriterium vorher und nachher.</summary>
/// <param name="Gewicht">Muss, Soll oder Kann.</param>
/// <param name="Name">Der Name des Kriteriums.</param>
/// <param name="Werte">„vorher → nachher“ oder der Wert, wenn er gleich bleibt.</param>
/// <param name="Unterschied">„−4“, „+2“, „±0“ oder „geschützt“.</param>
/// <param name="Besser">Weniger Verstöße (grün).</param>
/// <param name="Schlechter">Mehr Verstöße (orange).</param>
/// <param name="IstAchse">Das Kriterium des Punkts (hervorgehoben).</param>
public sealed record Sternzeile(Stufe Gewicht, string Name, string Werte, string Unterschied, bool Besser, bool Schlechter, bool IstAchse)
{
    /// <summary>Holt das Gewicht in einem Wort in Großbuchstaben.</summary>
    public string GewichtText => Gewicht switch
    {
        Stufe.A => "PFLICHT",
        Stufe.B => "WUNSCH",
        _ => "FEINSCHLIFF",
    };
}
