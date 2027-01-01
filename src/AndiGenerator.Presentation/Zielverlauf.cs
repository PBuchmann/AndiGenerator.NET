// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Presentation;

/// <summary>
/// Wie der Plan von einem zufällig verteilten aus besser wurde (Seite „Ihr Plan“). Die Kurve sinkt immer und endet immer beim jetzigen Plan,
/// demselben wie in der Tabelle: Die Suche geht streng nach dem Rang; wiegt ein neuer Plan ausnahmsweise mehr als frühere, fallen die weg.
/// </summary>
public sealed class Zielverlauf
{
    /// <summary>Was ein Spiel ohne gültigen Termin wiegt, gemessen an allem Übrigen des ersten Plans.</summary>
    private const double AnteilOhneTermin = 0.02;

    private readonly List<Summenpunkt> punkte = [];
    private readonly List<Grenzstand> grenzen = [];
    private IReadOnlyList<Spiel>? letzter;

    /// <summary>Holt die Kennzahlen des ersten Plans, oder <c>null</c>.</summary>
    public Planmerkmale? Erster { get; private set; }

    /// <summary>Holt die Spiele ohne gültigen Termin im ersten Plan.</summary>
    public int ErsterOhneTermin { get; private set; }

    /// <summary>Holt die Pläne der Kurve; jeder wiegt weniger als der davor, der letzte ist der jetzige.</summary>
    public IReadOnlyList<Summenpunkt> Punkte => punkte;

    /// <summary>Holt, was nach und nach bewiesen wurde.</summary>
    public IReadOnlyList<Grenzstand> Grenzen => grenzen;

    /// <summary>Nimmt den zufälligen Plan und danach jeden besten auf; derselbe Plan zählt nur einmal.</summary>
    /// <param name="plan">Der Plan.</param>
    /// <param name="merkmale">Seine Kennzahlen.</param>
    /// <param name="ohneTermin">Spiele ohne gültigen Termin.</param>
    /// <param name="gewichtet">Was seine Verstöße wiegen.</param>
    /// <param name="zeit">Die Rechenzeit, zu der er gefunden war.</param>
    public void Aufnehmen(IReadOnlyList<Spiel> plan, Planmerkmale merkmale, int ohneTermin, Planpunkte gewichtet, TimeSpan zeit)
    {
        ArgumentNullException.ThrowIfNull(merkmale);
        ArgumentNullException.ThrowIfNull(gewichtet);
        if (ReferenceEquals(plan, letzter))
        {
            return;
        }

        letzter = plan;
        if (Erster is null)
        {
            Erster = merkmale;
            ErsterOhneTermin = ohneTermin;
        }

        double ganz = punkte.Count > 0 ? punkte[0].Punkte.Summe : gewichtet.Summe;
        double offen = ohneTermin * AnteilOhneTermin * Math.Max(1, ganz);
        double summe = gewichtet.Summe + offen;

        // Er tritt an die Stelle derer, die wegfallen, sonst zeigte die Kurve für diese Zeit wieder einen viel schlechteren.
        TimeSpan ab = punkte.Where(p => p.Summe <= summe).Select(p => p.Zeit).Append(zeit).Min();
        punkte.RemoveAll(p => p.Summe <= summe);
        punkte.Add(new Summenpunkt(ab, gewichtet, offen, summe) { Anzahl = merkmale.Anzahl });
    }

    /// <summary>Nimmt auf, was bis jetzt bewiesen ist; ohne Fortschritt ändert sich nichts.</summary>
    /// <param name="jeGruppe">Die Grenzen je Gruppe von Kriterien.</param>
    /// <param name="bewiesen">Kriterien, bei denen es bewiesen nicht besser geht als beim jetzigen Plan, und wie oft sie dort vorkommen.</param>
    /// <param name="zeit">Die Rechenzeit.</param>
    public void GrenzenAufnehmen(IReadOnlyList<Gruppengrenze> jeGruppe, IReadOnlyDictionary<Kostenkriterium, int> bewiesen, TimeSpan zeit)
    {
        ArgumentNullException.ThrowIfNull(jeGruppe);
        ArgumentNullException.ThrowIfNull(bewiesen);
        Grenzstand? letzte = grenzen.Count > 0 ? grenzen[^1] : null;
        if (letzte is not null && letzte.JeGruppe.SequenceEqual(jeGruppe) && letzte.Bewiesen.Count == bewiesen.Count && bewiesen.All(b => letzte.Bewiesen.GetValueOrDefault(b.Key, -1) == b.Value))
        {
            return;
        }

        if (jeGruppe.Count + bewiesen.Count > 0)
        {
            grenzen.Add(new Grenzstand(zeit, jeGruppe, bewiesen));
        }
    }
}
