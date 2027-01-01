// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Engine.Schranke;

/// <summary>
/// Wie wenig einige Kriterien zusammen mindestens wiegen (Peter, 01.01.2027: „Mit jedem Fortschritt im Beweis kann man die untere Grenze hoch
/// ziehen“): Kein Plan, der bei allem Wichtigeren so gut ist wie der jetzige, kommt darunter. Steigt, solange der Löser rechnet.
/// </summary>
/// <param name="Gewichte">Die Kriterien und was ein Verstoß wiegt, das wichtigste zuerst.</param>
/// <param name="Wert">Die kleinste Summe, die noch möglich ist.</param>
public sealed record Gruppengrenze(IReadOnlyDictionary<Kostenkriterium, int> Gewichte, int Wert)
{
    /// <summary>Ob sie für dieselben Kriterien gilt wie eine andere.</summary>
    /// <param name="andere">Die andere.</param>
    /// <returns><c>true</c>, wenn die neuere die ältere ersetzt.</returns>
    public bool GleicheGruppe(Gruppengrenze andere)
    {
        ArgumentNullException.ThrowIfNull(andere);
        return Gewichte.Keys.ToHashSet().SetEquals(andere.Gewichte.Keys);
    }
}
