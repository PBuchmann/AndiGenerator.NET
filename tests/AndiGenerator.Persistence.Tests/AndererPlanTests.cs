// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Import;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Persistence.Tests;

/// <summary>
/// Neustart im Automodus (Peter, 08.11.2026): ein anderer Plan mit denselben Werten in A und B wie der beste Plan aus HiGHS –
/// gültig, mit A und B höchstens so groß, und mit anderem Startwert ein anderer Plan.
/// </summary>
[Collection(MessungenSammlung.Name)]
public sealed class AndererPlanTests
{
    [HighsFact]
    [Trait("Kategorie", "Lang")]
    public void Anderer_Plan_haelt_A_und_B_und_ist_ein_anderer()
    {
        Staffel staffel = Laden("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml");
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        Stufeneinteilung einteilung = Stufeneinteilung.Standard;
        Schrankenbericht bericht = Ligaschranke.Berechnen(staffel, optionen, new Highsbruecke(), TimeSpan.FromSeconds(30), einteilung, zeitStufeC: TimeSpan.FromSeconds(1));
        Assert.NotNull(bericht.SummeA?.Gefunden);
        Assert.NotNull(bericht.SummeB?.Gefunden);
        (int, int, int) werte = (0, bericht.SummeA.Gefunden.Value, bericht.SummeB.Gefunden.Value);

        IReadOnlyList<Spiel>? eins = Ligaschranke.AndererPlan(staffel, optionen, new Highsbruecke(new Highsvorgabe(11)), einteilung, werte, bericht.Plan, 11, TimeSpan.FromSeconds(20));
        IReadOnlyList<Spiel>? zwei = Ligaschranke.AndererPlan(staffel, optionen, new Highsbruecke(new Highsvorgabe(22)), einteilung, werte, bericht.Plan, 22, TimeSpan.FromSeconds(20));

        Assert.NotNull(eins);
        Assert.NotNull(zwei);
        foreach (IReadOnlyList<Spiel> plan in new[] { eins, zwei })
        {
            Stufenwert wert = einteilung.Zaehlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen));
            Assert.Equal(0, wert.Harte);
            Assert.True(wert.A <= werte.Item2 && wert.B <= werte.Item3, $"A {wert.A}, B {wert.B}");
        }

        Assert.True(Unterschiede(eins, zwei) > 0 && Unterschiede(eins, bericht.Plan) > 0, $"{Unterschiede(eins, zwei)} / {Unterschiede(eins, bericht.Plan)} / {Unterschiede(zwei, bericht.Plan)} von {eins.Count}");
    }

    private static int Unterschiede(IReadOnlyList<Spiel> a, IReadOnlyList<Spiel> b) =>
        a.Select(s => (s.Heim, s.Gast, s.Zeitpunkt)).Except(b.Select(s => (s.Heim, s.Gast, s.Zeitpunkt))).Count();

    private static Staffel Laden(string datei)
    {
        string pfad = Path.Combine(Testdaten.Referenz, "eingabe", datei);
        DatenKnoten stand = ClickTtNachPlanDaten.Laden(pfad);
        string aenderungen = Path.ChangeExtension(pfad, ".modifications");
        if (File.Exists(aenderungen))
        {
            stand.Zusammenfuehren(PlanDatenDatei.Laden(aenderungen));
        }

        return StaffelAbbildung.AusPlanDaten(stand) with { BestehenderSpielplan = [] };
    }
}
