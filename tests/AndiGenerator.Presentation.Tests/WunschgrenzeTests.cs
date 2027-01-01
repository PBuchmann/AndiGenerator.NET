// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Wünsche beim Nachoptimieren: „Weniger davon“ und „Halten“.</summary>
public sealed class WunschgrenzeTests
{
    [Fact]
    public void Ein_Fuenftel_weniger_bis_zur_bewiesenen_Grenze()
    {
        var w = new Wunschgrenze(Kostenkriterium.WechselSerie, new Zielfarbe(Zielart.Guete, 0), 20, 14);
        Assert.Equal("Lange Serien höchstens 20", w.Text);
        Assert.Equal([16, 14, 14], new[] { w.Weniger(), w.Weniger().Weniger(), w.Weniger().Weniger().Weniger() }.Select(x => x.Hoechstens));
        Assert.Equal((true, false), (w.Weniger().KannWeniger, w.Weniger().Weniger().KannWeniger));
        Assert.Equal((24, 3, 1), (w.Mehr().Hoechstens, (w with { Hoechstens = 2 }).Mehr().Hoechstens, (w with { Hoechstens = 0 }).Mehr().Hoechstens));

        // Der Name eines gefundenen Plans stimmt auch, wenn der Wunsch nicht ganz zu schaffen war.
        Assert.Equal(("Lange Serien max. 20", "Lange Serien max. 23"), (w.Planname(18), w.Planname(23)));
    }
}
