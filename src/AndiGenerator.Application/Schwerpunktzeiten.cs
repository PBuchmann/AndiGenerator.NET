// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>Zeiten der <see cref="Schwerpunktsuche"/>.</summary>
/// <param name="Rueckfrage">Nach so langer Rechnung hält die Suche an und fragt (Peter, 16.12.2026: höchstens 10 Minuten).</param>
/// <param name="Mindestens">So lange rechnet sie mindestens, bevor der Plan als ausgereizt gilt.</param>
/// <param name="Ruhe">Ohne Verbesserung so lange: Der Plan ist ausgereizt (doppelt so lange, solange der Löser rechnet).</param>
public sealed record Schwerpunktzeiten(TimeSpan Rueckfrage, TimeSpan Mindestens, TimeSpan Ruhe)
{
    /// <summary>
    /// Holt die Zeiten des normalen Modus. Ausgereizt ist ein Plan nach drei Minuten ohne Verbesserung, sechs, solange der Löser rechnet
    /// (28.12.2026, vorher zwei und vier: Ein Lauf hörte mit 15 langen Serien auf, drei andere kamen auf 5 bis 9).
    /// </summary>
    public static Schwerpunktzeiten Standard { get; } = new(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(3));

    /// <summary>Holt so viele Kerne, wie die Suche nutzt, oder <c>null</c> für alle (<c>andigen probelauf --kerne 4</c>).</summary>
    public int? Kerne { get; init; }
}
