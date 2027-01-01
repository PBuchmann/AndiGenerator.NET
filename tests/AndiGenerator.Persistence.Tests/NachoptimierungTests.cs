// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;

namespace AndiGenerator.Persistence.Tests;

/// <summary>Von einem Plan aus weniger von einem Ziel (Peter, 29.12.2026 und 01.01.2027).</summary>
public sealed class NachoptimierungTests
{
    [HighsFact]
    public void Haelt_die_Grenze_und_schuetzt_die_Pflicht()
    {
        Staffel staffel = Plansitzung.OeffnenNurImport(Path.Combine(Testdaten.Referenz, "eingabe", "R26_Liga mit Koppelterminen.xml"), Path.GetTempPath()).Staffel with { BestehenderSpielplan = [] };
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        Stufeneinteilung einteilung = Stufeneinteilung.FuerStaffel(staffel);
        IReadOnlyList<Spiel> plan = [];
        using (var suche = new Abkuehlsuche(staffel, optionen, einteilung, [], 2, p => plan = p))
        {
            Assert.True(SpinWait.SpinUntil(() => suche.Bewegung().Versuche.Count >= 3, TimeSpan.FromSeconds(60)));
        }

        Planmerkmale vorher = Planmerkmale.Zaehlen(staffel, optionen, plan);
        int pausen = vorher.Anzahl[Kostenkriterium.Spielverteilung];
        int hoechstens = pausen * 3 / 4;
        Assert.True(pausen >= 8);
        using var nach = new Nachoptimierung(new Nachoptimierauftrag(staffel, optionen, einteilung, [], plan), new Dictionary<Kostenkriterium, int> { [Kostenkriterium.Spielverteilung] = hoechstens }, 2);
        Assert.Equal(pausen, nach.Vorher.Anzahl[Kostenkriterium.Spielverteilung]);
        Assert.True(SpinWait.SpinUntil(() => nach.Stand().Merkmale.Anzahl[Kostenkriterium.Spielverteilung] <= hoechstens, TimeSpan.FromSeconds(60)));
        Nachoptimierstand stand = nach.Stand();
        Assert.True(stand.Neu);
        Assert.All(einteilung.A.Where(Stufeneinteilung.HatAnzahl), k => Assert.True(stand.Merkmale.Anzahl[k] <= vorher.Anzahl[k], k.ToString()));
    }
}
