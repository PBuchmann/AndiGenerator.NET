// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Wie weit ein Schritt im Fahrplan des normalen Modus ist.</summary>
public enum Schrittart
{
    /// <summary>Erledigt (Haken).</summary>
    Erledigt,

    /// <summary>Läuft jetzt (große Karte).</summary>
    Aktuell,

    /// <summary>Kommt als Nächstes.</summary>
    Naechster,

    /// <summary>Kommt später (oder ist nicht mehr drangekommen).</summary>
    Kommt,
}
