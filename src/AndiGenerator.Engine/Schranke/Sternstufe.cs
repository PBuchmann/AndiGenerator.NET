// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Schranke;

/// <summary>Wie viel die übrigen Kriterien in einer Rechnung des Sterns kosten dürfen (Muss bleibt immer geschützt).</summary>
public enum Sternstufe
{
    /// <summary>Nichts: kein anderes Kriterium schlechter als im Plan.</summary>
    OhneNachteil,

    /// <summary>Wenig: Soll zusammen +1, jedes Kann-Kriterium +10 % (mindestens +1).</summary>
    KleinerPreis,

    /// <summary>Mehr: Soll zusammen +3, jedes Kann-Kriterium +30 % (mindestens +2).</summary>
    GrosserPreis,

    /// <summary>Beliebig (nur möglichst wenig): das Ende der Achse.</summary>
    Bestenfalls,
}
