// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Eine Spalte der Tabelle auf der Seite „Ihr Plan“: die Mannschaft und was sie zusammen trifft.</summary>
/// <param name="Kurz">Der Kurzname.</param>
/// <param name="Name">Der ganze Name.</param>
/// <param name="Anteile">Je Gruppe (Pflicht, Wünsche, Güte, Feinschliff) die gewichtete Last, gemessen an der am stärksten betroffenen Mannschaft (zusammen 0 bis 1).</param>
public sealed record Mannschaftskopf(string Kurz, string Name, IReadOnlyList<double> Anteile);
