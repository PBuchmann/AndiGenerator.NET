// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Einer der Beteiligten an der Suche im Leitstand.</summary>
/// <param name="Name">Z. B. „Abkühlsuche“.</param>
/// <param name="Aufgabe">Was er tut, in einem Satz.</param>
/// <param name="Zustand">Womit er gerade beschäftigt ist.</param>
/// <param name="Funde">So oft kam der neue beste Plan von ihm.</param>
/// <param name="Rechnet">Ob er gerade rechnet.</param>
public sealed record Sucherzeile(string Name, string Aufgabe, string Zustand, string Funde, bool Rechnet);
