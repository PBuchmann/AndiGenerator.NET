// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Kern;

/// <summary>Was die <see cref="Abkuehlsuche"/> gerade tut; ändert sich auch, solange kein besserer Plan kommt.</summary>
/// <param name="Plaene">So viele Pläne hat sie geprüft.</param>
/// <param name="Versuche">So viele Anläufe hat sie begonnen.</param>
/// <param name="Bester">Was der beste Plan mit den Gewichten der Suche wiegt; 0, solange es keinen gibt.</param>
/// <param name="Kerne">Je Rechenkern, was der Plan wiegt, an dem er gerade arbeitet; 0, solange er noch keinen hat.</param>
public sealed record Suchbewegung(long Plaene, long Versuche, double Bester, IReadOnlyList<double> Kerne);
