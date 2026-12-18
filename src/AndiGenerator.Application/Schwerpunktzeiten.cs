// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>Zeiten der <see cref="Schwerpunktsuche"/>.</summary>
/// <param name="Rueckfrage">Nach so langer Rechnung hält die Suche an und fragt (Peter, 16.12.2026: höchstens 10 Minuten).</param>
/// <param name="Mindestens">So lange rechnet jeder Schwerpunkt nach dem Grundplan mindestens, bevor er als ausgereizt oder überholt endet.</param>
/// <param name="Ruhe">Ohne Verbesserung so lange: Der Schwerpunkt ist ausgereizt.</param>
/// <param name="Ueberholt">So lange muss ein anderer Plan alles erreichen, bevor ein Schwerpunkt endet.</param>
/// <param name="GrundHoechstens">
/// So lange rechnet der Grundplan höchstens allein; die Schwerpunkte beginnen früher, sobald HiGHS die Pflicht bewiesen hat.
/// </param>
/// <param name="GrundRuhe">Ist HiGHS fertig und wird der Grundplan so lange nicht besser, beginnen die Schwerpunkte (auch ohne Beweis).</param>
/// <param name="Spaetestens">
/// Ein Schwerpunkt, der sich noch nicht vom Grundplan wegbewegt hat (Stufe A oder B nicht besser), wird erst so lange nach dem
/// Grundplan beurteilt.
/// </param>
public sealed record Schwerpunktzeiten(TimeSpan Rueckfrage, TimeSpan Mindestens, TimeSpan Ruhe, TimeSpan Ueberholt, TimeSpan GrundHoechstens, TimeSpan GrundRuhe, TimeSpan Spaetestens)
{
    /// <summary>
    /// Holt so viele Kerne, wie die Suche annimmt, oder <c>null</c> für die des Rechners (zum Prüfen, wie es sich auf schwächeren
    /// Rechnern anfühlt: <c>andigen schwerpunkte --kerne 4</c>). Die Schwerpunkte teilen sich die Kerne.
    /// </summary>
    public int? Kerne { get; init; }

    /// <summary>
    /// Holt die Zeiten des normalen Modus. Beurteilt wird frühestens vier Minuten nach dem Grundplan (Peter, 17.12.2026: in der
    /// Verbandsoberliga fiel „Heim und Auswärts im Wechsel“ nach zwei Minuten mit kaum verändertem Plan weg). Der Grundplan
    /// rechnet höchstens 90 Sekunden allein, damit nach spätestens fünf Minuten alle Alternativen dastehen (Peter, 18.12.2026).
    /// </summary>
    public static Schwerpunktzeiten Standard { get; } = new(
        TimeSpan.FromMinutes(10),
        TimeSpan.FromMinutes(4),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(1),
        TimeSpan.FromSeconds(90),
        TimeSpan.FromSeconds(60),
        TimeSpan.FromMinutes(4));
}
