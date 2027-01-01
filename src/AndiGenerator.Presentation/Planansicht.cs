// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Was die Seite „Ihr Plan“ unter der Liste vom gewählten Plan zeigt.</summary>
public enum Planansicht
{
    /// <summary>Die Kurve mit Plan und bewiesener Grenze (nur beim jetzigen Lauf).</summary>
    Verlauf,

    /// <summary>Welche Mannschaft welches Ziel wie oft trifft.</summary>
    Mannschaften,

    /// <summary>Jedes Spiel an seinem Termin, Woche für Woche.</summary>
    Saison,

    /// <summary>Der Terminplan.</summary>
    Terminplan,

    /// <summary>Die Diagramme; ist ein Ziel gewählt, seine Verstöße.</summary>
    Diagramme,
}
