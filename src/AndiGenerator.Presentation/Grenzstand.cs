// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Presentation;

/// <summary>Was ab einer Rechenzeit bewiesen war.</summary>
/// <param name="Zeit">Die Rechenzeit.</param>
/// <param name="JeGruppe">Die Grenzen je Gruppe von Kriterien.</param>
/// <param name="Bewiesen">Kriterien, bei denen es bewiesen nicht besser geht als beim Plan dieser Zeit, und wie oft sie dort vorkamen.</param>
public sealed record Grenzstand(TimeSpan Zeit, IReadOnlyList<Gruppengrenze> JeGruppe, IReadOnlyDictionary<Kostenkriterium, int> Bewiesen);
