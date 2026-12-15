// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>Ein Schritt des <see cref="Grenzversuch"/>: die Grenzen, die jetzt gelten sollen, und was dazu zu tun ist.</summary>
/// <param name="Grenzen">Die Grenzen des Versuchs (alle übrigen Kriterien des Versuchs ohne Grenze).</param>
/// <param name="Zurueck">Ein Plan, von dem die Suche weiterrechnen soll (nach einem gescheiterten Schritt), oder <c>null</c>.</param>
/// <param name="Meldung">Was das Programm tut, für den Klassenleiter.</param>
public sealed record Grenzschritt(IReadOnlyDictionary<Kostenkriterium, int> Grenzen, IReadOnlyList<Spiel>? Zurueck, string Meldung);
