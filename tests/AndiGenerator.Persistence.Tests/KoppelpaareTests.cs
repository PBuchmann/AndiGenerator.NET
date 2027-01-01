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

namespace AndiGenerator.Persistence.Tests;

/// <summary>Gekoppelte Spiele im Modell des Lösers zählen wie in der Bewertung (01.01.2027).</summary>
public sealed class KoppelpaareTests
{
    /// <summary>
    /// Drei Spiele an einem Wochenende: Ein Paar über zwei Tage gilt nur, wenn die beiden Spiele nebeneinanderliegen und das zweite nicht
    /// schon mit dem nächsten ein Paar ist. Vorher zählte das Modell hier ein bis zwei enge Spiele und Wechsel zu wenig.
    /// </summary>
    /// <param name="nummer">Der Startwert des zufälligen Plans.</param>
    [HighsTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Drei_Spiele_am_Wochenende_zaehlen_wie_in_der_Bewertung(int nummer)
    {
        Staffel staffel = Plansitzung.OeffnenNurImport(Testdaten.Datei("Verbandsliga_Rheinland_Süd-West (1).xml"), Path.GetTempPath()).Staffel with { BestehenderSpielplan = [] };
        IReadOnlyList<Spiel> plan = Zufallsplan.Bilden(staffel, Berechnungsoptionen.Standard, nummer);
        Kostenkriterium[] kriterien = [Kostenkriterium.DreiTageAbstand, Kostenkriterium.ZweiSpieleProWoche, Kostenkriterium.WechselFenster];
        double[] echt = Stufeneinteilung.Anzahlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, Berechnungsoptionen.Standard)).Anzahl;

        Dictionary<Kostenkriterium, int>? modell = Ligaschranke.ImModellZaehlen(staffel, plan, Berechnungsoptionen.Standard, new Cpsatbruecke(2), kriterien);

        Assert.NotNull(modell);
        Assert.True(echt[(int)Kostenkriterium.DreiTageAbstand] > 0);
        Assert.Equal(kriterien.Select(k => (int)echt[(int)k]), kriterien.Select(k => modell.GetValueOrDefault(k, -1)));
    }
}
