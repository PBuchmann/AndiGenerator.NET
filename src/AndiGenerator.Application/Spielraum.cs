// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>Wie weit sich ein Kriterium in einem Plan noch senken lässt, soweit bekannt (<see cref="Spielraumsuche"/>).</summary>
/// <param name="Kriterium">Das Kriterium.</param>
/// <param name="Jetzt">Die Verstöße im Plan.</param>
/// <param name="Moeglich">Die wenigsten, die ein gefundener Plan hat, ohne dass eine Pflicht schlechter wird.</param>
/// <param name="Runden">So oft wurde danach gesucht (0 = noch nicht geprüft).</param>
/// <param name="Plan">Der gefundene Plan, oder <c>null</c>, wenn es keinen mit weniger gibt.</param>
public sealed record Spielraum(Kostenkriterium Kriterium, int Jetzt, int Moeglich, int Runden, IReadOnlyList<Spiel>? Plan);
