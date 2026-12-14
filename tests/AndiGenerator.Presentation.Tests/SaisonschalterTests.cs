// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Die Schalter unter den Tachos zählen je Gewicht genau so viel wie der Tacho (Peter, 29.11.2026).</summary>
public sealed class SaisonschalterTests
{
    /// <summary>Für alle Referenzstaffeln mit Plan: Summe der Schalter je Gewicht = Verstöße im Tacho.</summary>
    [Fact]
    public void Schalter_zaehlen_wie_die_Tachos()
    {
        foreach (string pfad in Directory.GetFiles(Path.Combine(Testdaten.Referenz, "eingabe"), "*.xml"))
        {
            DatenKnoten stand = ClickTtNachPlanDaten.Laden(pfad);
            string aend = Path.ChangeExtension(pfad, ".modifications");
            if (File.Exists(aend))
            {
                stand.Zusammenfuehren(PlanDatenDatei.Laden(aend));
            }

            Staffel st = StaffelAbbildung.AusPlanDaten(stand);
            if (st.BestehenderSpielplan.Count == 0)
            {
                continue;
            }

            Berechnungsoptionen o = Berechnungsoptionen.Standard;
            Planbewertung b = Referenzbewertung.Bewerten(st, o);
            Stufeneinteilung e = Stufeneinteilung.Standard;
            IReadOnlyList<Qualitaetskriterium> q = Planqualitaet.Kriterien(b, e);
            (double[] anzahl, _) = Stufeneinteilung.Anzahlen(b);
            Dictionary<Kostenkriterium, int> an = Enum.GetValues<Kostenkriterium>().Where(Stufeneinteilung.HatAnzahl).ToDictionary(k => k, k => (int)Math.Round(anzahl[(int)k]));
            Saisonmatrix m = Saisonmatrixbau.Bauen(st.BestehenderSpielplan, [.. b.Mannschaften.Select(x => x.Name)], Referenzbewertung.Fundstellen(st, o), b.Zusatz?.Pausen, e, an, new HashSet<Kostenkriterium>(), null);
            foreach (char s in "ABC")
            {
                int tacho = q.Where(x => x.Kriterium is Kostenkriterium k && Stufeneinteilung.HatAnzahl(k) && x.Stufe[0] == s).Sum(x => x.Anzahl ?? 0);
                int schalter = m.Arten.Where(x => x.Stufe.ToString()[0] == s).Sum(x => x.Anzahl);
                Assert.True(tacho == schalter, $"{Path.GetFileName(pfad)} {s}: Tacho {tacho}, Schalter {schalter}");
            }
        }
    }
}
