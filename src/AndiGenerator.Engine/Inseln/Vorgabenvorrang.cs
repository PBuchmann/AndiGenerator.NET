// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Inseln;

/// <summary>Was nach den Wünschen der Vereine vorgeht, wenn lange Serien, zu enge und parallele Spiele gegeneinander stehen.</summary>
public enum Vorgabenvorrang
{
    /// <summary>Sie werden gegeneinander abgewogen (<see cref="Stufeneinteilung.Vorgabengewicht"/>; Standard, RTTVR).</summary>
    Gleich,

    /// <summary>
    /// Lange Serien und zu enge Spiele gehen immer vor parallelen Spielen (Peter, 28.12.2026: beim „Besten Plan“ aller Verbände außer dem
    /// RTTVR; ihm sind die Wechsel mit den Nachbarmannschaften wichtig).
    /// </summary>
    VorParallelen,
}
