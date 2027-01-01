// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace AndiGenerator.Presentation;

/// <summary>Ein Wert der Liste <see cref="Laufvergleich"/>.</summary>
/// <param name="Zahl">Die Zahl.</param>
/// <param name="Mehr">So viel mehr als beim gezeigten Plan (negativ: weniger, also besser).</param>
/// <param name="Bester">Ob kein Plan der Liste weniger hat und einer mehr.</param>
/// <param name="Bewiesen">Ob es bei diesem Plan bewiesen nicht besser geht.</param>
public sealed record Laufvergleichszelle(string Zahl, int Mehr, bool Bester, bool Bewiesen)
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Holt einen Wert, der angibt, ob er besser ist als der gezeigte Plan.</summary>
    public bool Besser => Mehr < 0;

    /// <summary>Holt einen Wert, der angibt, ob er schlechter ist als der gezeigte Plan.</summary>
    public bool Schlechter => Mehr > 0;

    /// <summary>Holt die Einzelheiten.</summary>
    public string Hinweis => string.Join(Environment.NewLine, new[]
    {
        Mehr switch
        {
            0 => string.Empty,
            < 0 => $"{(-Mehr).ToString("N0", Deutsch)} weniger als beim gewählten Plan",
            _ => $"{Mehr.ToString("N0", Deutsch)} mehr als beim gewählten Plan",
        },
        Bewiesen ? "Bewiesen: Besser geht es nicht, ohne dass ein wichtigeres Ziel schlechter wird." : string.Empty,
    }.Where(t => t.Length > 0));
}
