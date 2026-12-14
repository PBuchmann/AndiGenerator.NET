// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Schranke;

/// <summary>Ob ein B-Kriterium ohne Nachteil nach A kann (<see cref="Szenario"/>).</summary>
public enum Szenarioergebnis
{
    /// <summary>Noch nicht entschieden: die Grenzen sind nicht bewiesen oder fehlen.</summary>
    Offen,

    /// <summary>
    /// Ohne Nachteil: Die neue Stufe A ist bewiesen so groß wie A plus das Kriterium bei bestmöglichem A, und B zusammen wird
    /// nicht schlechter.
    /// </summary>
    OhneNachteil,

    /// <summary>A wird nicht schlechter, aber B zusammen (die übrigen B-Kriterien zahlen für den Vorrang des Kriteriums).</summary>
    BSchlechter,

    /// <summary>
    /// Die neue Stufe A hat einen Plan mit weniger Verstößen als A plus das Kriterium bei bestmöglichem A: In A tauschte der
    /// Automodus Verstöße der bisherigen A-Kriterien gegen das Kriterium.
    /// </summary>
    Tausch,
}
