// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Was über ein Gewicht bewiesen ist (Peter, 23.11.2026: deutlich zeigen, was schon bewiesen ist).</summary>
public enum Beweisstand
{
    /// <summary>Bewiesen: besser geht es nicht.</summary>
    Bewiesen,

    /// <summary>HiGHS prüft gerade, wie viele Verstöße unvermeidbar sind.</summary>
    WirdGeprueft,

    /// <summary>HiGHS ist fertig, hat aber nicht bewiesen, dass es nicht besser geht.</summary>
    NichtBewiesen,

    /// <summary>Für dieses Gewicht rechnet HiGHS keine Grenze (Kann-Kriterien).</summary>
    NichtBeweisbar,
}
