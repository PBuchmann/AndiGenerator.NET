// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>Was ein Lauf der <see cref="Variantensuche"/> tun soll.</summary>
/// <param name="Einteilung">Die Einteilung der Kriterien.</param>
/// <param name="Grenzen">Grenzen je Kriterium (jeder Verstoß darüber zählt wie ein harter Fehler).</param>
/// <param name="Weniger">Bei diesem Kriterium Schritt für Schritt weniger Verstöße versuchen, oder <c>null</c>.</param>
/// <param name="Start">Der Startplan, oder <c>null</c>.</param>
/// <param name="SchrankeA">Bewiesene Untergrenze der Stufe A, oder <c>null</c>.</param>
/// <param name="SchrankeB">Bewiesene Untergrenze der Stufe B, oder <c>null</c>.</param>
/// <param name="Dauer">Höchstens so lange.</param>
/// <param name="WeicheGrenzen">Weiche Grenzen je Kriterium (ohne Nachteil für A und B), oder <c>null</c>.</param>
/// <param name="Kette">Bei diesen Kriterien nacheinander weniger Verstöße versuchen (<see cref="Engine.Inseln.Kette"/>), oder <c>null</c>.</param>
public sealed record Suchauftrag(
    Stufeneinteilung Einteilung,
    IReadOnlyDictionary<Kostenkriterium, int> Grenzen,
    Kostenkriterium? Weniger,
    IReadOnlyList<Spiel>? Start,
    int? SchrankeA,
    int? SchrankeB,
    TimeSpan Dauer,
    IReadOnlyDictionary<Kostenkriterium, int>? WeicheGrenzen = null,
    IReadOnlyList<Kostenkriterium>? Kette = null)
{
    /// <summary>
    /// Holt einen Wert, der angibt, ob der Lauf nach dem Vorlauf einen ausgewogenen Plan sucht (<see cref="Engine.Inseln.Ausgleich"/>,
    /// Peter 29.11.2026: der normale Modus).
    /// </summary>
    public bool Ausgleich { get; init; }

    /// <summary>Holt die Kriterien, die beim Ausgleich von Anfang an mehr zählen (verringern in der Bewertung).</summary>
    public IReadOnlyList<Kostenkriterium> Bevorzugt { get; init; } = [];
}
