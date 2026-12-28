// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Persistence.Tests;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Qualitätsansicht mit vier Stufen: Startbelegung wählen, Kriterien umstufen, Punkte ändern, nicht zählen lassen.</summary>
public sealed class StufenansichtTests : IDisposable
{
    private readonly string ordner = Path.Combine(Path.GetTempPath(), "andigen-stufen-" + Guid.NewGuid().ToString("N"));
    private readonly string datei;
    private readonly HauptfensterViewModel hf;

    public StufenansichtTests()
    {
        Directory.CreateDirectory(Path.Combine(ordner, "daten"));
        datei = Path.Combine(ordner, "daten", "staffel.xml");
        File.Copy(Path.Combine(Testdaten.Referenz, "datendialoge", "D01_Allgemein.xml"), datei);
        hf = new HauptfensterViewModel(new TestOberflaeche { DateiZumOeffnen = datei }, () => throw new InvalidOperationException("Keine Fenster im Test"), Path.Combine(ordner, "basis"), null);
        hf.ExpertenmodusFuerDieseSitzung();
    }

    private string Gespeichert => Plansitzung.Oeffnen(datei, Path.Combine(ordner, "basis")).GespeicherteKriterienstufen;

    public void Dispose()
    {
        hf.Dispose();
        try
        {
            Directory.Delete(ordner, recursive: true);
        }
        catch (IOException)
        {
            // Aufräumen ist nicht Teil des Tests.
        }
    }

    [Fact]
    public async Task Startbelegung_fuellt_die_Stufen_und_laesst_sich_aendern()
    {
        await hf.OeffnenCommand.ExecuteAsync(null);
        await hf.Einrichtung!.AbschliessenCommand.ExecuteAsync(null);
        hf.AutomodusCommand.Execute(null);
        QualitaetAnsichtViewModel q = Ansicht();
        Assert.True(q.VierStufen && q.Bearbeitbar && !q.IstGeaendert);
        Assert.Equal("Guter Plan", q.Belegung);
        Assert.Contains(q.Zeilen, z => z.IstD);
        Assert.Empty(Gespeichert);

        // Punkte: nur in C und D, Unsinn bleibt ohne Wirkung.
        Assert.All(q.Zeilen, z => Assert.Equal(z.IstEinstufbar && (z.IstC || z.IstD), z.HatPunktfeld));
        Qualitaetszeile serie = Zeile(q, Kostenkriterium.WechselSerie);
        serie.Punkte = "nix";
        Assert.Equal("1", serie.Punkte);
        serie.Punkte = "40";
        await Bis(() => q.IstGeaendert);
        Assert.Equal(40, hf.Einteilung.Vorgabengewicht(Kostenkriterium.WechselSerie));
        Assert.Contains("WechselSerie=40", Gespeichert, StringComparison.Ordinal);

        // Umstufen und zurücksetzen: Die Startbelegung ist keine eigene Einteilung und wird nicht gespeichert.
        Zeile(q, Kostenkriterium.WechselFenster).EinstufenBCommand.Execute(null);
        await Bis(() => Zeile(q, Kostenkriterium.WechselFenster).IstB);
        Assert.False(Zeile(q, Kostenkriterium.WechselFenster).HatPunktfeld);
        q.ZuruecksetzenCommand.Execute(null);
        await Bis(() => !q.IstGeaendert);
        Assert.True(Zeile(q, Kostenkriterium.WechselFenster).IstD);
        Assert.Empty(Gespeichert);

        q.Belegung = "Ausgewogen";
        await Bis(() => Gespeichert.Length > 0 && !q.IstGeaendert);
        Assert.Equal("Ausgewogen", q.Belegung);
    }

    [Fact]
    public async Task Ein_Kriterium_laesst_sich_weglassen_und_wieder_zaehlen()
    {
        await hf.OeffnenCommand.ExecuteAsync(null);
        await hf.Einrichtung!.AbschliessenCommand.ExecuteAsync(null);
        hf.AutomodusCommand.Execute(null);
        QualitaetAnsichtViewModel q = Ansicht();

        Zeile(q, Kostenkriterium.ZweiSpieleProWoche).WeglassenCommand.Execute(null);
        Weggelassen weg = Assert.Single(q.NichtGezaehlt);
        Assert.DoesNotContain(q.Zeilen, z => z.Kriterium == Kostenkriterium.ZweiSpieleProWoche);

        weg.ZaehlenCommand.Execute(null);
        Assert.Empty(q.NichtGezaehlt);
        Assert.Contains(q.Zeilen, z => z.Kriterium == Kostenkriterium.ZweiSpieleProWoche);
    }

    private static Qualitaetszeile Zeile(QualitaetAnsichtViewModel q, Kostenkriterium k) => q.Zeilen.Single(z => z.Kriterium == k);

    private static async Task Bis(Func<bool> bedingung)
    {
        for (int i = 0; i < 100 && !bedingung(); i++)
        {
            await Task.Delay(50);
        }

        Assert.True(bedingung());
    }

    private static IEnumerable<object> Listen(Dock.Model.Core.IDockable wurzel) =>
        wurzel is Dock.Model.Core.IDock { VisibleDockables: { } kinder } ? kinder.SelectMany(Listen).Append(wurzel) : [wurzel];

    private QualitaetAnsichtViewModel Ansicht()
    {
        hf.QualitaetsansichtCommand.Execute(null);
        QualitaetAnsichtViewModel q = Assert.Single(Listen(hf.Layout).OfType<QualitaetAnsichtViewModel>());
        q.Quelle = PlanQuelle.ClickTt;
        return q;
    }
}
