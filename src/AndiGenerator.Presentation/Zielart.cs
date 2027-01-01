// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Die vier Gruppen der Ziele in der Reihenfolge ihrer Wichtigkeit.</summary>
public enum Zielart
{
    /// <summary>Muss eingehalten werden.</summary>
    Pflicht,

    /// <summary>Wünsche der Vereine.</summary>
    Wunsch,

    /// <summary>Kommt gleich nach den Wünschen.</summary>
    Guete,

    /// <summary>Nur, wenn darüber nichts schlechter wird.</summary>
    Feinschliff,
}
