// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>Ob ein Plan zur Wahl bleibt (<see cref="Planauswahl"/>).</summary>
/// <param name="Schwerpunkt">Sein Schwerpunkt.</param>
/// <param name="Bleibt">Er wird angeboten.</param>
/// <param name="WieBei">Sonst: der Plan, der alles erreicht, was er erreicht.</param>
/// <param name="Grund">Warum (für Protokoll und Anzeige).</param>
public sealed record Planwahl(Schwerpunkt Schwerpunkt, bool Bleibt, Schwerpunkt? WieBei, string Grund);
