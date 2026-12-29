// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Was sich an einem Ziel geändert hat, seit die Vergrößerung beginnt.</summary>
/// <param name="Name">Der Name des Ziels.</param>
/// <param name="Farbe">Die Farbe wie in der Tabelle.</param>
/// <param name="Text">Die Anzahl vorher und jetzt, z. B. „19 → 13“.</param>
/// <param name="Besser">Ob es weniger geworden sind.</param>
public sealed record Feinaenderung(string Name, Zielfarbe Farbe, string Text, bool Besser);
