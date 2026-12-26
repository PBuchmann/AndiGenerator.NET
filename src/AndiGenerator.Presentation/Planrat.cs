// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Was mit einem Plan der Seite „Pläne zur Wahl“ jetzt zu tun ist (Farbe der Empfehlung).</summary>
public enum Planrat
{
    /// <summary>Weiterrechnen lassen.</summary>
    Warten,

    /// <summary>Er kann genommen werden; viel besser wird er wohl nicht mehr.</summary>
    Moeglich,

    /// <summary>Er ist fertig und kann genommen werden.</summary>
    Nehmen,
}
