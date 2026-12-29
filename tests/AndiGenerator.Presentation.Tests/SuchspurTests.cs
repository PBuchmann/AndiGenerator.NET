// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Kern;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Was die Rechenkerne tun, auf der Seite „Ihr Plan“.</summary>
public sealed class SuchspurTests
{
    [Fact]
    public void Spur_zeigt_Abstand_zum_besten_Plan_und_Tempo()
    {
        var spur = new Suchspur();
        Suchspurbild erstes = spur.Aufnehmen(TimeSpan.FromSeconds(1), new Suchbewegung(1_000, 2, 0, [500, 0]));
        Assert.All(erstes.Kerne, k => Assert.True(double.IsNaN(k[0]))); // noch kein bester Plan
        Suchspurbild bild = spur.Aufnehmen(TimeSpan.FromSeconds(3), new Suchbewegung(2_401_000, 3, 200, [300, 200]));
        Assert.Equal([1.5, 0.5], bild.Kerne[0]);
        Assert.Equal(0, bild.Kerne[1][^1]);
        Assert.Equal("2 Kerne · 2,4 Mio. Pläne geprüft, 1,2 Mio. je Sekunde · 3 Anläufe", bild.Text);
        for (int i = 0; i < 300; i++)
        {
            bild = spur.Aufnehmen(TimeSpan.FromSeconds(4 + i), new Suchbewegung(3_000_000, 3, 200, [300, 200]));
        }

        Assert.Equal(61, bild.Kerne[0].Count); // eine Minute, eine Messung je Sekunde
        Assert.Equal((60, 0), (bild.Alter[0], bild.Alter[^1]));
    }

    [Fact]
    public void Hoehe_ist_logarithmisch()
    {
        Assert.Equal(0, Suchspurbild.Hoehe(-0.1));
        Assert.Equal(1, Suchspurbild.Hoehe(50));
        Assert.InRange(Suchspurbild.Hoehe(0.09), 0.3, 0.35);
    }
}
