// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Was die Seite „Ihr Plan“ unter der Liste vom gewählten Plan zeigt.</summary>
public enum Planansicht
{
    /// <summary>Die Kurve des jetzigen Laufs mit Plan und bewiesener Grenze.</summary>
    Verlauf,

    /// <summary>Welche Mannschaft welches Ziel wie oft trifft.</summary>
    Mannschaften,

    /// <summary>Dasselbe, dazu bei jedem Ziel „Weniger davon“ und „Halten“.</summary>
    Nachoptimieren,

    /// <summary>Der Terminplan.</summary>
    Terminplan,

    /// <summary>Die Diagramme; ist ein Ziel gewählt, seine Verstöße.</summary>
    Diagramme,
}
