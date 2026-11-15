// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Referenz;

/// <summary>
/// Die Heimkoppel einer Mannschaft getrennt nach der Meldung in click-TT (Peter, 12.11.2026): „unbedingt“
/// (<c>coupleGame="hard"</c>, im Original hohe Priorität) und „wenn möglich“ (<c>soft</c>). Gezählt wie die Kostenart
/// Heimkoppel des Originals – je Runde höchstens (N − 1) / 4 Koppeln, „unbedingt“ zuerst –, aber je Art für sich: Ein erfüllter
/// Wunsch „wenn möglich“ gleicht keinen verfehlten „unbedingt“ aus.
/// </summary>
/// <param name="Hart">Verfehlte Koppeln „unbedingt“.</param>
/// <param name="Weich">Verfehlte Koppeln „wenn möglich“.</param>
/// <param name="SollHart">Gewünschte Koppeln „unbedingt“ (nach der Grenze je Runde).</param>
/// <param name="SollWeich">Gewünschte Koppeln „wenn möglich“ (nach der Grenze je Runde).</param>
public sealed record Koppelstand(int Hart, int Weich, int SollHart, int SollWeich)
{
    /// <summary>Holt einen leeren Stand (keine Koppelwünsche).</summary>
    public static Koppelstand Keiner { get; } = new(0, 0, 0, 0);
}
