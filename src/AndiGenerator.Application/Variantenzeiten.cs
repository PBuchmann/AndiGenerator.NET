// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>Zeiten der <see cref="Variantensuche"/>.</summary>
/// <param name="Gesamt">So lange dauert die Suche insgesamt (mit HiGHS).</param>
/// <param name="HighsHoechstens">So lange rechnet HiGHS höchstens (meist früher fertig).</param>
/// <param name="Mindestens">So lange rechnen die Läufe mindestens, auch wenn HiGHS lange brauchte.</param>
/// <param name="Vorlauf">So lange rechnet ein Lauf, der weniger Verstöße versucht, zuerst wie die Basis.</param>
/// <param name="Schrittzeit">So lange darf ein Schritt dauern.</param>
/// <param name="Schritt">Anteil je Schritt.</param>
/// <param name="LaeufeHoechstens">Höchstens so viele Läufe gleichzeitig.</param>
/// <param name="Weiterrechnen">So lange rechnet ein einzelner Lauf von einem gewählten Plan aus (Grenze, Verschieben, Länger).</param>
public sealed record Variantenzeiten(TimeSpan Gesamt, TimeSpan HighsHoechstens, TimeSpan Mindestens, TimeSpan Vorlauf, TimeSpan Schrittzeit, double Schritt, int LaeufeHoechstens, TimeSpan Weiterrechnen)
{
    /// <summary>
    /// Holt so viel länger, wie die Suche höchstens von allein rechnet, solange sich Weiterrechnen nach der Empfehlung noch lohnt
    /// (Peter, 30.11.2026: auf langsameren Rechnern brach sie ab, obwohl der Plan kurz vorher noch besser wurde); 0 = nie.
    /// </summary>
    public TimeSpan Nachlauf { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Holt die Zeiten der Messung (Peter, 15.11.2026): 5 Minuten, Schritte von 5 % mit je bis zu 45 s.</summary>
    public static Variantenzeiten Standard { get; } = new(
        TimeSpan.FromMinutes(5),
        TimeSpan.FromSeconds(150),
        TimeSpan.FromSeconds(120),
        TimeSpan.FromSeconds(90),
        TimeSpan.FromSeconds(45),
        0.05,
        6,
        TimeSpan.FromSeconds(120));
}
