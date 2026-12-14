// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>Welcher Lauf der <see cref="Variantensuche"/>.</summary>
public enum Laufart
{
    /// <summary>Die Einteilung der Staffel (mit den Wünschen, die frei nach A konnten): die Empfehlung.</summary>
    Basis,

    /// <summary>Ein Wunsch in der Pflicht, auf Kosten anderer Wünsche.</summary>
    Tausch,

    /// <summary>Bei einem Feinschliff-Kriterium Schritt für Schritt weniger Verstöße.</summary>
    Weniger,

    /// <summary>Ein einzelner Lauf von einem gewählten Plan aus.</summary>
    Auftrag,
}
