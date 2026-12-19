// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Dialog „Über“: Urheber, Rechtshinweise nach GPL-3.0 Abschnitt 5d und Version.</summary>
public sealed class UeberTests
{
    [Fact]
    public async Task Ueber_nennt_Urheber_Lizenz_und_oeffnet_den_Lizenztext()
    {
        var o = new TestOberflaeche();
        var ueber = new UeberViewModel(o, "1.2.3");

        Assert.Equal("Version 1.2.3", ueber.Version);
        Assert.Contains("Andreas Hofmann", UeberViewModel.Original, StringComparison.Ordinal);
        Assert.Contains("Peter Buchmann", UeberViewModel.Portierung, StringComparison.Ordinal);
        Assert.Contains("Claude", UeberViewModel.Entstehung, StringComparison.Ordinal);
        Assert.Contains("GNU General Public License, Version 3", UeberViewModel.Lizenzhinweis, StringComparison.Ordinal);
        Assert.Contains("OHNE JEDE GEWÄHRLEISTUNG", UeberViewModel.Lizenzhinweis, StringComparison.Ordinal);
        Assert.NotEmpty(UeberViewModel.Programm);
        Assert.NotEmpty(UeberViewModel.Beschreibung);
        Assert.Contains("SkiaSharp", UeberViewModel.Drittbibliotheken, StringComparison.Ordinal);

        await ueber.LizenzAnzeigenCommand.ExecuteAsync(null);

        Assert.Equal(new Uri(UeberViewModel.Lizenzadresse), Assert.Single(o.Adressen));
    }

    [Fact]
    public void Version_ohne_Quelltextstand()
    {
        string version = UeberViewModel.VersionVon(typeof(UeberViewModel).Assembly);
        Assert.DoesNotContain('+', version);
        Assert.Matches(@"^\d+\.\d+", version);
    }

    [Fact]
    public void Update_Suche_ist_standardmaessig_an_und_wird_gespeichert()
    {
        var o = new TestOberflaeche();
        string basis = Path.Combine(Path.GetTempPath(), "andigen-ueber-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.False(new UeberViewModel(o, "1.0").HatEinstellungen);
            Assert.True(Programmeinstellungen.Laden(basis).UpdatesSuchen);

            var ueber = new UeberViewModel(o, "1.0", basis);
            Assert.True(ueber.HatEinstellungen);
            Assert.True(ueber.UpdatesSuchen);

            ueber.UpdatesSuchen = false;
            Assert.False(Programmeinstellungen.Laden(basis).UpdatesSuchen);
            Assert.False(new UeberViewModel(o, "1.0", basis).UpdatesSuchen);

            // Der Versuch mit Gedächtnis und Szenarien ist an und bleibt beim Speichern anderer Einstellungen erhalten.
            Assert.True(Programmeinstellungen.Laden(basis).VersuchSzenarien);
            (Programmeinstellungen.Laden(basis) with { VersuchSzenarien = false }).Speichern(basis);
            ueber.UpdatesSuchen = true;
            Assert.False(Programmeinstellungen.Laden(basis).VersuchSzenarien);

            File.WriteAllLines(Path.Combine(basis, Programmeinstellungen.Dateiname), ["unbekannt=1", "updates-suchen=vielleicht"]);
            Assert.True(Programmeinstellungen.Laden(basis).UpdatesSuchen);
            Assert.Empty(o.Meldungen);
        }
        finally
        {
            if (Directory.Exists(basis))
            {
                Directory.Delete(basis, recursive: true);
            }
        }
    }

    [Fact]
    public void Verband_ist_standardmaessig_RTTVR_und_wird_mit_den_Programmeinstellungen_gespeichert()
    {
        string basis = Path.Combine(Path.GetTempPath(), "andigen-verband-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal(Verband.Rttvr, Programmeinstellungen.Laden(basis).GewaehlterVerband);

            (Programmeinstellungen.Laden(basis) with { UpdatesSuchen = false }).Speichern(basis);
            Assert.Contains("verband=rttvr", File.ReadAllLines(Path.Combine(basis, Programmeinstellungen.Dateiname)));

            // Eine unbekannte Kennung gilt als Standard, die übrigen Einstellungen bleiben.
            File.WriteAllLines(Path.Combine(basis, Programmeinstellungen.Dateiname), ["verband=unbekannt", "updates-suchen=nein"]);
            Assert.Equal(Verband.Standard, Programmeinstellungen.Laden(basis).GewaehlterVerband);
            Assert.False(Programmeinstellungen.Laden(basis).UpdatesSuchen);
        }
        finally
        {
            if (Directory.Exists(basis))
            {
                Directory.Delete(basis, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Hauptfenster_zeigt_Ueber()
    {
        var o = new TestOberflaeche();
        string basis = Path.Combine(Path.GetTempPath(), "andigen-ueber-" + Guid.NewGuid().ToString("N"));
        using var hf = new HauptfensterViewModel(o, () => throw new InvalidOperationException("Keine Fenster im Test"), basis, null);

        await hf.UeberCommand.ExecuteAsync(null);

        Assert.Equal(["Über"], o.Aufrufe);
        Assert.StartsWith("Version ", o.Ueber!.Version, StringComparison.Ordinal);
    }
}
