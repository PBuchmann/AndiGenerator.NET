// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Kern;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Was die Rechenkerne tun, auf der Seite „Ihr Plan“.</summary>
public sealed class SuchspurTests
{
    [Fact]
    public void Spur_zeigt_Balken_Bilanz_und_Loeser()
    {
        Suchspurbild erstes = Suchspur.Bilden(new Suchbewegung(1_000, [0.1, 0], []), loeser: true);
        Assert.Equal("1.000 Pläne geprüft, daneben rechnet der Löser", erstes.Text);
        Assert.EndsWith("beginnt der nächste Versuch.", erstes.Hinweis, StringComparison.Ordinal);
        Suchspurbild bild = Suchspur.Bilden(new Suchbewegung(2_401_000, [0.25, 1], [true, false, false]), loeser: false);
        Assert.Equal([25, 100], bild.Kerne.Select(k => k.Prozent));
        Assert.Equal("2,4 Mio. Pläne geprüft", bild.Text);
        Assert.EndsWith(Environment.NewLine + "3 Versuche beendet, 1 mit besserem Plan.", bild.Hinweis, StringComparison.Ordinal);
    }
}
