// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Ein Spiel einer Mannschaft in der Saisonmatrix.</summary>
/// <param name="Zeitpunkt">Der Termin.</param>
/// <param name="Heim">Heimspiel der Mannschaft.</param>
/// <param name="Gegner">Der Gegner.</param>
/// <param name="Kuerzel">Kurzname des Gegners (drei, vier Buchstaben).</param>
/// <param name="Unterstrichen">Heim und Auswärts wechseln an diesem Spiel nicht (sichtbar gemacht).</param>
public sealed record Saisonspiel(DateTime Zeitpunkt, bool Heim, string Gegner, string Kuerzel, bool Unterstrichen);
