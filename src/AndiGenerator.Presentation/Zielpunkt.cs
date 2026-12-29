// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Ein Punkt im Verlauf eines Ziels: ab dieser Rechenzeit galt dieser Wert (Seite „Ihr Plan“).</summary>
/// <param name="Zeit">Die Rechenzeit.</param>
/// <param name="Wert">Wie oft das Ziel verfehlt wird.</param>
public readonly record struct Zielpunkt(TimeSpan Zeit, int Wert);
