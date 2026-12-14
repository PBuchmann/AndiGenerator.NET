// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Eine Achse des Sterns: ein Soll- oder Kann-Kriterium mit dem Wert im Plan und den gefundenen Punkten.</summary>
/// <param name="Kriterium">Das Kriterium.</param>
/// <param name="Name">Sein Name.</param>
/// <param name="Gewicht">Soll (B) oder Kann (C).</param>
/// <param name="Plan">Seine Verstöße im Plan.</param>
/// <param name="Punkte">Die Punkte, die es verbessern (je Wert der mit der kleinsten Stufe).</param>
/// <param name="Rechnet">Ob für diese Achse noch gerechnet wird.</param>
/// <param name="Hinweis">Was unter dem Namen steht (z. B. „bewiesen ≥ 1“), oder leer.</param>
public sealed record Sternachsenbild(Kostenkriterium Kriterium, string Name, Stufe Gewicht, int Plan, IReadOnlyList<Sternpunkt> Punkte, bool Rechnet, string Hinweis);
