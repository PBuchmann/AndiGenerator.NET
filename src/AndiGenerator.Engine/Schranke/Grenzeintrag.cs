// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Schranke;

/// <summary>Was der Löser für eine Aufgabe schon bewiesen hat (<see cref="Grenzgedaechtnis"/>).</summary>
/// <param name="Schluessel">Der Fingerabdruck der Aufgabe: das Modell und was darin so klein wie möglich werden soll.</param>
/// <param name="Wert">Darunter gibt es keine Lösung.</param>
/// <param name="Erreicht">Ob es eine Lösung mit genau diesem Wert gibt; dann ist nichts mehr zu beweisen.</param>
/// <param name="Gerechnet">So lange wurde daran schon gerechnet, in allen Läufen zusammen.</param>
/// <param name="Zuletzt">Wann zuletzt.</param>
public sealed record Grenzeintrag(string Schluessel, int Wert, bool Erreicht, TimeSpan Gerechnet, DateTime Zuletzt);
