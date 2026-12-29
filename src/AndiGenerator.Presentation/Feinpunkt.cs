// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Eine Verbesserung in der Vergrößerung der Summenkurve.</summary>
/// <param name="X">Die Zeit (0 bis 1).</param>
/// <param name="Y">Die Höhe (0 bis 1, von unten).</param>
/// <param name="Hinweis">Zeit, Stand und was sich gegenüber dem Plan davor geändert hat, mehrzeilig.</param>
public sealed record Feinpunkt(double X, double Y, string Hinweis);
