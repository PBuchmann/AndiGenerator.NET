// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Bearbeitung einer Zeile der Qualitätsansicht.</summary>
/// <param name="Einstufen">Ordnet das Kriterium einer anderen Stufe zu.</param>
/// <param name="Hoch">Verschiebt nach oben; <c>null</c> = schon oben in der Stufe.</param>
/// <param name="Runter">Verschiebt nach unten; <c>null</c> = schon unten in der Stufe.</param>
/// <param name="GrenzeSetzen">Setzt die Grenze des Staffelleiters (<c>null</c> = keine); <c>null</c> = keine Grenze möglich.</param>
/// <param name="PunkteSetzen">Setzt die Punkte je Verstoß; <c>null</c> = hier zählt jeder gleich.</param>
/// <param name="Weglassen">Lässt das Kriterium nicht mehr zählen; <c>null</c> = nicht möglich.</param>
internal sealed record Zeilenbearbeitung(Action<Kostenkriterium, Stufe> Einstufen, Action? Hoch, Action? Runter, Action<Kostenkriterium, int?>? GrenzeSetzen = null, Action<Kostenkriterium, int>? PunkteSetzen = null, Action? Weglassen = null);
