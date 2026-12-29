// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Kern;

/// <summary>
/// Ein Plan ohne jede Optimierung: Jedes Spiel liegt auf einem zufälligen freien Termin seines Gastgebers. Von ihm aus misst die Kurve auf der
/// Seite „Ihr Plan“ (Peter, 29.12.2026: Vom ersten Plan der Suche aus sah es aus, als wäre kaum optimiert worden).
/// </summary>
public static class Zufallsplan
{
    /// <summary>Verteilt die Spiele.</summary>
    /// <param name="staffel">Die Staffel; was außerhalb der zu planenden Runde schon feststeht, bleibt.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="startwert">Startwert der Zufallszahlen; derselbe gibt denselben Plan.</param>
    /// <returns>Die Spiele; wofür kein Termin frei blieb, ohne Datum.</returns>
    public static IReadOnlyList<Spiel> Bilden(Staffel staffel, Berechnungsoptionen optionen, int startwert)
    {
        var plan = new KernPlan(RefPlan.Laden(staffel, optionen));
        plan.TermineLeeren();
        plan.VorgegebeneSpieleSetzen();
        plan.TermineFuellen(new Zufall(startwert));
        plan.Merken();
        var loesung = new Loesung(plan.AnzahlErlaubt);
        plan.LoesungSchreiben(loesung);
        KernDefinition d = plan.D;
        return [.. loesung.Datum.Select((datum, s) => new Spiel(datum != 0.0 ? DelphiDatum.ZuDateTime(datum) : null, d.Name[d.SpielHeim[s]], d.Name[d.SpielGast[s]], string.Empty))];
    }
}
