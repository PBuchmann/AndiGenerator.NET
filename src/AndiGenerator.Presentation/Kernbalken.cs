// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Der Versuch eines Rechenkerns auf der Seite „Ihr Plan“.</summary>
/// <param name="Prozent">Wie weit er ist (0 bis 100).</param>
/// <param name="Hinweis">Der Text unter der Maus.</param>
public sealed record Kernbalken(double Prozent, string Hinweis);
