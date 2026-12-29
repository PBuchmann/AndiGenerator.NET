// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Kern;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Was die Rechenkerne tun, auf der Seite „Ihr Plan“.</summary>
public sealed class SuchspurTests
{
    [Fact]
    public void Spur_zeigt_Balken_Versuche_und_Loeser()
    {
        Suchspurbild erstes = Suchspur.Bilden(new Suchbewegung(1_000, [0.1, 0], []), loeser: true);
        Assert.False(erstes.HatVersuche);
        Assert.Contains("daneben rechnet der Löser", erstes.Text, StringComparison.Ordinal);
        Suchspurbild bild = Suchspur.Bilden(new Suchbewegung(2_401_000, [0.25, 1], [true, false, false]), loeser: false);
        Assert.Equal([25, 100], bild.Kerne.Select(k => k.Prozent));
        Assert.Equal([true, false, false], bild.Versuche.Select(v => v.Besser));
        Assert.Equal("2,4 Mio. Pläne geprüft", bild.Text);
        Assert.Equal("3 Versuche beendet, 1 mit besserem Plan", bild.Bilanz);
    }

    [Fact]
    public void Nur_die_letzten_Versuche_stehen_da()
    {
        Suchspurbild bild = Suchspur.Bilden(new Suchbewegung(1, [0], [.. Enumerable.Repeat(false, 70)]), loeser: false);
        Assert.Equal(60, bild.Versuche.Count);
        Assert.StartsWith("Versuch 70:", bild.Versuche[^1].Hinweis, StringComparison.Ordinal);
        Assert.Equal("70 Versuche beendet, keiner mit besserem Plan", bild.Bilanz);
    }
}
