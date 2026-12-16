// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>
/// Was ein Plan zur Wahl im normalen Modus zuerst erfüllt (Peter, 16.12.2026: „verschiedene Optimierungsziele – der Klassenleiter
/// soll wählen“). Die Reihenfolge ist der Vorrang, wenn zwei Pläne fast gleich sind (<see cref="Planauswahl"/>).
/// </summary>
public enum Schwerpunkt
{
    /// <summary>Die Einteilung der Staffel: Pflicht, dann die Wünsche der Vereine (Koppeln, parallele Spiele …), dann der Feinschliff.</summary>
    Wuensche,

    /// <summary>3-Tage-Abstand und 2 Spiele pro Woche als Wunsch, die Wünsche der Vereine dahinter.</summary>
    WenigeDoppelbelastungen,

    /// <summary>Heim/Auswärts-Wechsel, lange Serien und Doppelbelastungen als Wunsch, gleichrangig mit den Wünschen der Vereine (Mittelweg).</summary>
    Ausgewogen,

    /// <summary>Nur die langen Heim- und Auswärtsserien als Wunsch (Mittelweg; nur bei der Wechselregel im Fenster).</summary>
    KeineLangenSerien,

    /// <summary>Heim/Auswärts-Wechsel, lange Serien und Doppelbelastungen als Wunsch, die Wünsche der Vereine dahinter.</summary>
    Wechsel,
}
