// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Wie weit ein Tacho des normalen Modus ist (Peter, 23.11.2026: fertig und in Arbeit deutlich unterscheiden).</summary>
public enum Tachozustand
{
    /// <summary>Fertig: an diesem Gewicht arbeitet das Programm nicht mehr.</summary>
    Fertig,

    /// <summary>Daran arbeitet das Programm gerade.</summary>
    InArbeit,

    /// <summary>Kommt noch dran.</summary>
    KommtNoch,
}
