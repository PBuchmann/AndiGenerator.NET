// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Ein Vorschlag, ein Kriterium eine Stufe wichtiger zu machen (Peter, 29.11.2026), aus der Rechnung von HiGHS „Pflicht + dieses
/// Kriterium“: ohne Nachteil (Pflicht und Wünsche zusammen werden nicht schlechter) oder mit Preis bei den übrigen Wünschen.
/// </summary>
/// <param name="OhneNachteil">Ob es ohne Nachteil geht (grüner Pfeil; das Programm verschiebt dann selbst).</param>
/// <param name="Text">Was es bringt und kostet, z. B. „Sperrtermine 18 → 8, dafür 12 parallele Spiele mehr“.</param>
public sealed record Verschiebevorschlag(bool OhneNachteil, string Text)
{
    /// <summary>Gets die Stufe, in die das Kriterium kommen soll (Pflicht; Kann-Kriterien auch Wunsch, Peter, 15.12.2026).</summary>
    public Stufe Ziel { get; init; } = Stufe.A;
}
