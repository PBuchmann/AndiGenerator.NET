// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Eine Zeile der Vergleichstabelle „Pläne zur Wahl“: ein Kriterium, je Plan sein Wert.</summary>
/// <param name="Name">Das Kriterium in den Worten des Programms, z. B. „3-Tage-Abstand“.</param>
/// <param name="Erklaerung">Was es bedeutet (Tooltip).</param>
/// <param name="Unterzeile">Ob es ein Teil der Zeile darüber ist (eingerückt, kleiner).</param>
/// <param name="Werte">Je Plan der Wert, in der Reihenfolge der Spalten.</param>
/// <param name="Kriterium">Das Kriterium, oder <c>null</c> für Pflicht und Wünsche insgesamt.</param>
public sealed record Planvergleichszeile(string Name, string Erklaerung, bool Unterzeile, IReadOnlyList<Planvergleichswert> Werte, Kostenkriterium? Kriterium);
