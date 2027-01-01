// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Presentation;

/// <summary>Ein Plan für die Liste <see cref="Laufvergleich"/>.</summary>
/// <param name="Name">Wie er heißt.</param>
/// <param name="Zusatz">Die Rechenzeit, und ob nach der Wertung des Meinl-Generators gerechnet wurde.</param>
/// <param name="OhneTermin">So viele Spiele haben keinen gültigen Termin.</param>
/// <param name="Merkmale">Die Verstöße je Kriterium.</param>
/// <param name="Bewiesen">Bei welchen Kriterien es bewiesen nicht besser geht.</param>
/// <param name="Lauf">Der gespeicherte Lauf, oder <c>null</c> beim jetzigen.</param>
public sealed record Vergleichsplan(string Name, string Zusatz, int OhneTermin, Planmerkmale Merkmale, IReadOnlyCollection<Kostenkriterium> Bewiesen, Laufplan? Lauf)
{
    /// <summary>Holt einen Wert, der angibt, ob er gerade entsteht.</summary>
    public bool Rechnet { get; init; }
}
