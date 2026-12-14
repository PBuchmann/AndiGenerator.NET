// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Ein Versuch, ein Kriterium zu verbessern (beim Rechnen in der Kette oder beim Nachoptimieren).</summary>
/// <param name="Vorher">Verstöße vorher.</param>
/// <param name="Nachher">Verstöße danach.</param>
/// <param name="BeimRechnen">Der Versuch war ein Schritt der Kette beim Rechnen.</param>
public sealed record Nachoptimierversuch(int Vorher, int Nachher, bool BeimRechnen);
