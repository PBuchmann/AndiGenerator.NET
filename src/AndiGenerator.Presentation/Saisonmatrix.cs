// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Saisonmatrix (Peter, 28.11.2026): jede Mannschaft eine Zeile über die Wochen der Saison, jedes Spiel an seinem Termin
/// (Heim dunkel, Auswärts hell) und jeder Verstoß an den Spielen, die ihn verursachen.
/// </summary>
/// <param name="Wochen">Die Montage der Wochen (Spalten).</param>
/// <param name="Zeilen">Je Mannschaft eine Zeile.</param>
/// <param name="Arten">
/// Die Arten von Verstößen mit Anzahl – auch die, die an keinem Termin hängen (<see cref="Saisonart.OhneTermin"/>), damit
/// die Schalter zu den Tachos passen.
/// </param>
public sealed record Saisonmatrix(
    IReadOnlyList<DateOnly> Wochen,
    IReadOnlyList<Saisonzeile> Zeilen,
    IReadOnlyList<Saisonart> Arten);
