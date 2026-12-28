// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>Zeiten der <see cref="Schwerpunktsuche"/>.</summary>
/// <param name="Rueckfrage">Nach so langer Rechnung hält die Suche an und fragt (Peter, 16.12.2026: höchstens 10 Minuten).</param>
/// <param name="Mindestens">So lange rechnet jeder Schwerpunkt nach dem Grundplan mindestens, bevor er als ausgereizt oder überholt endet.</param>
/// <param name="Ruhe">Ohne Verbesserung so lange: Der Schwerpunkt ist ausgereizt.</param>
/// <param name="Ueberholt">So lange muss ein anderer Plan alles erreichen, bevor ein Schwerpunkt endet.</param>
/// <param name="GrundHoechstens">So lange rechnet der Grundplan höchstens (mit allen Kernen).</param>
/// <param name="GrundRuhe">Ist HiGHS fertig und wird der Grundplan so lange nicht besser, beginnen die Schwerpunkte.</param>
/// <param name="Spaetestens">
/// Ein Schwerpunkt, der sich noch nicht vom Grundplan wegbewegt hat (Stufe A oder B nicht besser), wird erst so lange nach dem
/// Grundplan beurteilt.
/// </param>
public sealed record Schwerpunktzeiten(TimeSpan Rueckfrage, TimeSpan Mindestens, TimeSpan Ruhe, TimeSpan Ueberholt, TimeSpan GrundHoechstens, TimeSpan GrundRuhe, TimeSpan Spaetestens)
{
    /// <summary>
    /// Holt so viele Kerne, wie die Suche annimmt, oder <c>null</c> für die des Rechners (zum Prüfen, wie es sich auf schwächeren
    /// Rechnern anfühlt: <c>andigen schwerpunkte --kerne 4</c>). Je vier Kerne rechnet ein Schwerpunkt, die übrigen warten.
    /// </summary>
    public int? Kerne { get; init; }

    /// <summary>
    /// Holt, wie lange der Grundplan nach Pflicht und Wünschen höchstens noch allein Wechsel und Pausen senkt, bevor die übrigen
    /// beginnen (Peter, 23.12.2026: Sie nahmen ihm die Rechenzeit, der Wechsel blieb bei 46 bis 68 stehen).
    /// </summary>
    public TimeSpan Vorlauf { get; init; } = TimeSpan.FromMinutes(3);

    /// <summary>Holt, nach welcher Zeit ohne Verbesserung der Vorlauf früher endet.</summary>
    public TimeSpan VorlaufRuhe { get; init; } = TimeSpan.FromSeconds(45);

    /// <summary>
    /// Holt die Zeiten des normalen Modus. Beurteilt wird frühestens vier Minuten nach dem Grundplan (Peter, 17.12.2026: in der
    /// Verbandsoberliga fiel „Heim und Auswärts im Wechsel“ nach zwei Minuten mit kaum verändertem Plan weg). Ausgereizt ist ein Plan
    /// nach drei Minuten ohne Verbesserung, sechs, solange der Löser rechnet (28.12.2026, vorher zwei und vier: Ein Lauf hörte mit 15 langen
    /// Serien auf, drei andere kamen auf 5 bis 9).
    /// </summary>
    public static Schwerpunktzeiten Standard { get; } = new(
        TimeSpan.FromMinutes(10),
        TimeSpan.FromMinutes(4),
        TimeSpan.FromMinutes(3),
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(4),
        TimeSpan.FromSeconds(60),
        TimeSpan.FromMinutes(4));
}
