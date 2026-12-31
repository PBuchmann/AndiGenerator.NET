// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Der Kopf eines Plans (Peter, 26.12.2026): wie weit, wie gut, warten oder nehmen.</summary>
public sealed class PlanfazitTests
{
    private static readonly TimeSpan Ruhe = TimeSpan.FromMinutes(2);

    [Theory]
    [InlineData(5, 1, Planrat.Warten)]
    [InlineData(45, 2, Planrat.Warten)]
    [InlineData(100, 3, Planrat.Moeglich)]
    public void Je_laenger_nichts_kommt_desto_weiter_ist_die_Optimierung(int sekunden, int stufe, Planrat rat)
    {
        Planfazit f = Bilden(Schwerpunktzustand.Rechnet, sekunden);
        Assert.Equal((stufe, rat), (f.Stufe, f.Rat));
        Assert.Equal(stufe, f.Felder.Count(x => x));
    }

    [Fact]
    public void Ausgereizt_heisst_fertig_und_ohne_Plan_gibt_es_keine_Empfehlung()
    {
        Planfazit fertig = Bilden(Schwerpunktzustand.Ausgereizt, 200);
        Assert.Equal((Planfazit.Fertig, Planrat.Nehmen), (fertig.Stufe, fertig.Rat));

        Assert.False(Bilden(Schwerpunktzustand.Rechnet, 0, spielbar: null).HatEmpfehlung);
    }

    [Fact]
    public void Ein_nicht_spielbarer_Plan_wird_nie_empfohlen()
    {
        Assert.Equal(Planrat.Warten, Bilden(Schwerpunktzustand.Rechnet, 110, spielbar: false).Rat);
        Assert.Equal(Planrat.Warten, Bilden(Schwerpunktzustand.Ausgereizt, 200, spielbar: false).Rat);
    }

    [Fact]
    public void Frueh_beendet_sagt_dass_mehr_Zeit_geholfen_haette()
    {
        Planfazit frueh = Planfazit.Bilden(Lauf(Schwerpunktzustand.Rechnet, 5), false, true, Ruhe);
        Assert.Contains("mehr Zeit", frueh.Empfehlung, StringComparison.Ordinal);
        Assert.DoesNotContain("mehr Zeit", Planfazit.Bilden(Lauf(Schwerpunktzustand.Rechnet, 110), false, true, Ruhe).Empfehlung, StringComparison.Ordinal);
    }

    /// <summary>Geht es bei Koppeln und Serien bewiesen nicht besser, muss niemand mehr warten (Peter, 31.12.2026).</summary>
    [Fact]
    public void Mit_Beweis_geht_es_nur_noch_um_den_Feinschliff()
    {
        Schwerpunktlauf lauf = Lauf(Schwerpunktzustand.Rechnet, 5) with { Bewiesen = [Kostenkriterium.Auswaertskoppel, Kostenkriterium.WechselSerie] };
        Planfazit f = Planfazit.Bilden(lauf, true, true, Ruhe);
        Assert.Equal((1, Planrat.Moeglich), (f.Stufe, f.Rat));
        Assert.Contains("Feinschliff", f.Empfehlung, StringComparison.Ordinal);
        Assert.Equal(Planrat.Warten, Planfazit.Bilden(lauf, true, false, Ruhe).Rat);
    }

    private static Planfazit Bilden(Schwerpunktzustand zustand, int sekunden, bool? spielbar = true) =>
        Planfazit.Bilden(Lauf(zustand, sekunden), true, spielbar, Ruhe);

    private static Schwerpunktlauf Lauf(Schwerpunktzustand zustand, int sekunden) =>
        new(Schwerpunkt.Ausgewogen, [], null, zustand, TimeSpan.FromSeconds(sekunden), null, null);
}
