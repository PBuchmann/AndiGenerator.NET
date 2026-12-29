// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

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
    private IReadOnlyList<Spiel>? letzter;

    /// <summary>Holt die Kennzahlen des ersten Plans, oder <c>null</c>.</summary>
    public Planmerkmale? Erster { get; private set; }

    /// <summary>Holt die Spiele ohne gültigen Termin im ersten Plan.</summary>
    public int ErsterOhneTermin { get; private set; }

    /// <summary>Holt die Stände der Summenkurve; jeder liegt unter dem davor, der letzte ist der jetzige Plan.</summary>
    public IReadOnlyList<Summenpunkt> Punkte => punkte;

    /// <summary>
    /// Um welchen Anteil die Summe in der letzten Minute gesunken ist. Gemessen am Stand davor, nicht am Anfang: Im Bild sieht man spät im Lauf
    /// kaum noch etwas, und man bräche zu früh ab (Peter, 29.12.2026).
    /// </summary>
    /// <param name="jetzt">Die Rechenzeit.</param>
    /// <returns>Der Anteil (0 = unverändert), oder <c>null</c>, solange die Suche noch keine Minute einen Plan hat.</returns>
    public double? LetzteMinute(TimeSpan jetzt)
    {
        // Der erste Punkt ist der zufällige Plan, von ihm aus wäre jeder Fortschritt riesig.
        double davor = punkte.Skip(1).LastOrDefault(p => p.Zeit <= jetzt - TimeSpan.FromMinutes(1))?.Summe ?? 0;
        return davor > 0 ? 1 - (punkte[^1].Summe / davor) : null;
    }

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
        var stand = new Summenpunkt(zeit, gewichtet, offen, gewichtet.Summe + offen) { Anzahl = merkmale.Anzahl };
        punkte.RemoveAll(p => p.Summe <= stand.Summe);
        punkte.Add(stand);
    }
}
