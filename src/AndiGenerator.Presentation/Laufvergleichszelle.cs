// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Wie oft ein Plan ein Ziel verfehlt, in der Liste „Pläne im Vergleich“.</summary>
/// <param name="Zahl">Die Zahl.</param>
/// <param name="Unterschied">Wie viel mehr oder weniger als beim gezeigten Plan, z. B. „−2“; leer, wenn gleich viel.</param>
/// <param name="Besser">Ob es weniger sind als beim gezeigten Plan.</param>
/// <param name="Bester">Ob kein Plan der Liste es seltener verfehlt, mindestens einer aber öfter.</param>
public sealed record Laufvergleichszelle(string Zahl, string Unterschied, bool Besser, bool Bester);
