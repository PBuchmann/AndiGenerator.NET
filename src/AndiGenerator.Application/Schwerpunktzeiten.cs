// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>Zeiten der <see cref="Schwerpunktsuche"/>.</summary>
/// <param name="Rueckfrage">Nach so langer Rechnung hält die Suche an und fragt (Peter, 16.12.2026: höchstens 10 Minuten).</param>
/// <param name="Mindestens">So lange rechnet jeder Schwerpunkt mindestens, bevor er als ausgereizt oder überholt endet.</param>
/// <param name="Ruhe">Ohne Verbesserung so lange (und HiGHS fertig): Der Schwerpunkt ist ausgereizt.</param>
/// <param name="Ueberholt">So lange muss ein anderer Plan alles erreichen, bevor ein Schwerpunkt endet.</param>
public sealed record Schwerpunktzeiten(TimeSpan Rueckfrage, TimeSpan Mindestens, TimeSpan Ruhe, TimeSpan Ueberholt)
{
    /// <summary>Holt die Zeiten des normalen Modus.</summary>
    public static Schwerpunktzeiten Standard { get; } = new(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
}
