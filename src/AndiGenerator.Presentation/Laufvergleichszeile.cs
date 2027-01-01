// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Presentation;

/// <summary>Ein Plan in der Liste „Pläne im Vergleich“.</summary>
/// <param name="Name">„Dieser Lauf“ oder der Name des früheren.</param>
/// <param name="Zusatz">Wie lange er gerechnet hat und nach welcher Wertung.</param>
/// <param name="Gezeigt">Ob die Seite gerade diesen Plan zeigt.</param>
/// <param name="Zellen">Je Ziel, wie oft er es verfehlt.</param>
/// <param name="Lauf">Der gespeicherte Lauf, oder <c>null</c> beim jetzigen.</param>
public sealed record Laufvergleichszeile(string Name, string Zusatz, bool Gezeigt, IReadOnlyList<Laufvergleichszelle> Zellen, Laufplan? Lauf)
{
    /// <summary>Holt einen Wert, der angibt, ob er sich löschen lässt.</summary>
    public bool IstFrueher => Lauf is not null;
}
