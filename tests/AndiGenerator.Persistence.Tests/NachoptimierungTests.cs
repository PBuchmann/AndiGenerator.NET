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
    /// <summary>Mit allen Tests nebeneinander kommen die Fäden der Suche, die niedrige Priorität haben, kaum dran (Peters PC, 01.01.2027: eine Minute genügte nicht).</summary>
    private static readonly TimeSpan Geduld = TimeSpan.FromMinutes(5);

    [HighsFact]
    public void Haelt_die_Grenze_und_schuetzt_die_Pflicht()
    {
        Staffel staffel = Plansitzung.OeffnenNurImport(Path.Combine(Testdaten.Referenz, "eingabe", "R26_Liga mit Koppelterminen.xml"), Path.GetTempPath()).Staffel with { BestehenderSpielplan = [] };
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        Stufeneinteilung einteilung = Stufeneinteilung.FuerStaffel(staffel);
        IReadOnlyList<Spiel> plan = [];
        using (var suche = new Abkuehlsuche(staffel, optionen, einteilung, [], 2, p => plan = p))
        {
            Assert.True(SpinWait.SpinUntil(() => suche.Bewegung().Versuche.Count >= 3, Geduld));
        }

        Planmerkmale vorher = Planmerkmale.Zaehlen(staffel, optionen, plan);
        int pausen = vorher.Anzahl[Kostenkriterium.Spielverteilung];
        int hoechstens = pausen * 3 / 4;
        Assert.True(pausen >= 8);
        using var nach = new Nachoptimierung(new Nachoptimierauftrag(staffel, optionen, einteilung, [], plan), new Dictionary<Kostenkriterium, int> { [Kostenkriterium.Spielverteilung] = hoechstens }, 2);
        Assert.Equal(pausen, nach.Vorher.Anzahl[Kostenkriterium.Spielverteilung]);
        Assert.True(SpinWait.SpinUntil(() => nach.Stand().Merkmale.Anzahl[Kostenkriterium.Spielverteilung] <= hoechstens, Geduld));
        Nachoptimierstand stand = nach.Stand();
        Assert.Equal((true, false), (stand.Neu, stand.Unmoeglich));
        Assert.All(einteilung.A.Where(Stufeneinteilung.HatAnzahl), k => Assert.True(stand.Merkmale.Anzahl[k] <= vorher.Anzahl[k], k.ToString()));
    }

    /// <summary>Was ein Wunsch kostet, ist am Ende bewiesen (01.01.2027).</summary>
    [HighsFact]
    [Trait("Kategorie", "Lang")]
    public void Beweist_was_ein_Wunsch_mindestens_kostet()
    {
        Nachoptimierauftrag auftrag = Auftrag(Path.Combine(Testdaten.Referenz, "eingabe", "R26_Liga mit Koppelterminen.xml"));
        int serien = Planmerkmale.Zaehlen(auftrag.Staffel, auftrag.Optionen, auftrag.Plan).Anzahl[Kostenkriterium.WechselSerie];
        using var nach = new Nachoptimierung(auftrag, new Dictionary<Kostenkriterium, int> { [Kostenkriterium.WechselSerie] = serien }, 2);
        Assert.True(SpinWait.SpinUntil(() => nach.Stand().Bewiesen.Contains(Kostenkriterium.Auswaertskoppel), Geduld));
        Assert.InRange(nach.Stand().Merkmale.Anzahl[Kostenkriterium.WechselSerie], 0, serien);
    }

    /// <summary>In der Verbandsliga Süd-West bleiben immer vier Verstöße gegen die Pflicht; drei verlangt man vergebens.</summary>
    [HighsFact]
    [Trait("Kategorie", "Lang")]
    public void Beweist_dass_ein_Wunsch_unmoeglich_ist()
    {
        Nachoptimierauftrag auftrag = Auftrag(Testdaten.Datei("Verbandsliga_Rheinland_Süd-West (1).xml"));
        Dictionary<Kostenkriterium, int> wuensche = auftrag.Einteilung.A.Where(Stufeneinteilung.HatAnzahl).ToDictionary(k => k, k => k switch { Kostenkriterium.Heimkoppel => 1, Kostenkriterium.Pflichtspieltage => 2, _ => 0 });
        using var nach = new Nachoptimierung(auftrag, wuensche, 2);
        Assert.True(SpinWait.SpinUntil(() => nach.Stand().Unmoeglich, Geduld));
        Assert.Empty(nach.Stand().Bewiesen);
    }

    private static Nachoptimierauftrag Auftrag(string datei)
    {
        (Staffel staffel, Berechnungsoptionen optionen, Stufeneinteilung einteilung) = GruppenbeweisTests.WieMeinl(datei);
        IReadOnlyList<Spiel> plan = [];
        using (var suche = new Abkuehlsuche(staffel, optionen, einteilung, [], 2, p => plan = p))
        {
            Assert.True(SpinWait.SpinUntil(() => suche.Bewegung().Versuche.Count >= 2, Geduld));
        }

        return new Nachoptimierauftrag(staffel, optionen, einteilung, [], plan);
    }
}
