// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>Was die Abkühlsuche neben Inseln und Löser geleistet hat (Leitstand).</summary>
/// <param name="Plaene">So viele Pläne hat sie ungefähr bewertet.</param>
/// <param name="Fund">Seit ihrem letzten besseren Plan, oder <c>null</c>, solange sie keinen hat.</param>
/// <param name="Kerne">So viele Kerne nutzt sie.</param>
public sealed record Abkuehlstand(long Plaene, TimeSpan? Fund, int Kerne);
