// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>Wie weit ein Schwerpunkt der <see cref="Schwerpunktsuche"/> ist.</summary>
public enum Schwerpunktzustand
{
    /// <summary>Er wartet auf den Grundplan (Pflicht und Wünsche der Einteilung der Staffel), von dem alle Schwerpunkte ausgehen.</summary>
    Wartet,

    /// <summary>Er rechnet noch.</summary>
    Rechnet,

    /// <summary>Er ist angehalten (Rückfrage nach der Rechenzeit).</summary>
    Angehalten,

    /// <summary>Er wurde eine Weile nicht mehr besser und HiGHS ist fertig.</summary>
    Ausgereizt,

    /// <summary>
    /// Ein anderer Plan erreichte eine Weile alles, was er erreicht – er rechnet nicht mehr. Zur Wahl steht er nur, wenn ihn am Ende
    /// kein anderer Plan mehr erreicht (<see cref="Schwerpunktstand.Auswahl"/>).
    /// </summary>
    Ueberholt,

    /// <summary>Beendet (Suche zu Ende).</summary>
    Beendet,
}
