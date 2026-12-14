// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Warum ein Kriterium so viele Verstöße hat, wie es hat (Peter, 23.11.2026: jedes Kriterium begründen).</summary>
public enum Begruendungsart
{
    /// <summary>Von HiGHS bewiesen: weniger geht nicht (ohne Nachteil bei wichtigeren Kriterien).</summary>
    Bewiesen,

    /// <summary>Versucht: weniger ging nicht ohne Nachteil bei wichtigeren Kriterien (nicht bewiesen).</summary>
    Ausgeschoepft,

    /// <summary>Weniger ginge nur auf Kosten anderer Soll-Kriterien.</summary>
    Tausch,

    /// <summary>Noch nicht ausgeschöpft: Ein Versuch lohnt sich.</summary>
    Offen,
}
