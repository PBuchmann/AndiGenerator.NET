// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Persistence.Tests;

/// <summary>
/// Wie viele HiGHS-Rechnungen ein Rechner gleichzeitig trägt (Peter, 15.12.2026): so viele, wie Kerne frei sind und 70 % des
/// Arbeitsspeichers abzüglich 1,5 GB zu je 400 MB reichen – mindestens eine.
/// </summary>
public sealed class RechnerausstattungTests
{
    private const long Gb = 1024L * 1024 * 1024;

    [Theory]
    [InlineData(16, 32, 15)] // genug Speicher: alle Kerne bis auf einen
    [InlineData(16, 8, 10)] // 5,6 GB − 1,5 GB = 4,1 GB zu je 0,4 GB
    [InlineData(4, 16, 3)]
    [InlineData(16, 2, 1)] // knapp: wenigstens eine
    [InlineData(1, 8, 1)]
    public void Kerne_und_Arbeitsspeicher_begrenzen_HiGHS(int kerne, int gb, int erwartet) =>
        Assert.Equal(erwartet, Rechnerausstattung.Gleichzeitig(kerne, gb * Gb));

    [Fact]
    public void Ohne_bekannten_Arbeitsspeicher_zaehlen_nur_die_Kerne() =>
        Assert.Equal(7, Rechnerausstattung.Gleichzeitig(8, 0));

    [Fact]
    public void Dieser_Rechner_hat_mindestens_einen_Platz()
    {
        Assert.InRange(Rechnerausstattung.HighsGleichzeitig, 1, Math.Max(1, Environment.ProcessorCount - 1));
        Assert.Contains("Kerne", Rechnerausstattung.Beschreibung(), StringComparison.Ordinal);
    }
}
