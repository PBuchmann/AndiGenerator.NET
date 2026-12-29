// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Eine farbige Schicht der Summenkurve: ein Ziel mit seinen Punkten zu jedem Stand.</summary>
/// <param name="Name">Der Name des Ziels.</param>
/// <param name="Gruppe">Der Name der Gruppe; leer beim Zuschlag für die Verteilung.</param>
/// <param name="Farbe">Die Farbe wie in der Tabelle.</param>
/// <param name="Werte">Die Punkte, gemessen an der Summe des ersten Plans (1 = alles).</param>
public sealed record Summenschicht(string Name, string Gruppe, Zielfarbe Farbe, IReadOnlyList<double> Werte);
