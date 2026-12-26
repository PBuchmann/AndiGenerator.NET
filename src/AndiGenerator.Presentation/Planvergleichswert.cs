// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Ein Wert der Vergleichstabelle; ein Klick zeigt das Diagramm des Kriteriums für alle Pläne (Peter, 17.12.2026).</summary>
/// <param name="Text">Die Zahl, z. B. „12“, „–“ solange es keinen Plan gibt.</param>
/// <param name="Beste">Ob es der beste Wert der Zeile ist (hervorgehoben; nur, wenn sich die Pläne unterscheiden).</param>
/// <param name="Schwerpunkt">Der Plan (die Spalte).</param>
/// <param name="Kriterium">Das Kriterium der Zeile, oder <c>null</c> für Pflicht und Wünsche insgesamt.</param>
public sealed record Planvergleichswert(string Text, bool Beste, Schwerpunkt Schwerpunkt, Kostenkriterium? Kriterium)
{
    /// <summary>Holt einen Wert, der angibt, ob es zum Kriterium ein Diagramm gibt (dann ist der Wert anklickbar).</summary>
    public bool HatDiagramm { get; init; }

    /// <summary>Holt die Kriterien, die in der Zahl stecken (bei Pflicht und Wünschen insgesamt mehrere).</summary>
    public IReadOnlyList<Kostenkriterium> Kriterien { get; init; } = [];

    /// <summary>Holt den Namen der Zeile.</summary>
    public string Zeile { get; init; } = string.Empty;
}
