// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;

namespace AndiGenerator.Presentation;

/// <summary>
/// Eine Kachel der Seite „Pläne zur Wahl“ im normalen Modus (Peter, 16.12.2026: nebeneinander wie bei den Kompaktspieltagen,
/// mit Fortschritt je Kachel – „mehr als eine hochlaufende Prozentanzeige“).
/// </summary>
/// <param name="Schwerpunkt">Der Schwerpunkt.</param>
/// <param name="Name">Sein Name, z. B. „Heim und Auswärts im Wechsel“.</param>
/// <param name="Beschreibung">Was er bedeutet.</param>
/// <param name="Zahlen">Die Kennzahlen in Klartext, je eine Zeile (leer, solange es keinen Plan gibt).</param>
/// <param name="Zustand">Wie weit er ist, z. B. „wird gerade besser“.</param>
/// <param name="Stufen">Pflicht und Wünsche mit dem, was bewiesen ist, z. B. „Pflicht ✓ bestmöglich“.</param>
/// <param name="Verlauf">Die Verlaufskurve als Pfad (SVG-Schreibweise, 120 × 36), oder leer.</param>
/// <param name="VerlaufName">Was die Kurve zeigt, z. B. „Wünsche“.</param>
public sealed record Plankachel(
    Schwerpunkt Schwerpunkt,
    string Name,
    string Beschreibung,
    IReadOnlyList<string> Zahlen,
    string Zustand,
    string Stufen,
    string Verlauf,
    string VerlaufName)
{
    /// <summary>Holt einen Wert, der angibt, ob er noch rechnet (die Kachel pulsiert).</summary>
    public bool Rechnet { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob er fertig ist (ausgereizt oder Suche zu Ende).</summary>
    public bool Fertig { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob es schon einen Plan gibt (dann kann man ihn wählen).</summary>
    public bool HatPlan { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob die Kachel ausgewählt ist (die Erläuterung steht darunter).</summary>
    public bool Gewaehlt { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob es eine Verlaufskurve gibt.</summary>
    public bool HatVerlauf => Verlauf.Length > 0;
}
