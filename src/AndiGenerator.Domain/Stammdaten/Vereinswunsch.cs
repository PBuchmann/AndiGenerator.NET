// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Domain.Stammdaten;

/// <summary>
/// Was sich eine Mannschaft für ihre Heimspiele und die einer anderen Mannschaft des Vereins wünscht (Peter, 25.12.2026; im Original
/// nicht vorhanden, click-TT <c>together</c> und <c>avoid</c>, benutzt im HTTV).
/// </summary>
public enum Vereinswunsch
{
    /// <summary>Kein Wunsch.</summary>
    Keiner,

    /// <summary>„Zusammen mit“: An jedem Heimtag der anderen Mannschaft hat auch diese ein Heimspiel.</summary>
    Zusammen,

    /// <summary>„Im Wechsel mit“: Beide haben nie am selben Tag Heimspiel; in derselben Staffel spielen sie nie am selben Tag, außer gegeneinander.</summary>
    ImWechsel,
}
