// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Ein Verstoß in einer Zelle der Saisonmatrix.</summary>
/// <param name="Kriterium">Das Kriterium.</param>
/// <param name="Stufe">Sein Gewicht.</param>
/// <param name="Zeichen">Wie er erscheint.</param>
/// <param name="Text">Was nicht stimmt, in Alltagsworten.</param>
public sealed record Saisonmarke(Kostenkriterium Kriterium, Stufe Stufe, Saisonzeichen Zeichen, string Text);
