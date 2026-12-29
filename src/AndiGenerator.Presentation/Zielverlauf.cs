// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Wie der Plan seit dem ersten besser wurde (Seite „Ihr Plan“). Die Summe sinkt immer: Die Suche geht streng nach dem Rang und nimmt für
/// einen erfüllten Wunsch auch viel Feinschliff in Kauf; liegt die gewichtete Summe dann höher, bleibt die Kurve beim Rechnen, wo sie war.
/// Ist die Rechnung zu Ende, endet die Kurve bei dem Plan, den man bekommt.
/// </summary>
public sealed class Zielverlauf
{
    /// <summary>Was ein Spiel ohne gültigen Termin wiegt, gemessen an allem Übrigen des ersten Plans (so überragt es alles).</summary>
    private const double AnteilOhneTermin = 0.1;

    private readonly List<Summenpunkt> punkte = [];
    private IReadOnlyList<Spiel>? letzter;
    private Summenpunkt? aktueller;

    /// <summary>Holt die Kennzahlen des ersten Plans, oder <c>null</c>.</summary>
    public Planmerkmale? Erster { get; private set; }

    /// <summary>Holt die Spiele ohne gültigen Termin im ersten Plan.</summary>
    public int ErsterOhneTermin { get; private set; }

    /// <summary>Holt die Stände der Summenkurve; jeder liegt unter dem davor.</summary>
    public IReadOnlyList<Summenpunkt> Punkte => punkte;

    /// <summary>Nimmt den besten Plan auf; derselbe Plan zählt nur einmal.</summary>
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
        aktueller = new Summenpunkt(zeit, gewichtet, offen, gewichtet.Summe + offen);
        if (punkte.Count == 0 || aktueller.Summe < punkte[^1].Summe)
        {
            punkte.Add(aktueller);
        }
    }

    /// <summary>Die Rechnung ist zu Ende: Stände unter dem letzten Plan fallen weg, damit Kurve und Tabelle denselben Plan zeigen.</summary>
    public void Abschliessen()
    {
        if (aktueller is not { } ende || ReferenceEquals(punkte[^1], ende))
        {
            return;
        }

        // Wiegt der letzte Plan mehr als der erste, zeigt die Kurve nur ihn; sonst stiege sie.
        punkte.RemoveAll(p => p.Summe <= ende.Summe);
        punkte.Add(ende);
    }
}
