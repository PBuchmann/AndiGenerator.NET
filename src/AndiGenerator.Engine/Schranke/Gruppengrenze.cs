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
    /// <summary>Holt, für welche Pläne sie gilt.</summary>
    public Grenzart Art { get; init; } = Grenzart.Vorn;

    /// <summary>Was ein Plan bei diesen Kriterien wiegt.</summary>
    /// <param name="anzahl">Die Verstöße des Plans je Kriterium.</param>
    /// <returns>Die Summe; höchstens <see cref="Wert"/> heißt: besser geht es nicht.</returns>
    public int Summe(IReadOnlyDictionary<Kostenkriterium, int> anzahl)
    {
        ArgumentNullException.ThrowIfNull(anzahl);
        return Gewichte.Sum(g => g.Value * anzahl.GetValueOrDefault(g.Key));
    }

    /// <summary>Ob sie für dieselben Kriterien gilt wie eine andere.</summary>
    /// <param name="andere">Die andere.</param>
    /// <returns><c>true</c>, wenn die neuere die ältere ersetzt.</returns>
    public bool GleicheGruppe(Gruppengrenze andere)
    {
        ArgumentNullException.ThrowIfNull(andere);
        return Art == andere.Art && Gewichte.Keys.ToHashSet().SetEquals(andere.Gewichte.Keys);
    }
}
