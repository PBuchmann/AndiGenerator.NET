// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Inseln;

/// <summary>Ein Schritt der <see cref="Kette"/>: ein Kriterium, bei dem der Lauf weniger Verstöße versucht.</summary>
/// <param name="Kriterium">Das Kriterium.</param>
/// <param name="Start">Die Verstöße zu Beginn des Schritts, oder <c>null</c>, solange er nicht begonnen hat.</param>
/// <param name="Erreicht">Die zuletzt erreichte Grenze, oder <c>null</c>.</param>
/// <param name="NichtErreicht">Die Grenze, die nicht mehr gelang, oder <c>null</c>.</param>
/// <param name="Aktiv">Der Schritt läuft gerade.</param>
/// <param name="Fertig">Der Schritt ist abgeschlossen.</param>
/// <param name="Schritte">Die Schritte, z. B. „114 → 108 → 100 (nicht mehr)“.</param>
public sealed record Kettenschritt(Kostenkriterium Kriterium, int? Start, int? Erreicht, int? NichtErreicht, bool Aktiv, bool Fertig, string Schritte);
