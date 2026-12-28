// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Eine der letzten Verbesserungen im Leitstand.</summary>
/// <param name="Zeit">Rechenzeit seit dem Start, z. B. „3:12“.</param>
/// <param name="Von">Woher der Plan kam.</param>
/// <param name="Text">Was sich geändert hat.</param>
public sealed record Fundzeile(string Zeit, string Von, string Text);
