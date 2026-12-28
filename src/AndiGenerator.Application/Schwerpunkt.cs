// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>
/// Was ein Plan nach der Pflicht zuerst erfüllt. Der normale Modus rechnet nur <see cref="Wuensche"/> (Peter, 28.12.2026); die übrigen sind
/// für Planalternativen im Expertenmodus.
/// </summary>
public enum Schwerpunkt
{
    /// <summary>Die Einteilung der Staffel: Pflicht, dann die Wünsche der Vereine (Koppeln, parallele Spiele …), dann der Feinschliff.</summary>
    Wuensche,

    /// <summary>3-Tage-Abstand und 2 Spiele pro Woche als Wunsch, die Wünsche der Vereine dahinter.</summary>
    WenigeDoppelbelastungen,

    /// <summary>Heim/Auswärts-Wechsel, lange Serien und Doppelbelastungen als Wunsch, gleichrangig mit den Wünschen der Vereine (Mittelweg).</summary>
    Ausgewogen,

    /// <summary>Heim/Auswärts-Wechsel, lange Serien und Doppelbelastungen als Wunsch, die Wünsche der Vereine dahinter.</summary>
    Wechsel,
}
