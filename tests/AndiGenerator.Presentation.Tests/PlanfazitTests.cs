// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Der Kopf der Pläne zur Wahl (Peter, 26.12.2026): wie weit, wie gut, warten oder nehmen.</summary>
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
    public void Ausgereizt_heisst_fertig_und_wartend_hat_keine_Empfehlung()
    {
        Planfazit fertig = Bilden(Schwerpunktzustand.Ausgereizt, 200);
        Assert.Equal((Planfazit.Fertig, Planrat.Nehmen), (fertig.Stufe, fertig.Rat));

        Planfazit wartet = Bilden(Schwerpunktzustand.Wartet, 0, spielbar: null);
        Assert.Equal(0, wartet.Stufe);
        Assert.False(wartet.HatEmpfehlung);
    }

    [Fact]
    public void Ein_nicht_spielbarer_Plan_wird_nie_empfohlen()
    {
        Assert.Equal(Planrat.Warten, Bilden(Schwerpunktzustand.Rechnet, 110, spielbar: false).Rat);
        Assert.Equal(Planrat.Warten, Bilden(Schwerpunktzustand.Ausgereizt, 200, spielbar: false).Rat);
    }

    [Fact]
    public void Ein_ueberholter_Plan_verweist_auf_den_anderen()
    {
        Planfazit f = Planfazit.Bilden(Lauf(Schwerpunktzustand.Ueberholt, 60), true, true, "Ausgewogen", true, Ruhe);
        Assert.Contains("„Ausgewogen“", f.Optimierung, StringComparison.Ordinal);
        Assert.Contains("„Ausgewogen“", f.Empfehlung, StringComparison.Ordinal);
    }

    [Fact]
    public void Frueh_beendet_sagt_dass_mehr_Zeit_geholfen_haette()
    {
        Planfazit frueh = Planfazit.Bilden(Lauf(Schwerpunktzustand.Rechnet, 5), false, true, string.Empty, true, Ruhe);
        Assert.Contains("mehr Zeit", frueh.Empfehlung, StringComparison.Ordinal);
        Assert.DoesNotContain("mehr Zeit", Planfazit.Bilden(Lauf(Schwerpunktzustand.Rechnet, 110), false, true, string.Empty, true, Ruhe).Empfehlung, StringComparison.Ordinal);
    }

    private static Planfazit Bilden(Schwerpunktzustand zustand, int sekunden, bool? spielbar = true) =>
        Planfazit.Bilden(Lauf(zustand, sekunden), true, true, string.Empty, spielbar, Ruhe);

    private static Schwerpunktlauf Lauf(Schwerpunktzustand zustand, int sekunden) =>
        new(Schwerpunkt.Ausgewogen, [], null, zustand, TimeSpan.FromSeconds(sekunden), null, null, null);
}
