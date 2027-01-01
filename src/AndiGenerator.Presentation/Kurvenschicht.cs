// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace AndiGenerator.Presentation;

/// <summary>Eine Farbe zwischen Plan und Grenze: ein Ziel, bei dem vielleicht noch etwas geht.</summary>
/// <param name="Name">Der Name des Ziels.</param>
/// <param name="Gruppe">Der Name der Gruppe; leer beim Zuschlag für die Verteilung.</param>
/// <param name="Farbe">Die Farbe wie in der Tabelle.</param>
/// <param name="Plan">Wie oft der jetzige Plan es verfehlt.</param>
/// <param name="Grenze">Wie oft es bewiesen mindestens verfehlt wird; 0, solange nichts bewiesen ist.</param>
/// <param name="Gemeinsam">Ob die Grenze nur für mehrere Ziele zusammen bewiesen ist.</param>
public sealed record Kurvenschicht(string Name, string Gruppe, Zielfarbe Farbe, int Plan, int Grenze, bool Gemeinsam)
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Holt, wie oft der Plan es verfehlt, als Text; leer, wo es nichts zu zählen gibt.</summary>
    public string Zahl => Plan > 0 ? Plan.ToString("N0", Deutsch) : string.Empty;

    /// <summary>Holt, wie weit es noch gehen kann, z. B. „höchstens 2 weniger“; leer, solange dazu nichts bewiesen ist.</summary>
    public string Spielraum
    {
        get
        {
            if (Plan == 0 || Grenze == 0)
            {
                return string.Empty;
            }

            string etwa = Gemeinsam ? "etwa " : string.Empty;
            return string.Create(Deutsch, $"höchstens {etwa}{Math.Max(0, Plan - Grenze):N0} weniger");
        }
    }
}
