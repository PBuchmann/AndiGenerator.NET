// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Kern;

/// <summary>Der Stand der <see cref="Talsuche"/>.</summary>
/// <param name="Zeit">Die vergangene Zeit.</param>
/// <param name="GrundFertig">Ob Pflicht, Wünsche und Vorgaben fertig gerechnet sind.</param>
/// <param name="Taeler">Die Täler, das beste zuerst.</param>
/// <param name="Ketten">So viele Pläne wurden abgekühlt.</param>
/// <param name="Kreuzungen">So viele davon aus einer Kreuzung, und so viele davon wurden aufgenommen.</param>
/// <param name="Loeserlaeufe">So oft half der Löser, und so oft wurde sein Plan aufgenommen.</param>
/// <param name="NeueTaeler">So viele neue Täler fand der Löser.</param>
public sealed record Talstand(TimeSpan Zeit, bool GrundFertig, IReadOnlyList<Talplan> Taeler, int Ketten, (int Anzahl, int Besser) Kreuzungen, (int Anzahl, int Besser) Loeserlaeufe, int NeueTaeler);
