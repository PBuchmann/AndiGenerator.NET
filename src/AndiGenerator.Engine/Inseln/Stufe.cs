// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Inseln;

/// <summary>Stufe eines Kriteriums: A Pflicht, B Wünsche der Vereine, C Güte, D Feinschliff. Eine höhere geht immer vor.</summary>
public enum Stufe
{
    /// <summary>Stufe A: Kollisionen werden zuerst herausgedrängt.</summary>
    A,

    /// <summary>Stufe B: danach.</summary>
    B,

    /// <summary>Stufe C: nach den Wünschen; ohne Stufe D (<see cref="Stufeneinteilung.Guete"/>) alles Übrige.</summary>
    C,

    /// <summary>
    /// Stufe D (Peter, 28.12.2026): der Feinschliff, wenn eine Einteilung ihn von der Güte trennt (<see cref="Stufeneinteilung.VierStufen"/>).
    /// In den Listen und beim Zählen gehört er weiter zu C.
    /// </summary>
    D,
}
