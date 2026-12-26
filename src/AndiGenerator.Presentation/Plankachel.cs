// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;

namespace AndiGenerator.Presentation;

/// <summary>
/// Ein Plan der Seite „Pläne zur Wahl“ im normalen Modus: der Kopf einer Spalte der Vergleichstabelle (Peter, 16. und 17.12.2026:
/// nebeneinander vergleichbar, mit Fortschritt je Plan – „mehr als eine hochlaufende Prozentanzeige“).
/// </summary>
/// <param name="Schwerpunkt">Der Schwerpunkt.</param>
/// <param name="Name">Sein Name, z. B. „Heim und Auswärts im Wechsel“.</param>
/// <param name="Beschreibung">Was er bedeutet.</param>
/// <param name="Fazit">Wie weit er ist und ob es sich lohnt zu warten.</param>
/// <param name="Urteil">Wie gut der Plan ist, oder <c>null</c>, solange es keinen gibt.</param>
public sealed record Plankachel(
    Schwerpunkt Schwerpunkt,
    string Name,
    string Beschreibung,
    Planfazit Fazit,
    Planurteil? Urteil)
{
    /// <summary>Holt einen Wert, der angibt, ob er noch rechnet (die Kachel pulsiert).</summary>
    public bool Rechnet { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob er fertig ist (ausgereizt oder Suche zu Ende).</summary>
    public bool Fertig { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob es schon einen Plan gibt (dann kann man ihn wählen).</summary>
    public bool HatPlan { get; init; }

    /// <summary>Holt, welche Mannschaft am schlechtesten wegkommt, oder leer.</summary>
    public string Schlechteste { get; init; } = string.Empty;

    /// <summary>Holt die Einzelheiten für den Hinweis am Kopf (Peter, 26.12.2026: im Kopf selbst waren es zu viele).</summary>
    public string Einzelheiten => string.Join(Environment.NewLine + Environment.NewLine, new[]
    {
        Beschreibung,
        string.Join(Environment.NewLine, Urteil?.Gruende ?? []),
        Schlechteste,
    }.Where(t => t.Length > 0));

    /// <summary>Holt einen Wert, der angibt, ob es ein Urteil gibt.</summary>
    public bool HatUrteil => Urteil is not null;
}
