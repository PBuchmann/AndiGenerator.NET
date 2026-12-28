// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Persistence.Tests;
using AndiGenerator.Rendering;
using Dock.Model.Core;

namespace AndiGenerator.Presentation.Tests;

/// <summary>
/// Hauptfenster im Automodus mit HiGHS: Schranke im Leitstand und in der Qualitätsansicht, Kriterien ohne Modell. Laufen
/// allein (<see cref="AlleinSammlung"/>), weil HiGHS unter der Last der parallel laufenden Testklassen sonst nicht
/// rechtzeitig fertig wird; auf win-arm64 übersprungen (kein HiGHS).
/// </summary>
[Collection(AlleinSammlung.Name)]
[Trait("Kategorie", "Lang")]
public sealed class HauptfensterHighsTests : IDisposable
{
    private readonly string ordner = Path.Combine(Path.GetTempPath(), "andigen-hf-highs-" + Guid.NewGuid().ToString("N"));
    private readonly TestOberflaeche o = new();
    private readonly HauptfensterViewModel hf;

    public HauptfensterHighsTests()
    {
        Directory.CreateDirectory(Path.Combine(ordner, "daten"));
        string datei = Path.Combine(ordner, "daten", "staffel.xml");
        File.Copy(Path.Combine(Testdaten.Referenz, "datendialoge", "D01_Allgemein.xml"), datei);
        o.DateiZumOeffnen = datei;
        hf = new HauptfensterViewModel(o, () => throw new InvalidOperationException("Keine Fenster im Test"), Path.Combine(ordner, "basis"), null);
        hf.ExpertenmodusFuerDieseSitzung();
    }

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

    [HighsFact]
    public async Task Automodus_uebernimmt_die_Schranke_aus_HiGHS_in_die_laufende_Generierung()
    {
        // HiGHS rechnet nebenher; seine Schranke landet im laufenden Automodus und steht im Leitstand.
        await OeffnenAsync();
        hf.AutomodusCommand.Execute(null);
        await hf.GenerierungCommand.ExecuteAsync(null);
        try
        {
            hf.LeitstandCommand.Execute(null);
            LeitstandAnsichtViewModel raum = Assert.Single(Ansichten<LeitstandAnsichtViewModel>());

            // Die Untergrenze der Pflicht steht im laufenden Automodus, der Leitstand zeigt ihr Ergebnis (Peter, 08.11.2026).
            for (int i = 0; i < 3600 && hf.LenkungHolen()?.SchrankeA is null; i++)
            {
                await Task.Delay(50);
            }

            Assert.NotNull(hf.LenkungHolen()?.SchrankeA);
            for (int i = 0; i < 100 && raum.Stufen.Count == 0; i++)
            {
                await Task.Delay(50);
            }

            Assert.Equal(["A · Pflicht", "B · Wünsche", "C · Güte", "D · Feinschliff"], raum.Stufen.Select(z => z.Titel));
            Assert.Equal(4, raum.Sucher.Count);
        }
        finally
        {
            hf.StoppenCommand.Execute(null);
        }
    }

    /// <summary>
    /// Neustart nach fertiger Schranke (Peter, 08.11.2026): Der neue Lauf bekommt die Grenzen aus HiGHS sofort, ohne dass HiGHS
    /// die Schranke neu rechnet (es sucht nur einen anderen Plan mit denselben Werten) – vorher lief er ganz ohne HiGHS. Auch eine
    /// Grenze je Kriterium lässt die Schranke stehen (Peter, 09.11.2026).
    /// </summary>
    /// <returns>Der Testlauf.</returns>
    [HighsFact]
    public async Task Neustart_uebernimmt_die_fertige_Schranke_sofort()
    {
        await OeffnenAsync();
        hf.AutomodusCommand.Execute(null);
        await hf.GenerierungCommand.ExecuteAsync(null);
        try
        {
            // Warten, bis die Schranke fertig ist (nicht auf die Anzeige der Kachel: welcher Schritt dort steht, hängt unter Last
            // von der Rechenzeit ab – Peter, 15.11.2026).
            for (int i = 0; i < 3600 && hf.SchrankeHolen() is null; i++)
            {
                await Task.Delay(100);
            }

            Schrankenbericht? fertig = hf.SchrankeHolen();
            Assert.NotNull(fertig);

            // Eine Grenze je Kriterium ändert das Modell von HiGHS nicht: Die Schranke beginnt nicht von vorn. (Hier ist sie bewiesen
            // und käme sonst sofort aus dem Gedächtnis – bei offener Grenze, wie in der Verbandsoberliga, rechnete HiGHS neu.)
            hf.QualitaetsansichtCommand.Execute(null);
            QualitaetAnsichtViewModel qualitaet = Assert.Single(Ansichten<QualitaetAnsichtViewModel>());

            // Die Zeilen entstehen mit dem Plan der laufenden Generierung; in der Teilneuplanung kommt er selten neu (Peter,
            // 10.11.2026: einmal fehlte beim Zugriff jede Zeile mit Grenze). Deshalb kurz warten und den laufenden Plan neu zeigen.
            for (int i = 0; i < 100 && !qualitaet.Zeilen.Any(z => z.HatGrenze); i++)
            {
                qualitaet.Quelle = PlanQuelle.ClickTt;
                qualitaet.Quelle = PlanQuelle.Laufend;
                await Task.Delay(100);
            }

            Qualitaetszeile? zeile = qualitaet.Zeilen.FirstOrDefault(z => z.HatGrenze);
            Assert.True(zeile is not null, $"Keine Zeile mit Grenze: {qualitaet.Zeilen.Count} Zeilen, Bearbeitbar {qualitaet.Bearbeitbar}, Quelle {qualitaet.Quelle?.Name}, Plan {hf.HatPlan}");

            // Beginnt die Schranke von vorn, gäbe es zwischendurch keine (null). Nach A und B kommt schon ein Zwischenbericht; der
            // vollständige (mit Stufe C und den Szenarien) darf ihn ersetzen – unter Last kommt er erst hier (Peter, 23.11.2026).
            zeile.Grenze = "0";
            for (int i = 0; i < 50; i++)
            {
                await Task.Delay(100);
                Schrankenbericht? jetzt = hf.SchrankeHolen();
                Assert.NotNull(jetzt);
                Assert.Equal(fertig.SummeA, jetzt.SummeA);
                Assert.Equal(fertig.SummeB, jetzt.SummeB);
            }

            hf.StoppenCommand.Execute(null);

            await hf.GenerierungCommand.ExecuteAsync(null);
            for (int i = 0; i < 600 && hf.LenkungHolen()?.SchrankeA is null; i++)
            {
                await Task.Delay(100);
            }

            Assert.NotNull(hf.LenkungHolen()?.SchrankeA);
        }
        finally
        {
            hf.StoppenCommand.Execute(null);
        }
    }

    [HighsFact]
    public async Task Automodus_zeigt_die_Schranke_der_Stufe_A()
    {
        // Im Automodus zeigt die Qualitätsansicht die untere Schranke der Stufe A (HiGHS rechnet im Hintergrund).
        await OeffnenAsync();
        hf.QualitaetsansichtCommand.Execute(null);
        QualitaetAnsichtViewModel qualitaet = Assert.Single(Ansichten<QualitaetAnsichtViewModel>());
        qualitaet.Quelle = PlanQuelle.ClickTt;
        Assert.False(qualitaet.ZeigtSchranke);
        Assert.All(qualitaet.Zeilen, z => Assert.Empty(z.Bestmoeglich));

        // Die Meldungen von HiGHS laufen wie auf dem UI-Thread nur hier, nie gleichzeitig mit den Prüfungen (sonst sah der Test
        // gelegentlich eine Ansicht mitten im Erneuern).
        o.Sammeln = true;
        hf.AutomodusCommand.Execute(null);
        Assert.True(qualitaet.ZeigtSchranke);

        // Bis HiGHS A und B fertig hat (allein einige Sekunden, neben anderen Tests länger).
        for (int i = 0; i < 1800 && qualitaet.Zeilen.Any(z => z.BestmoeglichRechnet); i++)
        {
            await Task.Delay(100);
            o.Abarbeiten();
        }

        Assert.True(qualitaet.ZeigtSchranke);
        Assert.DoesNotContain(qualitaet.Zeilen, z => z.BestmoeglichRechnet);

        // Eine Untergrenze 0: Kein Verstoß ist zwingend, kein Haken.
        Assert.All(qualitaet.Zeilen.Where(z => z.Stufe == "A1"), z => Assert.Equal("kein Verstoß zwingend", z.Bestmoeglich));
        Assert.All(qualitaet.Zeilen.Where(z => z.Stufe == "A1"), z => Assert.False(z.BestmoeglichErreicht));
        Assert.All(qualitaet.Zeilen.Where(z => (z.IstA || z.IstB) && z.Kriterium is not null), z => Assert.NotEmpty(z.Bestmoeglich));
        Assert.All(qualitaet.Zeilen.Where(z => z.IstC), z => Assert.Empty(z.Bestmoeglich));

        // Je Stufe eine Kopfzeile über ihrer ersten Zeile: Plan, Grenze und in Klartext, ob das Optimum erreicht ist.
        Assert.Equal(["Stufe A · Pflicht", "Stufe B · Wünsche", "Stufe C · Güte", "Stufe D · Feinschliff"], qualitaet.Zeilen.Where(z => z.HatKopf).Select(z => z.Kopf!.Titel));
        Stufenkopf a = qualitaet.Zeilen.First(z => z.HatKopf).Kopf!;
        Assert.StartsWith("Grenze ≥ ", a.Grenze, StringComparison.Ordinal);
        Assert.Contains("Optimum", a.Spielraum, StringComparison.Ordinal);

        hf.KostenoptimierungCommand.Execute(null);
        Assert.False(qualitaet.ZeigtSchranke);
        Assert.DoesNotContain(qualitaet.Zeilen, z => z.HatKopf);
    }

    [HighsFact]
    public async Task Kriterien_ohne_Modell_bleiben_in_C()
    {
        // Bei der Doppelrunde kennt HiGHS den Abstand H/A nicht: Die Zeile lässt sich weder mit den Knöpfen noch durch Ziehen
        // nach A oder B bringen – beim Ziehen steht der Grund an der schwebenden Zeile, die Lücke bleibt.
        await OeffnenAsync();
        hf.EinstellungenCommand.Execute(null);
        Assert.Single(Ansichten<OptionenAnsichtViewModel>()).Doppelrunde = true;
        hf.QualitaetsansichtCommand.Execute(null);
        QualitaetAnsichtViewModel qualitaet = Assert.Single(Ansichten<QualitaetAnsichtViewModel>());
        qualitaet.Quelle = PlanQuelle.ClickTt;
        hf.AutomodusCommand.Execute(null);
        for (int i = 0; i < 1800 && !qualitaet.Zeilen.Any(z => z.NurC); i++)
        {
            await Task.Delay(100);
        }

        Qualitaetszeile abstand = Assert.Single(qualitaet.Zeilen, z => z.Kriterium == Kostenkriterium.AbstandHeimAuswaerts);
        Assert.True(abstand.NurC);
        Assert.False(abstand.KannAB);
        Assert.False(abstand.EinstufenBCommand.CanExecute(null));
        Assert.Contains("HiGHS kennt", abstand.ErklaerungB, StringComparison.Ordinal);
        Assert.True(Assert.Single(qualitaet.Zeilen, z => z.Kriterium == Kostenkriterium.Sperrtermine).KannAB);

        string vorher = string.Join(",", qualitaet.Zeilen.Select(z => z.Stufe + z.Name));
        Qualitaetszeile b = qualitaet.Zeilen.First(z => z.IstB && z.Kriterium is not null);
        Assert.True(qualitaet.ZiehenBeginnen(abstand));
        qualitaet.ZiehenUeber(b, davor: true);
        Assert.NotNull(qualitaet.Schwebend);
        Assert.True(qualitaet.Schwebend.HatAblehnung);
        Assert.Equal("D", Assert.Single(qualitaet.Zeilen, z => z.Kriterium == Kostenkriterium.AbstandHeimAuswaerts).Klasse);

        // Innerhalb von C geht es weiter: Vorschau ohne Ablehnung.
        Qualitaetszeile c = qualitaet.Zeilen.Last(z => z.IstC && z.Kriterium is not null && z.Kriterium != Kostenkriterium.AbstandHeimAuswaerts);
        qualitaet.ZiehenUeber(c, davor: false);
        Assert.False(qualitaet.Schwebend.HatAblehnung);
        qualitaet.ZiehenBeenden(uebernehmen: false);
        Assert.Equal(vorher, string.Join(",", qualitaet.Zeilen.Select(z => z.Stufe + z.Name)));
    }

    /// <summary>Peter, 28.12.2026: „Rechnet im Expertenmodus tatsächlich noch HiGHS?“ – die Vorabrechnung meldete sich nach dem Start weiter.</summary>
    /// <param name="wechselBeimRechnen">Ob der Automodus erst während der Generierung gewählt wird.</param>
    /// <returns>Ein <see cref="Task"/>.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Neben_der_Generierung_rechnet_CP_SAT_statt_der_Vorabrechnung(bool wechselBeimRechnen)
    {
        if (!Highsbruecke.Verfuegbar)
        {
            return;
        }

        await hf.OeffnenCommand.ExecuteAsync(null);
        if (hf.Einrichtung is { } einrichtung)
        {
            await einrichtung.AbschliessenCommand.ExecuteAsync(null);
        }

        if (wechselBeimRechnen)
        {
            hf.KostenoptimierungCommand.Execute(null);
            await hf.GenerierungCommand.ExecuteAsync(null);
            await Task.Delay(1000);

            // Die offene Qualitätsansicht beginnt beim Wechsel die Vorabrechnung, noch bevor die Generierung umgestellt ist.
            hf.QualitaetsansichtCommand.Execute(null);
            hf.AutomodusCommand.Execute(null);
        }
        else
        {
            hf.AutomodusCommand.Execute(null);
            Assert.Null(hf.SchrankeHolen());
            Assert.Equal("HiGHS", hf.Loesername);
            await Task.Delay(1000);
            await hf.GenerierungCommand.ExecuteAsync(null);
        }

        try
        {
            for (int i = 0; i < 600 && hf.SchrankeHolen() is null; i++)
            {
                await Task.Delay(100);
            }

            Assert.NotNull(hf.SchrankeHolen()?.SchrankeA);
            Assert.Equal(Application.Cpsatbruecke.Verfuegbar ? "CP-SAT" : "HiGHS", hf.Loesername);

            // Er senkt danach C und D und hört nicht auf, weil die Vorabrechnung endet.
            await Task.Delay(3000);
            Assert.True(hf.LoeserRechnet);
        }
        finally
        {
            hf.StoppenCommand.Execute(null);
        }
    }

    private static void Sammeln<T>(IDockable dockable, List<T> liste)
        where T : class
    {
        if (dockable is T gesucht)
        {
            liste.Add(gesucht);
        }

        if (dockable is IDock dock && dock.VisibleDockables is { } kinder)
        {
            foreach (IDockable kind in kinder)
            {
                Sammeln(kind, liste);
            }
        }
    }

    private async Task OeffnenAsync()
    {
        await hf.OeffnenCommand.ExecuteAsync(null);
        Assert.True(hf.IstGeoeffnet);
        if (hf.Einrichtung is EinrichtungViewModel einrichtung)
        {
            await einrichtung.AbschliessenCommand.ExecuteAsync(null);
        }

        Assert.True(hf.ZeigtArbeitsbereich);
    }

    private List<T> Ansichten<T>()
        where T : class
    {
        var liste = new List<T>();
        Sammeln(hf.Layout, liste);
        return liste;
    }
}
