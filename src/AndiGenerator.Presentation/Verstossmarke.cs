// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Eine Marke in der Aufstellung eines Kriteriums: ein Tag, ein Wunsch oder ein Teil der Summe.</summary>
/// <param name="Text">Kurz, z. B. „Sa 14.11.“ oder „Parallele Spiele 13“.</param>
/// <param name="Hinweis">Die Einzelheiten beim Überfahren mit der Maus.</param>
/// <param name="Erfuellt">Ob es ein erfüllter Wunsch ist (grün), sonst ein Verstoß (in der Farbe seines Ziels).</param>
/// <param name="Farbe">Die Farbe des Ziels.</param>
public sealed record Verstossmarke(string Text, string Hinweis, bool Erfuellt, Zielfarbe Farbe);
