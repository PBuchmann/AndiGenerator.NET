// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Was HiGHS über den Plan weiß, für die Begründung der Kriterien.</summary>
/// <param name="SummeA">Muss-Verstöße des Plans.</param>
/// <param name="SummeB">Soll-Verstöße des Plans.</param>
/// <param name="UntenA">Bewiesene Untergrenze der Muss-Verstöße, oder <c>null</c>.</param>
/// <param name="UntenB">Bewiesene Untergrenze der Soll-Verstöße (bei bestmöglichen Muss-Kriterien), oder <c>null</c>.</param>
/// <param name="UntenMitMuss">
/// Je Soll-Kriterium die bewiesene Untergrenze von „Muss-Verstöße plus dieses Kriterium“ (HiGHS rechnet das Kriterium dafür wie
/// ein Muss-Kriterium).
/// </param>
/// <param name="Tausch">Soll-Kriterien, die sich nur gegen andere Soll-Kriterien verbessern lassen.</param>
public sealed record Begruendungslage(
    int SummeA,
    int SummeB,
    int? UntenA,
    int? UntenB,
    IReadOnlyDictionary<Kostenkriterium, int> UntenMitMuss,
    IReadOnlyCollection<Kostenkriterium> Tausch);
