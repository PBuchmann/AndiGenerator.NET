// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Was sich zwischen zwei besten Plänen geändert hat.</summary>
public sealed class PlanaenderungTests
{
    [Fact]
    public void Es_steht_die_wichtigste_Stufe_zuerst()
    {
        Kriterienwert[] alt = [new(Kostenkriterium.Sperrtermine, 3, Stufe.C), new(Kostenkriterium.Hallenbelegung, 2, Stufe.A)];
        Kriterienwert[] neu = [new(Kostenkriterium.Sperrtermine, 9, Stufe.C), new(Kostenkriterium.Hallenbelegung, 1, Stufe.A)];

        IReadOnlyList<Planaenderung> aenderungen = Planaenderung.Vergleichen(alt, neu);

        Assert.Equal(2, aenderungen.Count);
        Assert.StartsWith("A · ", aenderungen[0].Text, StringComparison.Ordinal);
        Assert.EndsWith("2 → 1", aenderungen[0].Text, StringComparison.Ordinal);
        Assert.True(aenderungen[0].Besser);
        Assert.StartsWith("C · ", aenderungen[1].Text, StringComparison.Ordinal);
        Assert.False(aenderungen[1].Besser);
    }

    [Fact]
    public void Ohne_Stufen_wird_nicht_verglichen()
    {
        Kriterienwert[] kosten = [new(Kostenkriterium.Sperrtermine, 1000)];
        Kriterienwert[] verstoesse = [new(Kostenkriterium.Sperrtermine, 3, Stufe.A)];
        Assert.Empty(Planaenderung.Vergleichen(kosten, verstoesse));
        Assert.Empty(Planaenderung.Vergleichen(null, verstoesse));
    }
}
