// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Ein Kriterium in der Bewertung für Klassenleiter (Peter, 26.11.2026): das Ziel in Alltagsworten, was es bedeutet, wie oft
/// es im Plan verfehlt wird (auch je Mannschaft und wo am meisten) und was noch ginge – mit dem Preis in Worten.
/// </summary>
/// <param name="Kriterium">Das Kriterium.</param>
/// <param name="Gewicht">Pflicht, Wunsch der Vereine oder Feinschliff (A, B, C).</param>
/// <param name="Ziel">Die Überschrift, z. B. „Heim und Auswärts im Wechsel“.</param>
/// <param name="Erklaerung">Was ein Verstoß bedeutet.</param>
/// <param name="Lage">Wie oft im Plan, z. B. „106 × kein Wechsel … – im Schnitt 9 je Mannschaft“.</param>
/// <param name="Beispiel">Wo am meisten, z. B. „Am meisten: TTC Altheim (14-mal)“, oder leer.</param>
/// <param name="Angebote">Was noch ginge (leer, solange gerechnet wird oder wenn nichts geht).</param>
/// <param name="Hinweis">Was steht, wenn es keine Angebote gibt („wird geprüft …“, „bewiesen …“).</param>
public sealed record Kriteriumskarte(Kostenkriterium Kriterium, Stufe Gewicht, string Ziel, string Erklaerung, string Lage, string Beispiel, IReadOnlyList<Verbesserungsangebot> Angebote, string Hinweis)
{
    /// <summary>Holt das Gewicht in Großbuchstaben.</summary>
    public string GewichtText => Kriteriumserklaerung.Stufenwort(Gewicht).ToUpperInvariant();

    /// <summary>Holt einen Wert, der angibt, ob es ein Beispiel gibt.</summary>
    public bool HatBeispiel => Beispiel.Length > 0;

    /// <summary>Holt einen Wert, der angibt, ob es Angebote gibt.</summary>
    public bool HatAngebote => Angebote.Count > 0;
}
