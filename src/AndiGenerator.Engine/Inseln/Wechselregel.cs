// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Wie der Heim/Auswärts-Wechsel zählt (Peter, 14.12.2026): Einfache Klassen sollen streng 1:1 wechseln, Klassen mit vielen
/// Koppelterminen nur im Fenster von fünf Wochen. Es gilt immer genau eine Regel (<see cref="Kostenkriterium.WechselFenster"/>).
/// </summary>
public enum Wechselregel
{
    /// <summary>Das Programm wählt nach der Klasse (<see cref="Wechselregeln.Wirksam"/>).</summary>
    Automatisch,

    /// <summary>Streng 1:1: jedes zweite Spiel gleicher Art in Folge zählt, steigend (H H 1, H H H 3) – wie der Wechsel H/A.</summary>
    Streng,

    /// <summary>Im Fenster: je Kalenderwoche der Überschuss über 1 in fünf Wochen – für Klassen mit Koppelterminen.</summary>
    Fenster,
}
