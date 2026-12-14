// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Die Begründung eines Kriteriums: welcher Art und in Worten.</summary>
/// <param name="Art">Welcher Art.</param>
/// <param name="Text">In Worten, mit dem, was noch besser ginge.</param>
/// <param name="Untergrenze">Bewiesen: So viele Verstöße hat jeder Plan mindestens (für die Verlaufskurve), oder <c>null</c>.</param>
public sealed record Begruendung(Begruendungsart Art, string Text, int? Untergrenze = null);
