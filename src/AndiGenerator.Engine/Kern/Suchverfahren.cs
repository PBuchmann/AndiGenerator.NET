// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Kern;

/// <summary>Wie die <see cref="Abkuehlsuche"/> ihre Anläufe beginnt und Koppeln verlegt.</summary>
public enum Suchverfahren
{
    /// <summary>
    /// Wie im Programm: das neue nach der Wertung des Meinl-Generators, sonst das alte. Dort war das neue in vier von fünf Paaren besser, beim
    /// „Guten Plan“ in der Verbandsoberliga schlechter (29.12.2026, zwei Kerne, 4,5 Minuten, je ein bis zwei Läufe).
    /// </summary>
    Programm,

    /// <summary>Das von vor dem 29.12.2026.</summary>
    Alt,

    /// <summary>Wärmerer Anfang, schwerere Pflicht nach der Wertung des Meinl-Generators, Koppeln werden als Paar verlegt.</summary>
    Neu,
}
