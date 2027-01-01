// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>Der Plan einer <see cref="Schwerpunktsuche"/> mit seinen Kennzahlen.</summary>
/// <param name="Schwerpunkt">Der Schwerpunkt.</param>
/// <param name="Plan">Der beste Plan bis jetzt (leer, solange keiner).</param>
/// <param name="Merkmale">Dessen Kennzahlen, oder <c>null</c>.</param>
/// <param name="Zustand">Wie weit er ist.</param>
/// <param name="SeitVerbesserung">So lange ist der Plan nicht mehr besser geworden.</param>
/// <param name="SchrankeA">Bewiesene Untergrenze der Pflicht seiner Einteilung, oder <c>null</c>.</param>
/// <param name="SchrankeB">Bewiesene Untergrenze der Wünsche seiner Einteilung, oder <c>null</c>.</param>
public sealed record Schwerpunktlauf(
    Schwerpunkt Schwerpunkt,
    IReadOnlyList<Spiel> Plan,
    Planmerkmale? Merkmale,
    Schwerpunktzustand Zustand,
    TimeSpan SeitVerbesserung,
    int? SchrankeA,
    int? SchrankeB)
{
    /// <summary>Holt die offenen Wünsche der Stufe B seiner Einteilung (dafür gilt <see cref="SchrankeB"/>).</summary>
    public int WuenscheVorn { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob der Löser noch rechnet (dann wartet die Suche doppelt so lange auf eine Verbesserung).</summary>
    public bool LoeserRechnet { get; init; }

    /// <summary>
    /// Holt die Kriterien, bei denen es zusammen bewiesen nicht besser geht (<see cref="Engine.Schranke.Gruppenbeweis"/>): Kein Plan mit bestmöglicher
    /// Pflicht hat dort gewichtet weniger Verstöße. Leer, solange das nicht bewiesen ist.
    /// </summary>
    public IReadOnlyCollection<Kostenkriterium> Bewiesen { get; init; } = [];

    /// <summary>Holt die Grenzen, die bis jetzt bewiesen sind, je Gruppe von Kriterien (<see cref="Engine.Schranke.Gruppengrenze"/>).</summary>
    public IReadOnlyList<Engine.Schranke.Gruppengrenze> Grenzen { get; init; } = [];

    /// <summary>Holt, welche Mannschaft am schlechtesten wegkommt (<see cref="Mannschaftslast"/>), oder leer.</summary>
    public string Schlechteste { get; init; } = string.Empty;
}
