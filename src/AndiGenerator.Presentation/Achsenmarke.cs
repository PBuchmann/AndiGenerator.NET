// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Ein beschrifteter Strich an einer Achse.</summary>
/// <param name="Stelle">Wo er steht (0 bis 1; an der Höhe von unten).</param>
/// <param name="Text">Die Beschriftung.</param>
public sealed record Achsenmarke(double Stelle, string Text);
