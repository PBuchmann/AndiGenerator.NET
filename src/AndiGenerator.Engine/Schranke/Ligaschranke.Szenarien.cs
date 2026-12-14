// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Engine.Schranke;

/// <summary>Versuch (Peter, 07.11.2026): die Szenarien „A + Kriterium“ neben Stufe A (<see cref="Szenario"/>).</summary>
public sealed partial class Ligaschranke
{
    /// <summary>Ein gerechnetes Szenario, bevor es mit der Kette verglichen wird.</summary>
    /// <param name="Kriterium">Das B-Kriterium.</param>
    /// <param name="Bezeichnung">Sein Name.</param>
    /// <param name="Sinn">Sein Schlüssel im Gedächtnis.</param>
    /// <param name="Schranke">Die Grenze der Summe von A und dem Kriterium.</param>
    /// <param name="Gefunden">Der Wert des besten Plans, oder <c>null</c>.</param>
    /// <param name="Spiele">Der beste Plan (leer, wenn keiner).</param>
    /// <param name="Sekunden">Rechenzeit.</param>
    private sealed record Szenariorechnung(Kostenkriterium Kriterium, string Bezeichnung, string Sinn, int Schranke, int? Gefunden, IReadOnlyList<Spiel> Spiele, double Sekunden);
}
