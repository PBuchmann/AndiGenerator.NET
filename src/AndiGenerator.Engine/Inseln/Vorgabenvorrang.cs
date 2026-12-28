// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Was in den Plänen zur Wahl vorgeht, wenn nach den Wünschen der Vereine der Mindestabstand und lange Heim-/Auswärtsserien
/// gegeneinander stehen (Peter, 24.12.2026: noch offen, deshalb zum Vergleichen wählbar mit <c>andigen vergleich</c>).
/// </summary>
public enum Vorgabenvorrang
{
    /// <summary>Beide zählen gleich viel (Standard).</summary>
    Gleich,

    /// <summary>Lange Serien gehen vor.</summary>
    Serien,

    /// <summary>Der Mindestabstand geht vor.</summary>
    Abstand,

    /// <summary>
    /// Lange Serien und zu enge Spiele gehen immer vor parallelen Spielen (Peter, 28.12.2026: beim „Guten Plan“ aller Verbände außer dem
    /// RTTVR; ihm sind die Wechsel mit den Nachbarmannschaften wichtig).
    /// </summary>
    VorParallelen,
}
