// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Persistence.Tests;

/// <summary>
/// Lücken der Schranke geschlossen (Peter, 08.11.2026): halbe Doppelrunde (je Paarung zwei Spiele, je Richtung eins), Vorgabespiele
/// bei Halbrunde, vereinsinterne Spiele am Anfang bei der Doppelrunde.
/// </summary>
[Collection(MessungenSammlung.Name)]
public sealed class HalbeDoppelrundeTests
{
    /// <summary>Zeitgrenze je Stufe der Kette.</summary>
    private static readonly TimeSpan Kette = TimeSpan.FromSeconds(60);

    /// <summary>Zeitgrenze für Stufe C (hier unwichtig).</summary>
    private static readonly TimeSpan StufeC = TimeSpan.FromSeconds(1);

    [HighsFact]
    public void Halbe_Doppelrunde_hat_eine_Schranke_und_einen_gueltigen_Plan()
    {
        Staffel staffel = Laden("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml");
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard with { Rundenplanung = Rundenplanung.Halbrunde, Doppelrunde = true };

        Schrankenbericht bericht = Ligaschranke.Berechnen(staffel, optionen, new Highsbruecke(), Kette, zeitStufeC: StufeC);

        Assert.DoesNotContain(bericht.Hinweise, h => h.Contains("Doppelrunde", StringComparison.Ordinal));
        Assert.NotNull(bericht.SchrankeA);
        Assert.NotNull(bericht.SchrankeB);

        // Je Paarung zwei Spiele, je Richtung eins (dieselbe Richtung nicht in derselben Hälfte der Doppelrunde).
        List<Spiel> plan = [.. bericht.Plan.Where(s => s.Zeitpunkt is not null)];
        Assert.Equal(bericht.Plan.Count, plan.Count);
        Assert.All(plan.GroupBy(s => (string.CompareOrdinal(s.Heim, s.Gast) < 0 ? s.Heim : s.Gast, string.CompareOrdinal(s.Heim, s.Gast) < 0 ? s.Gast : s.Heim)), p => Assert.Equal(2, p.Count()));
        Assert.All(plan.GroupBy(s => (s.Heim, s.Gast)), r => Assert.Single(r));

        // Der Plan ist gültig und hat die Werte der Schranke.
        Planbewertung b = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen);
        Stufenwert wert = Stufeneinteilung.Standard.Zaehlen(b);
        Assert.Equal(0, wert.Harte);
        Assert.Equal((bericht.SchrankeA, bericht.SchrankeB), (wert.A, wert.B));
    }

    [HighsFact]
    [Trait("Kategorie", "Lang")]
    public void Vorgabespiele_bleiben_bei_der_Halbrunde_am_Termin()
    {
        Staffel staffel = Laden("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml");
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard with { Rundenplanung = Rundenplanung.Halbrunde };
        Schrankenbericht ohne = Ligaschranke.Berechnen(staffel, optionen, new Highsbruecke(), Kette, zeitStufeC: StufeC);

        // Drei Spiele eines anderen gültigen Plans als Vorgabe: Sie liegen dann auch im Plan der Schranke an ihrem Termin.
        Spiel[] vorgaben = [.. Kernoptimierung.Optimieren(staffel, optionen, "15", 200, startwert: 1).Spiele.Where(s => s.Zeitpunkt is not null).Take(3)];
        Schrankenbericht mit = Ligaschranke.Berechnen(staffel with { VorgegebeneSpiele = vorgaben }, optionen, new Highsbruecke(), Kette, zeitStufeC: StufeC);

        Assert.NotEmpty(ohne.Plan);
        Assert.DoesNotContain(mit.Hinweise, h => h.StartsWith("Vorgabespiele passen", StringComparison.Ordinal) || h.StartsWith("Ein Vorgabespiel", StringComparison.Ordinal));
        Assert.All(vorgaben, v => Assert.Contains(mit.Plan, s => s.Heim == v.Heim && s.Gast == v.Gast && s.Zeitpunkt == v.Zeitpunkt));

        // Zwei Vorgabespiele derselben Paarung passen nicht zur Halbrunde (ein Spiel je Paarung): Der Grund steht im Bericht.
        List<Spiel> beide = [.. Kernoptimierung.Optimieren(staffel, Berechnungsoptionen.Standard, "15", 200, startwert: 1).Spiele.Where(s => s.Zeitpunkt is not null)];
        Spiel erstes = beide[0];
        Spiel zurueck = beide.First(s => s.Heim == erstes.Gast && s.Gast == erstes.Heim);
        Schrankenbericht falsch = Ligaschranke.Berechnen(staffel with { VorgegebeneSpiele = [erstes, zurueck] }, optionen, new Highsbruecke(), Kette, zeitStufeC: StufeC);
        Assert.Contains(falsch.Hinweise, h => h.StartsWith("Vorgabespiele passen nicht zur Rundenplanung", StringComparison.Ordinal));
    }

    [HighsFact]
    public void Vereinsinterne_Spiele_am_Anfang_zaehlt_das_Modell_bei_Doppelrunde_wie_die_Bewertung()
    {
        Staffel staffel = Laden("R25_Liga mit 2 Mannschaften aus einem Verein.xml");
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard with { Doppelrunde = true };
        IReadOnlyList<Spiel> plan = Kernoptimierung.Optimieren(staffel, optionen, "15", 200, startwert: 1).Spiele;
        int echt = (int)Stufeneinteilung.Anzahlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen)).Anzahl[(int)Kostenkriterium.VereinsinterneSpieleAmAnfang];

        Dictionary<Kostenkriterium, int>? modell = Ligaschranke.ImModellZaehlen(staffel, plan, optionen, new Highsbruecke(), [Kostenkriterium.VereinsinterneSpieleAmAnfang]);

        Assert.True(echt > 0, "Der Plan soll Verstöße haben, sonst prüft der Test nichts.");
        Assert.NotNull(modell);
        Assert.Equal(echt, modell[Kostenkriterium.VereinsinterneSpieleAmAnfang]);
    }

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
