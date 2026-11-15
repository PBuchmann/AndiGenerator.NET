// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Engine.Schranke;

/// <summary>
/// Versuch (Peter, 07.11.2026): Szenario „A + Kriterium“ – ein B-Kriterium zusätzlich in Stufe A. HiGHS minimiert die Summe aller
/// A-Verstöße mit diesem Kriterium (wie Stufe A, wenn es dort stünde). Ist sie so groß wie die Grenze von A plus der Wert des
/// Kriteriums bei bestmöglichem A, wird A nicht schlechter: Der Plan mit Vorrang für das Kriterium ist dann schon der beste für die
/// neue Stufe A. Ist sie kleiner, tauscht die neue Stufe A Verstöße der alten gegen Verstöße des Kriteriums. Ohne Nachteil ist es
/// nur, wenn auch B zusammen nicht schlechter wird.
/// </summary>
/// <param name="Kriterium">Das B-Kriterium, das nach A käme.</param>
/// <param name="Name">Sein Name.</param>
/// <param name="Schranke">So viele Verstöße hat die neue Stufe A mindestens.</param>
/// <param name="Gefunden">So viele hat der beste gefundene Plan, oder <c>null</c>.</param>
/// <param name="Bewiesen">Die Grenze ist bewiesen (ein Plan erreicht sie).</param>
/// <param name="Ergebnis">Ob das Kriterium ohne Nachteil nach A kann.</param>
/// <param name="Vergleich">Grenze von A plus der Wert des Kriteriums bei bestmöglichem A, oder <c>null</c>, wenn nicht bekannt.</param>
/// <param name="Plan">Der beste gefundene Plan der neuen Stufe A (leer, wenn keiner).</param>
/// <param name="Sekunden">Rechenzeit.</param>
/// <param name="BDanach">
/// B-Verstöße zusammen (mit dem Kriterium) im Plan mit Vorrang für das Kriterium – so viele hätte B, wenn das Kriterium nach A
/// käme (gefunden, nicht bewiesen); <c>null</c>, wenn nicht bekannt.
/// </param>
/// <param name="BBestmoeglich">Die bewiesene Summe B bei der jetzigen Einteilung, oder <c>null</c>.</param>
public sealed record Szenario(Kostenkriterium Kriterium, string Name, int Schranke, int? Gefunden, bool Bewiesen, Szenarioergebnis Ergebnis, int? Vergleich, IReadOnlyList<Spiel> Plan, double Sekunden, int? BDanach = null, int? BBestmoeglich = null);
