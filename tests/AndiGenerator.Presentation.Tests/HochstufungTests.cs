// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation.Tests;

/// <summary>
/// 3-Tage-Abstand und 2 Spiele pro Woche zusammen in die Pflicht (Peter, 16.12.2026): nur, wenn die Pflicht nicht schlechter
/// wird und die Wünsche um höchstens 10 % (mindestens 2) steigen – sonst zeigt das Programm den Preis.
/// </summary>
public sealed class HochstufungTests
{
    private static readonly Kostenkriterium[] Kriterien = [Kostenkriterium.DreiTageAbstand, Kostenkriterium.ZweiSpieleProWoche];

    [Fact]
    public void Lohnt_bei_wenig_mehr_Wuenschen()
    {
        Stufeneinteilung e = Stufeneinteilung.Standard;
        Kostenkriterium wunsch = e.B[0];
        Dictionary<Kostenkriterium, int> jetzt = new() { [Kostenkriterium.DreiTageAbstand] = 6, [Kostenkriterium.ZweiSpieleProWoche] = 4, [wunsch] = 20 };
        Dictionary<Kostenkriterium, int> alsPflicht = new() { [wunsch] = 22 };

        Hochstufungsergebnis h = Hochstufung.Pruefen(Kriterien, e, jetzt, 0, (alsPflicht, 0));

        Assert.True(h.Lohnt);
        Assert.Equal(10, h.Vorher);
        Assert.Equal(0, h.Nachher);
    }

    [Fact]
    public void Lohnt_nicht_bei_mehr_Pflicht_oder_vielen_Wuenschen()
    {
        Stufeneinteilung e = Stufeneinteilung.Standard;
        Kostenkriterium wunsch = e.B[0];
        Dictionary<Kostenkriterium, int> jetzt = new() { [Kostenkriterium.DreiTageAbstand] = 15, [wunsch] = 46 };

        Hochstufungsergebnis teuer = Hochstufung.Pruefen(Kriterien, e, jetzt, 1, (new Dictionary<Kostenkriterium, int> { [wunsch] = 70 }, 1));
        Hochstufungsergebnis pflicht = Hochstufung.Pruefen(Kriterien, e, jetzt, 1, (new Dictionary<Kostenkriterium, int> { [wunsch] = 46 }, 2));

        Assert.False(teuer.Lohnt);
        Assert.False(pflicht.Lohnt);
        Assert.Contains("46 → 70", teuer.Preis(), StringComparison.Ordinal);
    }
}
