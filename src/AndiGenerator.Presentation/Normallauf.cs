// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Ein Lauf der Suche auf der Seite „Rechnen“ des normalen Modus.</summary>
/// <param name="Name">Was er sucht, z. B. „Weniger Wechselverletzungen“.</param>
/// <param name="Stand">Sein Stand in Worten.</param>
/// <param name="Anteil">Seine Rechenzeit in Prozent der geplanten.</param>
/// <param name="Fertig">Er ist zu Ende.</param>
public sealed record Normallauf(string Name, string Stand, double Anteil, bool Fertig);
