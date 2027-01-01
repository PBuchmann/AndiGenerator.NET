// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>Was beim Nachoptimieren eines Plans gleich bleibt: die Staffel, wie die Suche die Ziele einteilt, und der Plan selbst.</summary>
/// <param name="Staffel">Die Staffel.</param>
/// <param name="Optionen">Die Optionen.</param>
/// <param name="Einteilung">Die Einteilung der Suche (<see cref="Schwerpunkte.Einteilung"/>).</param>
/// <param name="Vorgaben">Was die Suche nach den Wünschen und vor dem Feinschliff senkt.</param>
/// <param name="Plan">Der Plan, von dem aus es weitergeht.</param>
public sealed record Nachoptimierauftrag(Staffel Staffel, Berechnungsoptionen Optionen, Stufeneinteilung Einteilung, IReadOnlyCollection<Kostenkriterium> Vorgaben, IReadOnlyList<Spiel> Plan);
