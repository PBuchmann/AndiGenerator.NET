// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Wie oft ein Ziel bei einer Mannschaft verfehlt wird (Tabelle der Seite „Ihr Plan“).</summary>
/// <param name="Art">Die Gruppe des Ziels (Farbton).</param>
/// <param name="Anzahl">Die Verstöße.</param>
/// <param name="Staerke">Wie dunkel das Kästchen ist: 0 kein Verstoß, 1 die am stärksten betroffene Mannschaft.</param>
/// <param name="Hinweis">Mannschaft, Ziel und Anzahl in Worten.</param>
public sealed record Zielzelle(Zielart Art, int Anzahl, double Staerke, string Hinweis)
{
    /// <summary>Holt die Zahl, oder einen Punkt, wenn es keinen Verstoß gibt.</summary>
    public string Text => Anzahl == 0 ? "·" : Anzahl.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
