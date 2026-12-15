// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Persistence.ClickTt;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Persistence.Tests;

/// <summary>
/// Sperrtermine als Pflicht oder Wunsch je Mannschaft (Peter, 15.12.2026): Wer mehr als ein Viertel der möglichen Spieltage
/// sperrt, dessen Sperrtermine zählen als Wunsch (<see cref="Kostenkriterium.SperrtermineViele"/>, Standard B), die übrigen als
/// Pflicht (<see cref="Kostenkriterium.Sperrtermine"/>, Standard A).
/// </summary>
public sealed class SperrtermineTests
{
    [Fact]
    public void Wer_mehr_als_ein_Viertel_der_Spieltage_sperrt_hat_viele_Sperrtermine()
    {
        Staffel staffel = Laden("R21_Verbandsoberliga (1).xml");

        bool[] viele = Sperrterminregel.Viele(staffel);

        Assert.Equal(7, viele.Count(v => v));
        int t = Array.IndexOf(viele, false);
        Assert.StartsWith("sperrt ", Sperrterminregel.Grund(staffel, t), StringComparison.Ordinal);
        Assert.All(Sperrterminregel.Viele(Laden("R04_1__Kreisklasse_Gruppe_A (1).xml")), v => Assert.False(v));
        Assert.Single(Sperrterminregel.Viele(Laden("R09_2__Kreisklasse (8).xml")), v => v); // eine Mannschaft mit 178
    }

    [Fact]
    public void Bewertung_und_Kern_teilen_die_Sperrtermine_gleich()
    {
        Staffel staffel = Laden("R21_Verbandsoberliga (1).xml");
        Planbewertung b = Referenzbewertung.Bewerten(staffel, Berechnungsoptionen.Standard);
        bool[] viele = Sperrterminregel.Viele(staffel);
        int s = (int)Kostenkriterium.Sperrtermine;
        int wenigeErwartet = b.Mannschaften.Where((_, i) => !viele[i]).Sum(m => Math.Max(0, m.JeKostenart[s].Anzahl));
        int vieleErwartet = b.Mannschaften.Where((_, i) => viele[i]).Sum(m => Math.Max(0, m.JeKostenart[s].Anzahl));

        (double[] anzahl, _) = Stufeneinteilung.Anzahlen(b);

        Assert.True(wenigeErwartet + vieleErwartet > 0);
        Assert.Equal(wenigeErwartet, anzahl[s]);
        Assert.Equal(vieleErwartet, anzahl[(int)Kostenkriterium.SperrtermineViele]);
        Assert.Equal(viele, b.Zusatz!.VieleSperrtermine);
    }

    [Fact]
    public void Gespeicherte_Einteilungen_bekommen_die_vielen_Sperrtermine_hoechstens_als_Wunsch()
    {
        Assert.Equal(Stufe.A, Stufeneinteilung.Standard.StufeVon(Kostenkriterium.Sperrtermine));
        Assert.Equal(Stufe.B, Stufeneinteilung.Standard.StufeVon(Kostenkriterium.SperrtermineViele));

        Assert.Equal(Stufe.B, Stufeneinteilung.AusText("A:Hallenbelegung;B:Sperrtermine").StufeVon(Kostenkriterium.SperrtermineViele));
        Assert.Equal(Stufe.B, Stufeneinteilung.AusText("A:Hallenbelegung,Sperrtermine;B:ParalleleSpiele").StufeVon(Kostenkriterium.SperrtermineViele));
        Stufeneinteilung inC = Stufeneinteilung.AusText("A:Hallenbelegung;C:Setzliste,Sperrtermine,Spielverteilung");
        Assert.Equal(inC.C.ToList().IndexOf(Kostenkriterium.Sperrtermine) + 1, inC.C.ToList().IndexOf(Kostenkriterium.SperrtermineViele));
        Assert.Equal(Stufe.A, Stufeneinteilung.AusText("A:SperrtermineViele;B:Sperrtermine").StufeVon(Kostenkriterium.SperrtermineViele));
    }

    private static Staffel Laden(string datei)
    {
        string pfad = Path.Combine(Testdaten.Referenz, "eingabe", datei);
        DatenKnoten stand = ClickTtNachPlanDaten.Laden(pfad);
        return StaffelAbbildung.AusPlanDaten(stand);
    }
}
