// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;

namespace AndiGenerator.Presentation;

/// <summary>
/// Ein Stand in der Liste „Ihre Änderungen“ (Peter, 27.11.2026): der beste gefundene Plan oder ein übernommener Vorschlag. Jeder
/// Stand ist ein fertiger Plan; „Zu diesem Stand zurück“ macht ihn wieder zum aktuellen.
/// </summary>
/// <param name="Nummer">Die Nummer in der Liste (ab 1).</param>
/// <param name="Text">Was der Stand ist, z. B. „Heim und Auswärts im Wechsel 9 → 8 – dafür 1 Spiel kurz nacheinander mehr“.</param>
/// <param name="Aktuell">Ob es der Plan ist, der jetzt gilt.</param>
/// <param name="Plan">Der Plan dieses Stands.</param>
public sealed record Aenderungsstand(int Nummer, string Text, bool Aktuell, IReadOnlyList<Spiel> Plan)
{
    /// <summary>Holt die Nummer als Text („1.“).</summary>
    public string NummerText => Nummer.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".";

    /// <summary>Holt einen Wert, der angibt, ob man zu diesem Stand zurückkann (er gilt nicht schon).</summary>
    public bool KannZurueck => !Aktuell;
}
