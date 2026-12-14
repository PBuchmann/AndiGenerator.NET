// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Persistence.Tests;

/// <summary>Die Fundstellen der Verstöße (Saisonmatrix, Peter 28.11.2026) passen zur Bewertung und zu den Spielen.</summary>
public sealed class FundstellenTests
{
    /// <summary>Kostenarten, die je Verstoß genau eine Fundstelle haben.</summary>
    private static readonly MannschaftsKostenart[] JeVerstoss =
    [
        MannschaftsKostenart.Sperrtermine, MannschaftsKostenart.Ausweichtermine, MannschaftsKostenart.DreiTageAbstand,
        MannschaftsKostenart.ZweiSpieleProWoche, MannschaftsKostenart.WechselHeimAuswaerts, MannschaftsKostenart.SechzigKilometerRegel,
        MannschaftsKostenart.Setzliste,
    ];

    /// <summary>Je Mannschaft und Kostenart so viele Fundstellen wie Verstöße, und jede liegt an einem Spiel der Mannschaft.</summary>
    /// <param name="datei">Die Staffel (mit Plan).</param>
    [Theory]
    [InlineData("R21_Verbandsoberliga (1).xml")]
    [InlineData("R3_Damen_Bezirksoberliga_Rheinhessen (1).xml")]
    public void Fundstellen_passen_zur_Bewertung(string datei)
    {
        Staffel r = Laden(datei);
        Staffel staffel = r with { Setzliste = new Setzliste(true, [.. r.Mannschaften.Select((m, i) => new Setzlisteneintrag(m.Name, i))]) };
        Planbewertung bewertung = Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard);
        IReadOnlyList<Fundstelle> fundstellen = Referenzbewertung.Fundstellen(staffel, Berechnungsoptionen.Standard);

        Assert.NotEmpty(fundstellen);
        foreach (Mannschaftsbewertung m in bewertung.Mannschaften)
        {
            HashSet<DateOnly> tage = [.. staffel.BestehenderSpielplan.Where(s => s.Zeitpunkt is not null && (s.Heim == m.Name || s.Gast == m.Name)).Select(s => DateOnly.FromDateTime(s.Zeitpunkt!.Value))];
            foreach (MannschaftsKostenart art in JeVerstoss)
            {
                List<Fundstelle> eigene = [.. fundstellen.Where(f => f.Mannschaft == m.Name && f.Art == art)];
                Assert.Equal(Math.Max(0, m.JeKostenart[(int)art].Anzahl), eigene.Count);
                Assert.All(eigene, f => Assert.Contains(DateOnly.FromDateTime(f.Von), tage));
                Assert.All(eigene, f => Assert.Contains(DateOnly.FromDateTime(f.Bis), tage));
            }

            // Hin/Rück-Abstand: nur Paarungen außerhalb des Solls (wie im Diagramm), Hin- und Rückspiel an Spielen der Mannschaft.
            List<Fundstelle> abstand = [.. fundstellen.Where(f => f.Mannschaft == m.Name && f.Art == MannschaftsKostenart.AbstandHeimAuswaerts)];
            Assert.All(abstand, f => Assert.True(f.Von < f.Bis && tage.Contains(DateOnly.FromDateTime(f.Von)) && tage.Contains(DateOnly.FromDateTime(f.Bis))));

            // … und so viele, wie Automodus und Bewertung zählen (Peter, 28.11.2026).
            Assert.Equal(bewertung.AbstandAnzahl(bewertung.Mannschaften.ToList().IndexOf(m)), abstand.Count);
        }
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

        return StaffelAbbildung.AusPlanDaten(stand);
    }
}
