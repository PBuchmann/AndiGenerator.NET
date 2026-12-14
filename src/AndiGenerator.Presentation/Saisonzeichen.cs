// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Wie ein Verstoß in der Saisonmatrix erscheint.</summary>
public enum Saisonzeichen
{
    /// <summary>Farbiger Rahmen um das Spiel (Sperrtermin, Halle, …), Farbe nach Gewicht.</summary>
    Rahmen,

    /// <summary>Roter Strich unter dem Spiel (Heim und Auswärts nicht im Wechsel).</summary>
    Unterstrich,

    /// <summary>Violetter Punkt an der Ecke (zwei Spiele kurz nacheinander).</summary>
    Punkt,

    /// <summary>Gestrichelter Rahmen (zwei Spiele in einer Woche).</summary>
    Doppel,

    /// <summary>Schraffierte Wochen (zu lange Pause, zu wenige Spiele in einem Zeitraum).</summary>
    Luecke,

    /// <summary>Dreieck in der Ecke an Hin- und Rückspiel (Abstand weicht vom Mittel ab).</summary>
    Ecke,
}
