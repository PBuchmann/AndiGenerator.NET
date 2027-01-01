// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Ein Stand der Kurve: ab dieser Rechenzeit lagen Plan und Grenze so.</summary>
/// <param name="Zeit">Die Rechenzeit.</param>
/// <param name="Plan">Die Strafpunkte des Plans.</param>
/// <param name="Grenze">So viele hat bewiesen jeder Plan mindestens.</param>
/// <param name="Aenderung">Was der neue Plan geändert hat, z. B. „Lange Serien −2“; leer, wenn nur die Grenze gestiegen ist.</param>
public sealed record Kurvenstand(TimeSpan Zeit, double Plan, double Grenze, string Aenderung);
