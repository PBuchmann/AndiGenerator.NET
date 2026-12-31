// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Persistence.ClickTt;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Persistence.Tests;

/// <summary>Einteilungen in vier Stufen mit eigenen Punkten und die Startbelegungen des Expertenmodus.</summary>
public class StartbelegungTests
{
    private static readonly Berechnungsoptionen Optionen = Berechnungsoptionen.Standard;

    [Fact]
    public void Punkte_lassen_sich_speichern_und_lesen()
    {
        Stufeneinteilung e = GuterPlan("dttb").MitPunkten(Kostenkriterium.DreiTageAbstand, 45).MitPunkten(Kostenkriterium.WechselFenster, 9);

        Stufeneinteilung gelesen = Stufeneinteilung.Lesen(e.Text())!;

        Assert.Equal(e.Text(), gelesen.Text());
        Assert.Equal(45, gelesen.Vorgabengewicht(Kostenkriterium.DreiTageAbstand));
        Assert.Equal(9, gelesen.Feinpunkte(Kostenkriterium.WechselFenster));
        Assert.Equal((3, 97), (gelesen.Vorgabengewicht(Kostenkriterium.Ausweichtermine), gelesen.Wiederholungsgewicht(Kostenkriterium.Ausweichtermine)));
    }

    [Theory]
    [InlineData("Q:WechselSerie=0")]
    [InlineData("Q:WechselSerie=101")]
    [InlineData("Q:Quatsch=5")]
    [InlineData("Q:WechselSerie=5,WechselSerie=6")]
    [InlineData("F:WechselFenster")]
    [InlineData("D:WechselFenster")]
    public void Ungueltige_Punkte_werden_abgelehnt(string teil) => Assert.Null(Stufeneinteilung.Lesen("A:Hallenbelegung;" + teil));

    /// <summary>Die Startbelegung macht nur sichtbar, womit die Suche ohnehin rechnet.</summary>
    [Fact]
    public void Startbelegungen_wiegen_wie_die_Schwerpunkte()
    {
        foreach (Verband verband in Verband.Alle)
        {
            Stufeneinteilung basis = Verbandsprofil.Gewaehlt(verband, true);
            foreach (Schwerpunkt s in Enum.GetValues<Schwerpunkt>())
            {
                foreach (bool koppeln in new[] { false, true })
                {
                    Stufeneinteilung vier = Startbelegung.InVierStufen(s, basis, koppeln);
                    var alt = new Abkuehlgewichte(Schwerpunkte.Einteilung(s, basis, koppeln), [.. Schwerpunkte.Vorgaben(s, basis, koppeln).Keys], Optionen);
                    var neu = new Abkuehlgewichte(vier, [.. Schwerpunkte.Vorgaben(s, vier, koppeln).Keys], Optionen);

                    Assert.Equal(alt.Raenge, neu.Raenge);
                    Assert.Equal(alt.Gewichte, neu.Gewichte);
                    Assert.Equal(alt.Vorgabengewichte, neu.Vorgabengewichte);
                    Assert.Equal(alt.Lasten, neu.Lasten);
                }
            }
        }
    }

    [Fact]
    public void Umstufen_gibt_die_ueblichen_Punkte_und_nimmt_sie_wieder()
    {
        Stufeneinteilung e = GuterPlan("dttb");
        Assert.Equal(Stufe.C, e.StufeMitFeinschliff(Kostenkriterium.WechselSerie));
        Assert.Equal(Stufe.D, e.StufeMitFeinschliff(Kostenkriterium.WechselFenster));

        Stufeneinteilung wunsch = e.Umstufen(Kostenkriterium.WechselSerie, Stufe.B);
        Assert.Equal(Stufe.B, wunsch.StufeMitFeinschliff(Kostenkriterium.WechselSerie));
        Assert.Same(wunsch, wunsch.MitPunkten(Kostenkriterium.WechselSerie, 7));

        Stufeneinteilung zurueck = wunsch.Umstufen(Kostenkriterium.WechselSerie, Stufe.C);
        Assert.Equal(50, zurueck.Vorgabengewicht(Kostenkriterium.WechselSerie));
        Assert.Equal(Stufe.D, zurueck.Umstufen(Kostenkriterium.WechselSerie, Stufe.D).StufeMitFeinschliff(Kostenkriterium.WechselSerie));
        Assert.Same(e, e.Umstufen(Kostenkriterium.Spieltaglaenge, Stufe.C));
    }

    [Fact]
    public void Wie_Meinl_gibt_es_nur_wo_seine_Wertung_bekannt_ist()
    {
        Domain.Stammdaten.Staffel staffel = StaffelAbbildung.AusPlanDaten(ClickTtNachPlanDaten.Laden(Testdaten.Datei("4__Kreisklasse_Gruppe_A (1).xml")));
        Assert.Contains(Startbelegung.Fuer(staffel, Optionen, Verband.Finden("dttb")), b => b.Einteilung.WieMeinl);
        Assert.DoesNotContain(Startbelegung.Fuer(staffel, Optionen, Verband.Rttvr), b => b.Einteilung.WieMeinl);
        Assert.Equal("Bester Plan", Startbelegung.Fuer(staffel, Optionen, Verband.Rttvr)[0].Name);
    }

    private static Stufeneinteilung GuterPlan(string verband) =>
        Startbelegung.InVierStufen(Schwerpunkt.Wuensche, Verbandsprofil.Gewaehlt(Verband.Finden(verband), true), true);
}
