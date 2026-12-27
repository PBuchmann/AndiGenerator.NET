// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;

namespace AndiGenerator.Engine.Kern;

/// <summary>Der beste Plan eines Tals.</summary>
/// <param name="Nummer">Die Nummer des Tals.</param>
/// <param name="Herkunft">Wie er entstand.</param>
/// <param name="Plan">Der Plan.</param>
/// <param name="Anders">So viele Spiele liegen anders als im besten Plan.</param>
/// <param name="Seit">Seit wann es ihn gibt.</param>
public sealed record Talplan(int Nummer, string Herkunft, IReadOnlyList<Spiel> Plan, int Anders, TimeSpan Seit);
