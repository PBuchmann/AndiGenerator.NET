// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>Wie weit eine <see cref="Schwerpunktsuche"/> ist.</summary>
public enum Schwerpunktzustand
{
    /// <summary>Sie rechnet noch.</summary>
    Rechnet,

    /// <summary>Sie ist angehalten (Rückfrage nach der Rechenzeit).</summary>
    Angehalten,

    /// <summary>Der Plan wurde eine Weile nicht mehr besser.</summary>
    Ausgereizt,
}
