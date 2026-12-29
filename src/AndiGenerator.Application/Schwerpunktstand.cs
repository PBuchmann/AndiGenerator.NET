// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Kern;

namespace AndiGenerator.Application;

/// <summary>Der Stand einer <see cref="Schwerpunktsuche"/>.</summary>
/// <param name="Zeit">Die Rechenzeit bisher.</param>
/// <param name="Rueckfrage">Nach so langer Rechenzeit hält die Suche an und fragt.</param>
/// <param name="Angehalten">Ob sie angehalten hat und wartet.</param>
/// <param name="Fertig">Ob sie zu Ende ist.</param>
/// <param name="Lauf">Der Plan mit seinen Kennzahlen.</param>
public sealed record Schwerpunktstand(TimeSpan Zeit, TimeSpan Rueckfrage, bool Angehalten, bool Fertig, Schwerpunktlauf Lauf)
{
    /// <summary>Holt, was die Suche gerade tut, oder <c>null</c>, wenn sie nicht rechnet.</summary>
    public Suchbewegung? Bewegung { get; init; }
}
