// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Engine.Kern;

/// <summary>Was die <see cref="Talsuche"/> rechnet.</summary>
/// <param name="Einteilung">Die Einteilung der Kriterien.</param>
/// <param name="Vorgaben">Kriterien nach den Wünschen und vor dem übrigen Feinschliff.</param>
/// <param name="Zuerst">Kriterien vor der übrigen Pflicht, oder <c>null</c>.</param>
/// <param name="Kerne">So viele Kerne rechnen.</param>
/// <param name="Taeler">So viele Täler bleiben höchstens.</param>
/// <param name="Grundzeit">So lange senkt der Löser höchstens Pflicht, Wünsche und Vorgaben.</param>
/// <param name="Loeser">Der Löser für so viele Fäden.</param>
/// <param name="Laufzeit">Zeitgrenze des Lösers nach Fortschritt.</param>
public sealed record Talauftrag(
    Stufeneinteilung Einteilung,
    IReadOnlyCollection<Kostenkriterium> Vorgaben,
    IReadOnlyCollection<Kostenkriterium>? Zuerst,
    int Kerne,
    int Taeler,
    TimeSpan Grundzeit,
    Func<int, ISchrankenloeser> Loeser,
    Laufzeitregel Laufzeit)
{
    /// <summary>Holt einen Wert, der angibt, ob Täler gekreuzt werden.</summary>
    public bool Kreuzen { get; init; } = true;

    /// <summary>Holt einen Wert, der angibt, ob der Löser nach dem Grundplan neue Täler sucht und verbessert.</summary>
    public bool LoeserHilft { get; init; } = true;
}
