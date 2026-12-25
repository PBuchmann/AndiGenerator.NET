// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;

namespace AndiGenerator.Application;

/// <summary>Der Stand eines Schwerpunkts der <see cref="Schwerpunktsuche"/> (eine Kachel).</summary>
/// <param name="Schwerpunkt">Der Schwerpunkt.</param>
/// <param name="Plan">Sein bester Plan bis jetzt (leer, solange keiner).</param>
/// <param name="Merkmale">Dessen Kennzahlen, oder <c>null</c>.</param>
/// <param name="Zustand">Wie weit er ist.</param>
/// <param name="SeitVerbesserung">So lange ist der Plan nicht mehr besser geworden.</param>
/// <param name="SchrankeA">Bewiesene Untergrenze der Pflicht seiner Einteilung, oder <c>null</c>.</param>
/// <param name="SchrankeB">Bewiesene Untergrenze der Wünsche seiner Einteilung, oder <c>null</c>.</param>
/// <param name="WieBei">Bei <see cref="Schwerpunktzustand.Ueberholt"/>: der Plan, der alles erreicht.</param>
public sealed record Schwerpunktlauf(
    Schwerpunkt Schwerpunkt,
    IReadOnlyList<Spiel> Plan,
    Planmerkmale? Merkmale,
    Schwerpunktzustand Zustand,
    TimeSpan SeitVerbesserung,
    int? SchrankeA,
    int? SchrankeB,
    Schwerpunkt? WieBei)
{
    /// <summary>Holt die offenen Wünsche der Stufe B seiner Einteilung (dafür gilt <see cref="SchrankeB"/>).</summary>
    public int WuenscheVorn { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob der Löser noch rechnet (dann wartet die Suche doppelt so lange auf eine Verbesserung).</summary>
    public bool LoeserRechnet { get; init; }

    /// <summary>Holt, welche Mannschaft am schlechtesten wegkommt (<see cref="Mannschaftslast"/>), oder leer.</summary>
    public string Schlechteste { get; init; } = string.Empty;
}
