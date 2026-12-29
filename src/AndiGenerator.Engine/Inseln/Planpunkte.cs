// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Inseln;

/// <summary>Was die Verstöße eines Plans zusammen wiegen, aufgeteilt auf Kriterien und Mannschaften.</summary>
/// <param name="JeKriterium">Die Punkte je Kriterium.</param>
/// <param name="Verteilung">Der Zuschlag für eine ungleiche Verteilung auf die Mannschaften.</param>
/// <param name="JeMannschaft">Je Mannschaft die Punkte ihrer Verstöße je Kriterium.</param>
public sealed record Planpunkte(IReadOnlyDictionary<Kostenkriterium, double> JeKriterium, double Verteilung, IReadOnlyList<IReadOnlyDictionary<Kostenkriterium, double>> JeMannschaft)
{
    /// <summary>Holt die Summe aller Punkte.</summary>
    public double Summe => JeKriterium.Values.Sum() + Verteilung;
}
