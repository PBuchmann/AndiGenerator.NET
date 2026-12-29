// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Kern;

/// <summary>Was die <see cref="Abkuehlsuche"/> gerade tut; ändert sich auch, solange kein besserer Plan kommt.</summary>
/// <param name="Plaene">So viele Pläne hat sie geprüft.</param>
/// <param name="Kerne">Je Rechenkern, wie weit sein Versuch ist (0 bis 1).</param>
/// <param name="Versuche">Die beendeten Versuche der Reihe nach: ob einer unterwegs einen besseren Plan fand als alle vor ihm.</param>
public sealed record Suchbewegung(long Plaene, IReadOnlyList<double> Kerne, IReadOnlyList<bool> Versuche);
