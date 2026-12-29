// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Summenkurve der Seite „Ihr Plan“ (Peter, 29.12.2026: „eine monoton sinkende Summen-Kurve, die aus den jeweils andern Kriterien
/// aufsummiert ist“): was noch offen ist, gewichtet wie in der Suche, je Ziel eine Schicht, die wichtigsten unten.
/// </summary>
/// <param name="Zeiten">Ab wann jeder Stand galt.</param>
/// <param name="Ende">Die Rechenzeit jetzt.</param>
/// <param name="Schichten">Die Schichten von unten nach oben.</param>
/// <param name="Titel">Was die Kurve zeigt.</param>
/// <param name="Stand">Der letzte Stand in Worten, z. B. „noch 67 % offen“.</param>
/// <param name="Oben">Die Beschriftung der Höhe des ersten Plans, z. B. „100 %“.</param>
public sealed record Summenbild(IReadOnlyList<TimeSpan> Zeiten, TimeSpan Ende, IReadOnlyList<Summenschicht> Schichten, string Titel, string Stand, string Oben);
