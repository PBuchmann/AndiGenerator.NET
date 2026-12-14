// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Inseln;

/// <summary>Der Stand eines <see cref="Ausgleich"/>s für die Anzeige.</summary>
/// <param name="Begonnen">Ob der Ausgleich schon läuft (nach dem Vorlauf).</param>
/// <param name="Fertig">Ob nichts mehr geht.</param>
/// <param name="Aktuell">Das Kriterium, das gerade gedrückt wird, oder <c>null</c>.</param>
/// <param name="Grenze">Seine Grenze, oder <c>null</c>.</param>
/// <param name="Ausgereizt">Die Kriterien, bei denen nichts mehr geht, ohne dass ein anderes darüber steigt.</param>
/// <param name="Bevorzugt">Die Kriterien, die der Klassenleiter verringern wollte (zählen mehr).</param>
public sealed record Ausgleichsstand(bool Begonnen, bool Fertig, Kostenkriterium? Aktuell, int? Grenze, IReadOnlyList<Kostenkriterium> Ausgereizt, IReadOnlyList<Kostenkriterium> Bevorzugt);
