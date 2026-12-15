// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>Die Einstellungen des <see cref="Grenzversuch"/> (Peter, 15.12.2026; mit <c>andigen ablauf</c> verglichen).</summary>
/// <param name="Schrittanteil">So viel weniger je Schritt (0,25: ein Viertel).</param>
/// <param name="Toleranz">So viel mehr Wunschverstöße sind ein kleiner Nachteil (0,10: 10 %).</param>
/// <param name="ToleranzMindestens">Mindestens so viele mehr sind erlaubt.</param>
/// <param name="Ruhe">So lange müssen Pflicht und Wünsche gleich bleiben, bevor der erste Schritt beginnt.</param>
/// <param name="Dauer">So lange bekommt ein Schritt höchstens.</param>
/// <param name="Mindestens">So lange rechnet ein Schritt mindestens, bevor er vorzeitig gelten darf.</param>
public sealed record Grenzeinstellungen(double Schrittanteil, double Toleranz, int ToleranzMindestens, TimeSpan Ruhe, TimeSpan Dauer, TimeSpan Mindestens)
{
    /// <summary>Gets die Einstellungen des Programms: ein Viertel, 10 %, mindestens 2, 30 s Ruhe, Schritte 10 bis 40 s.</summary>
    public static Grenzeinstellungen Standard { get; } = new(0.25, 0.10, 2, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(40), TimeSpan.FromSeconds(10));

    /// <summary>
    /// Gets frühestens dann beginnt der erste Schritt (Rechenzeit; 0 = sobald HiGHS fertig ist). Mit der geplanten Rechenzeit
    /// beginnt der Versuch erst nach der eigentlichen Suche, in einer Verlängerung (Peter, 15.12.2026: Highs12 – während der Suche
    /// kostete jeder Schritt mehr Wünsche, als er Doppelbelastungen sparte).
    /// </summary>
    public TimeSpan Beginn { get; init; }
}
