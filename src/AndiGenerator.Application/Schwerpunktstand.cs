// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>Der Stand der <see cref="Schwerpunktsuche"/>.</summary>
/// <param name="Zeit">Rechenzeit bisher.</param>
/// <param name="Rueckfrage">Wann sie anhält und fragt.</param>
/// <param name="Angehalten">Sie hält an und wartet auf die Wahl oder „weiterrechnen“.</param>
/// <param name="Fertig">Alle Schwerpunkte sind zu Ende.</param>
/// <param name="Laeufe">Je Schwerpunkt der Stand.</param>
/// <param name="Auswahl">Welche Pläne gerade zur Wahl stehen (<see cref="Planauswahl"/>).</param>
public sealed record Schwerpunktstand(TimeSpan Zeit, TimeSpan Rueckfrage, bool Angehalten, bool Fertig, IReadOnlyList<Schwerpunktlauf> Laeufe, IReadOnlyList<Planwahl> Auswahl)
{
    /// <summary>Holt einen Wert, der angibt, ob der Grundplan fertig ist (danach rechnen die Schwerpunkte, so viele gleichzeitig, wie der Rechner schafft).</summary>
    public bool GrundplanFertig { get; init; }
}
