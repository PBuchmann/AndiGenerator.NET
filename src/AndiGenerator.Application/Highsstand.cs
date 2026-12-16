// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>Der Stand einer Rechnung von HiGHS in Phase 1 der <see cref="Variantensuche"/>.</summary>
/// <param name="Kriterium">Das B-Kriterium „als Pflicht“, oder <c>null</c> für die Einteilung der Staffel.</param>
/// <param name="Schritt">Woran HiGHS gerade rechnet.</param>
/// <param name="Anteil">Erledigter Anteil der Schritte (0 bis 1).</param>
/// <param name="Fertig">Die Rechnung ist zu Ende.</param>
/// <param name="SchrankeA">Bewiesene Untergrenze der Pflicht, oder <c>null</c>.</param>
/// <param name="SchrankeB">Bewiesene Untergrenze der Wünsche, oder <c>null</c>.</param>
/// <param name="Plan">Der letzte Plan von HiGHS (leer, solange keiner).</param>
public sealed record Highsstand(Kostenkriterium? Kriterium, string Schritt, double Anteil, bool Fertig, int? SchrankeA, int? SchrankeB, IReadOnlyList<Spiel> Plan)
{
    /// <summary>
    /// Gets <see cref="Stufe.A"/> bei der Rechnung „Pflicht + alle Kann-Kriterien, die so hoch wie möglich stehen sollen“
    /// (<see cref="Variantensuche.Hochstufbar"/>; dann ist <see cref="Kriterium"/> <c>null</c>); <c>null</c> bei den übrigen.
    /// </summary>
    public Stufe? Hoch { get; init; }
}
