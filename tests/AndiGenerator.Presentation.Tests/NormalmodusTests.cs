// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Persistence.Tests;

namespace AndiGenerator.Presentation.Tests;

/// <summary>
/// Normaler Modus: Wahl des Modus bleibt erhalten; Dateien → geführte Planung (Automodus) → Ergebnis. Die Planung läuft
/// allein (<see cref="AlleinSammlung"/>), weil HiGHS unter Last sonst kaum zum Zug kommt.
/// </summary>
[Collection(AlleinSammlung.Name)]
public sealed class NormalmodusTests : IDisposable
{
    private const string R2 = "R2_4__Kreisklasse_Gruppe_A (2)";

    private readonly string ordner = Path.Combine(Path.GetTempPath(), "andigen-normalmodus-" + Guid.NewGuid().ToString("N"));
    private readonly TestOberflaeche o = new();

    public NormalmodusTests()
    {
        Directory.CreateDirectory(Path.Combine(ordner, "daten"));
        string datei = Path.Combine(ordner, "daten", "staffel.xml");
        File.Copy(Path.Combine(Testdaten.Referenz, "eingabe", R2 + ".xml"), datei);
        o.DateiZumOeffnen = datei;
    }

    private string Basis => Path.Combine(ordner, "basis");

    public void Dispose()
    {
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
    public void Gewaehlter_Modus_bleibt_beim_naechsten_Start()
    {
        using (HauptfensterViewModel hf = Neu())
        {
            Assert.True(hf.IstNormal);
            Assert.True(hf.ZeigtNormalAnsicht);
            Assert.False(hf.NormalCommand.CanExecute(null));
            hf.ExperteCommand.Execute(null);
            Assert.True(hf.IstExperte);
            Assert.False(hf.ZeigtNormalAnsicht);
        }

        Assert.True(Programmeinstellungen.Laden(Basis).Expertenmodus);
        using (HauptfensterViewModel hf = Neu())
        {
            Assert.True(hf.IstExperte);
            hf.NormalCommand.Execute(null);
            Assert.True(hf.IstNormal);
            Assert.Equal(Normalseite.Start, hf.Normal.Seite);
        }

        Assert.False(Programmeinstellungen.Laden(Basis).Expertenmodus);
    }

    /// <summary>
    /// Nach dem Öffnen beginnt die Planung sofort (Automodus, keine Einrichtung); „Verbessern“ setzt ein Ziel als Grenze je
    /// Kriterium, „Ziel aufheben“ löscht es; ein Kriterium zeigt Erklärung und Einzelheiten; „Fertig“ behält den besten Plan
    /// und zeigt das Ergebnis mit Belegen. „Weiter planen“ ersetzt ihn nur durch einen besseren.
    /// </summary>
    /// <returns>Erledigt.</returns>
    [HighsFact]
    public async Task Oeffnen_plant_sofort_und_Fertig_behaelt_den_besten_Plan()
    {
        // Wie auf dem echten UI-Thread: Aufrufe der Oberfläche laufen erst beim Warten, auf dem Thread des Tests.
        o.Sammeln = true;
        using HauptfensterViewModel hf = Neu();
        NormalmodusViewModel n = hf.Normal;
        Assert.False(n.PlanErstellenCommand.CanExecute(null));

        await n.OeffnenCommand.ExecuteAsync(null);
        Assert.True(n.IstGeoeffnet);
        Assert.True(n.Dateien[0].Geladen);
        Assert.False(n.HatHinderung);
        Assert.False(hf.ZeigtEinrichtung);
        await WartenAsync(() => n.Laeuft && n.Pflicht.Zusammenfassung.Length > 0, 30);
        Assert.True(hf.Laeuft);
        Assert.True(hf.Automodus);
        Assert.Equal(Normalseite.Planung, n.Seite);
        Assert.NotEmpty(n.Info);
        Assert.NotEmpty(n.RatTitel);
        Assert.Equal(4, n.Schritte.Count);
        Assert.True(hf.ExperteCommand.CanExecute(null));

        // Ein Kriterium wählen: Erklärung und Stand rechts.
        Normalkriterium zeile = n.Stufen.SelectMany(s => s.Zeilen).First(z => z.Kriterium is not null);
        zeile.WaehlenCommand.Execute(null);
        Assert.Same(zeile, n.Gewaehlt);
        Assert.True(zeile.IstGewaehlt);
        Assert.NotEmpty(n.DetailErklaerung);
        Assert.NotEmpty(n.DetailStand);

        // „Verbessern“ setzt ein Ziel (Grenze je Kriterium, mit der Staffel gespeichert); „Ziel aufheben“ löscht es.
        await WartenAsync(() => n.Stufen.SelectMany(s => s.Zeilen).Any(z => z.KannVerbessern), 20);
        if (n.Stufen.SelectMany(s => s.Zeilen).FirstOrDefault(z => z.KannVerbessern) is { Kriterium: Kostenkriterium k } verbessern)
        {
            int vorher = verbessern.Anzahl;
            verbessern.VerbessernCommand.Execute(null);
            Assert.True(verbessern.HatZiel);
            Assert.True(verbessern.Ziel < vorher);
            int? ziel = verbessern.Ziel;

            // Die Zeile liest ihr Ziel jede Sekunde aus den gespeicherten Grenzen der Staffel: Es bleibt also nur, wenn es dort steht.
            await WartenAsync(() => false, 3);
            Assert.Equal(ziel, verbessern.Ziel);
            Assert.Contains(n.Stufen.SelectMany(s => s.Zeilen), z => z.Kriterium == k && z.ZielText.Length > 0);
            verbessern.ZielAufhebenCommand.Execute(null);
            Assert.False(verbessern.HatZiel);
            await WartenAsync(() => false, 3);
            Assert.False(verbessern.HatZiel);
        }

        // Terminplan und Diagramme zeigen schon während der Planung den besten Plan.
        n.ReiterCommand.Execute("1");
        Assert.NotNull(n.Terminplan);
        Assert.NotNull(n.Diagramme);
        n.ReiterCommand.Execute("0");

        // Pause und Weiter.
        n.PauseCommand.Execute(null);
        Assert.True(n.Pausiert);
        Assert.Equal("Weiter", n.PauseText);
        n.PauseCommand.Execute(null);
        Assert.True(n.Rechnet);

        await n.FertigCommand.ExecuteAsync(null);
        Assert.False(n.Laeuft);
        Assert.False(hf.Laeuft);
        Assert.Equal(Normalseite.Ergebnis, n.Seite);
        Assert.NotEmpty(n.FazitTitel);
        Assert.NotEmpty(n.Belege);
        Assert.NotNull(n.Terminplan);
        Assert.True(n.ExportierenCommand.CanExecute(null));
        string bester = Assert.Single(Directory.GetFiles(Basis, Normalplanung.BesterPlanName + ".*", SearchOption.AllDirectories));

        // Weiter planen: der beste Plan bleibt (er wird nur durch einen besseren ersetzt).
        await n.PlanErstellenCommand.ExecuteAsync(null);
        Assert.True(n.Laeuft);
        await WartenAsync(() => false, 2);
        await n.FertigCommand.ExecuteAsync(null);
        Assert.Equal(Normalseite.Ergebnis, n.Seite);
        Assert.True(File.Exists(bester));
    }

    /// <summary>Jedes Kriterium hat eine Erklärung; die Diagramme passen zu den Kriterien.</summary>
    [Fact]
    public void Jedes_Kriterium_ist_erklaert()
    {
        foreach (Kostenkriterium k in Enum.GetValues<Kostenkriterium>())
        {
            Assert.False(string.IsNullOrWhiteSpace(Kriteriumserklaerung.Text(k)));
            Assert.Equal(Kriteriumserklaerung.Diagramm(k) is null, Kriteriumserklaerung.Lesehilfe(k).Length == 0);
        }

        Assert.Equal(Rendering.Diagrammteil.WechselHeimAuswaerts, Kriteriumserklaerung.Diagramm(Kostenkriterium.WechselHeimAuswaerts));
        Assert.Null(Kriteriumserklaerung.Diagramm(Kostenkriterium.Sperrtermine));
    }

    private async Task WartenAsync(Func<bool> bedingung, int sekunden)
    {
        o.Abarbeiten();
        for (int i = 0; i < sekunden * 10 && !bedingung(); i++)
        {
            await Task.Delay(100);
            o.Abarbeiten();
        }
    }

    private HauptfensterViewModel Neu() => new(o, () => throw new InvalidOperationException("Keine Fenster im Test"), Basis, null);
}
