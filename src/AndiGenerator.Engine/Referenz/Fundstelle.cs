// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;

namespace AndiGenerator.Engine.Referenz;

/// <summary>Wo ein Verstoß liegt: Mannschaft, Kostenart und die Tage der Spiele, die ihn verursachen (Saisonmatrix).</summary>
/// <param name="Art">Die Kostenart.</param>
/// <param name="Mannschaft">Name der Mannschaft.</param>
/// <param name="Von">Erster betroffener Tag.</param>
/// <param name="Bis">Letzter betroffener Tag (gleich <paramref name="Von"/>, wenn es ein Spiel ist).</param>
/// <param name="Text">Was nicht stimmt, in Alltagsworten.</param>
public sealed record Fundstelle(MannschaftsKostenart Art, string Mannschaft, DateTime Von, DateTime Bis, string Text);
