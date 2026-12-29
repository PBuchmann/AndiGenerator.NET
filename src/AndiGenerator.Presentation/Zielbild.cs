// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Alles, was die Seite „Ihr Plan“ zu den Zielen zeigt.</summary>
/// <param name="Gruppen">Die Ziele in ihren Gruppen.</param>
/// <param name="Mannschaften">Die Spalten.</param>
/// <param name="Summe">Die Kurve.</param>
public sealed record Zielbild(IReadOnlyList<Zielgruppe> Gruppen, IReadOnlyList<Mannschaftskopf> Mannschaften, Summenbild Summe);
