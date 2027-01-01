// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;

namespace AndiGenerator.Engine.Schranke;

/// <summary>
/// Merkt sich bewiesene Grenzen über mehrere Läufe (Peter, 01.01.2027: „Man kann sie also vom vorherigen Lauf nutzen“). Der Schlüssel ist
/// die ganze Aufgabe: Ändert sich am Modell irgendetwas – ein Termin, eine Einstellung, eine Regel im Programm –, passt er nicht mehr, und es
/// wird neu gerechnet. Veralten kann ein Eintrag deshalb nicht.
/// </summary>
public sealed class Grenzgedaechtnis
{
    /// <summary>So viele Einträge bleiben, die zuletzt benutzten.</summary>
    public const int Hoechstens = 300;

    private readonly ConcurrentDictionary<string, Grenzeintrag> eintraege;

    /// <summary>Beginnt ein Gedächtnis.</summary>
    /// <param name="frueher">Was frühere Läufe bewiesen haben, oder <c>null</c>.</param>
    public Grenzgedaechtnis(IEnumerable<Grenzeintrag>? frueher = null) =>
        eintraege = new ConcurrentDictionary<string, Grenzeintrag>((frueher ?? []).DistinctBy(e => e.Schluessel).Select(e => KeyValuePair.Create(e.Schluessel, e)), StringComparer.Ordinal);

    /// <summary>Was zu einer Aufgabe bekannt ist.</summary>
    /// <param name="schluessel">Ihr Fingerabdruck.</param>
    /// <returns>Der Eintrag, oder <c>null</c>.</returns>
    public Grenzeintrag? Holen(string schluessel) => eintraege.GetValueOrDefault(schluessel);

    /// <summary>Merkt sich ein Ergebnis; eine höhere Grenze von früher bleibt.</summary>
    /// <param name="schluessel">Der Fingerabdruck der Aufgabe.</param>
    /// <param name="schranke">Die Grenze.</param>
    /// <param name="gefunden">Der beste Wert einer Lösung, oder <c>null</c>.</param>
    /// <param name="gerechnet">So lange hat es gedauert.</param>
    public void Merken(string schluessel, int schranke, int? gefunden, TimeSpan gerechnet) => eintraege.AddOrUpdate(
        schluessel,
        s => new Grenzeintrag(s, schranke, gefunden <= schranke, gerechnet, DateTime.Now),
        (s, alt) =>
        {
            int wert = Math.Max(alt.Wert, schranke);
            return new Grenzeintrag(s, wert, alt.Erreicht || gefunden <= wert, alt.Gerechnet + gerechnet, DateTime.Now);
        });

    /// <summary>Streicht einen Eintrag, der nicht stimmen kann.</summary>
    /// <param name="schluessel">Der Fingerabdruck der Aufgabe.</param>
    public void Vergessen(string schluessel) => eintraege.TryRemove(schluessel, out _);

    /// <summary>Alles, was aufzuheben ist.</summary>
    /// <returns>Die Einträge, die zuletzt benutzten zuerst.</returns>
    public IReadOnlyList<Grenzeintrag> Eintraege() => [.. eintraege.Values.OrderByDescending(e => e.Zuletzt).Take(Hoechstens)];
}
