// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation.Tests;

/// <summary>
/// 3-Tage-Abstand und 2 Spiele pro Woche nach der Klasse (Peter, 15.12.2026): ein „kleiner Nachteil“ bei den Wünschen sind 10 %,
/// mindestens 2; schwere Klassen versuchen Grenzen in Schritten von je der Hälfte.
/// </summary>
public sealed class GrenzversuchTests
{
    [Theory]
    [InlineData(0, 2)]
    [InlineData(22, 3)]
    [InlineData(20, 2)]
    [InlineData(60, 6)]
    public void Ein_kleiner_Nachteil_sind_zehn_Prozent_mindestens_zwei(int wuensche, int erlaubt) =>
        Assert.Equal(erlaubt, NormalmodusViewModel.Wunschtoleranz(wuensche));

    [Fact]
    public void Die_Grenze_halbiert_sich_je_Schritt()
    {
        List<int> schritte = [];
        for (int g = NormalmodusViewModel.NaechsteGrenze(18); g > 0; g = NormalmodusViewModel.NaechsteGrenze(g))
        {
            schritte.Add(g);
        }

        Assert.Equal([9, 4, 2, 1], schritte);
        Assert.Equal(0, NormalmodusViewModel.NaechsteGrenze(1));
    }
}
