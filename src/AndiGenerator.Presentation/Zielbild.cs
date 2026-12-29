// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Alles, was die Seite „Ihr Plan“ zu den Zielen zeigt.</summary>
/// <param name="Gruppen">Die Ziele in ihren Gruppen.</param>
/// <param name="Mannschaften">Die Spalten.</param>
/// <param name="Summe">Die Kurve.</param>
/// <param name="Farben">Die Farbe jedes Ziels, für das Fenster hinter einem Klick.</param>
public sealed record Zielbild(IReadOnlyList<Zielgruppe> Gruppen, IReadOnlyList<Mannschaftskopf> Mannschaften, Summenbild Summe, IReadOnlyDictionary<Kostenkriterium, Zielfarbe> Farben);
