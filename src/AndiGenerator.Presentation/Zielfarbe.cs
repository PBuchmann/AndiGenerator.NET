// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Welche Farbe ein Ziel hat, in der Tabelle und in der Kurve dieselbe: ein Farbton je Gruppe, eine Stufe je Ziel.</summary>
/// <param name="Art">Die Gruppe.</param>
/// <param name="Nummer">Das wievielte Ziel der Gruppe (ab 0).</param>
public readonly record struct Zielfarbe(Zielart Art, int Nummer);
