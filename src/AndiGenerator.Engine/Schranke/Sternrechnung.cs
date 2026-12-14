// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Engine.Schranke;

/// <summary>Eine Rechnung des Sterns (<see cref="Ligaschranke.Stern"/>): ein Kriterium so klein wie möglich.</summary>
/// <param name="Kriterium">Das Kriterium.</param>
/// <param name="Stufe">Wie viel die übrigen Kriterien kosten dürfen.</param>
/// <param name="Vorher">Seine Verstöße im Plan (im Modell gezählt).</param>
/// <param name="Gefunden">Seine Verstöße im besten gefundenen Plan, oder <c>null</c>.</param>
/// <param name="Schranke">So wenige hat jeder solche Plan mindestens (bewiesen; 0 = nicht gerechnet).</param>
/// <param name="Danach">Alle Kriterien im besten gefundenen Plan (im Modell gezählt; leer, wenn keiner).</param>
/// <param name="Plan">Der beste gefundene Plan (leer, wenn keiner).</param>
/// <param name="Sekunden">Rechenzeit.</param>
public sealed record Sternrechnung(Kostenkriterium Kriterium, Sternstufe Stufe, int Vorher, int? Gefunden, int Schranke, IReadOnlyDictionary<Kostenkriterium, int> Danach, IReadOnlyList<Spiel> Plan, double Sekunden)
{
    /// <summary>Holt einen Wert, der angibt, ob die Rechnung bewiesen ist (der gefundene Plan erreicht die Schranke).</summary>
    public bool Bewiesen => Gefunden is int g && g <= Schranke;
}
