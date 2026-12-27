// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Inseln;

/// <summary>Ob nach den Preisen des Meinl-Generators gewertet wird (<see cref="Meinlwertung"/>) und wie enge Spiele zählen.</summary>
public enum Meinlwerte
{
    /// <summary>Nicht nach diesen Preisen.</summary>
    Nein,

    /// <summary>Höchstens ein Spiel je Woche (HTTV): Zwei Spiele in einer Woche kosten 7 bis 11 letzte Spieltage.</summary>
    JeWoche,

    /// <summary>Mindestabstand von 5 Tagen (BaTTV): Zwei zu enge Spiele kosten 1 bis 4 letzte Spieltage.</summary>
    Mindestabstand,
}
