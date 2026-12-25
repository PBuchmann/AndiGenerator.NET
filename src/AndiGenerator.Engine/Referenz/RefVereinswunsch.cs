// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;

namespace AndiGenerator.Engine.Referenz;

/// <summary>Ein Wunsch „zusammen mit“ oder „im Wechsel mit“ einer anderen Mannschaft des Vereins (nicht im Original).</summary>
internal sealed class RefVereinswunsch
{
    /// <summary>Holt die Art des Wunsches.</summary>
    public required Vereinswunsch Art { get; init; }

    /// <summary>Holt den Namen der anderen Mannschaft.</summary>
    public required string Name { get; init; }

    /// <summary>Holt die Art der anderen Mannschaft (Herren, Damen …).</summary>
    public required string Geschlecht { get; init; }

    /// <summary>Holt die Heimtage der anderen Mannschaft, wenn sie in einer anderen Staffel spielt; sortiert, jeder Tag einmal.</summary>
    public required IReadOnlyList<int> Heimtage { get; init; }

    /// <summary>Holt oder setzt die andere Mannschaft, wenn sie in derselben Staffel spielt; dann zählen ihre geplanten Spiele.</summary>
    public RefMannschaft? Partner { get; set; }
}
