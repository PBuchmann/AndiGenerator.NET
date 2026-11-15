// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Persistence.Tests;

/// <summary>
/// Vorgabespiele (predefinedgames) innerhalb der geplanten Runde bleiben in der Schranke mit HiGHS erhalten: Paarung und Termin
/// sind hart festgelegt. Die Beispielklasse „Regionalliga Herren Nord“ hat 26 solche Spiele.
/// </summary>
[Collection(MessungenSammlung.Name)]
public sealed class VorgabespieleSchrankeTests
{
    /// <summary>Zeitgrenze je Stufe der Kette.</summary>
    private static readonly TimeSpan Kette = TimeSpan.FromSeconds(60);

    /// <summary>Zeitgrenze für Stufe C und Feinschliff.</summary>
    private static readonly TimeSpan StufeC = TimeSpan.FromSeconds(5);

    [HighsFactMitReferenz("Regionalliga_Herren_Nord.xml")]
    public void Regionalliga_Vorgabespiele_bleiben_im_Schrankenplan_am_Termin()
    {
        Staffel staffel = Laden("Regionalliga_Herren_Nord.xml");
        Assert.Equal(26, staffel.VorgegebeneSpiele.Count);

        Schrankenbericht bericht = Ligaschranke.Berechnen(staffel, Berechnungsoptionen.Standard, new Highsbruecke(), Kette, zeitStufeC: StufeC);

        Assert.DoesNotContain(bericht.Hinweise, h => h.Contains("Vorgabe", StringComparison.Ordinal));
        Assert.NotEmpty(bericht.Plan);
        foreach (Spiel vorgabe in staffel.VorgegebeneSpiele)
        {
            Assert.Contains(bericht.Plan, s => s.Zeitpunkt == vorgabe.Zeitpunkt && s.Heim == vorgabe.Heim && s.Gast == vorgabe.Gast);
        }
    }

    /// <summary>Lädt die Beispielklasse aus dem Referenzordner (ohne bestehenden Plan).</summary>
    private static Staffel Laden(string datei)
    {
        string pfad = Path.Combine(Testdaten.Referenz, "eingabe", datei);
        DatenKnoten stand = ClickTtNachPlanDaten.Laden(pfad);
        Staffel staffel = StaffelAbbildung.AusPlanDaten(stand);
        return staffel with { BestehenderSpielplan = [] };
    }
}
