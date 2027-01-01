// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Engine.Schranke;

/// <summary>Ein Kriterium, dessen Grenze angehoben werden soll.</summary>
/// <param name="Kriterium">Das Kriterium.</param>
/// <param name="Art">Für welche Pläne die Grenze dann gilt.</param>
/// <param name="Fest">Was dabei festgehalten ist: je Gruppe von Kriterien mit ihren Gewichten, wie viel sie höchstens zusammen wiegen.</param>
internal sealed record Grenzaufgabe(Kostenkriterium Kriterium, Grenzart Art, IReadOnlyList<(IReadOnlyDictionary<Kostenkriterium, int> Gewichte, int Hoechstens)> Fest);
