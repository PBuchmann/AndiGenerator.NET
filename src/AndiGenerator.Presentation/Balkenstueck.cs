// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Ein Stück des Balkens einer Mannschaft im Fenster hinter einem Klick: ein Ziel.</summary>
/// <param name="Farbe">Die Farbe des Ziels, wie auf der Seite „Ihr Plan“.</param>
/// <param name="Breite">Die Länge in Einheiten der Ansicht.</param>
public sealed record Balkenstueck(Zielfarbe Farbe, double Breite);
