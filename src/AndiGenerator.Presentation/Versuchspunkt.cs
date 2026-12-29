// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Ein beendeter Versuch auf der Seite „Ihr Plan“.</summary>
/// <param name="Besser">Ob er einen besseren Plan fand als alle vor ihm.</param>
/// <param name="Hinweis">Der Text unter der Maus.</param>
public sealed record Versuchspunkt(bool Besser, string Hinweis);
