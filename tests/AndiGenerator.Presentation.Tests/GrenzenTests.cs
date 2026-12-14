// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation.Tests;

/// <summary>
/// Grenzen je Kriterium in der Qualitätsansicht (Peter, 09.11.2026). Früher ein Ablauf durch das ganze Hauptfenster im
/// Automodus, der neben dem Speichern auch die Schranke von HiGHS rechnen ließ und im vollen Testlauf unter Last scheiterte
/// (15.11.2026). Jetzt getrennt: die Zeile (Eingabe → Grenze setzen oder löschen, Anzeige) und das Speichern mit der Staffel,
/// ohne HiGHS und ohne Wartezeiten. Lesen und Schreiben der Grenzen selbst prüft <c>KriteriengrenzenTests</c>.
/// </summary>
public sealed class GrenzenTests : IDisposable
{
    private readonly string ordner = Path.Combine(Path.GetTempPath(), "andigen-grenzen-" + Guid.NewGuid().ToString("N"));
    private readonly string datei;
    private readonly TestOberflaeche o = new();
    private readonly HauptfensterViewModel hf;

    public GrenzenTests()
    {
        Directory.CreateDirectory(Path.Combine(ordner, "daten"));
        datei = Path.Combine(ordner, "daten", "staffel.xml");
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

    /// <summary>Die Zeile meldet eine eingegebene Grenze, löscht sie bei einer ungültigen Eingabe und zeigt, ob der Plan darüber liegt.</summary>
    [Fact]
    public void Zeile_setzt_und_loescht_die_Grenze_und_zeigt_die_Ueberschreitung()
    {
        var gesetzt = new List<(Kostenkriterium Kriterium, int? Wert)>();
        var bearbeitung = new Zeilenbearbeitung((_, _) => { }, null, null, (k, w) => gesetzt.Add((k, w)));
        var zeile = new Qualitaetszeile("C1", "Serie über 3", Kostenkriterium.WechselFenster, bearbeitung);
        Assert.True(zeile.HatGrenze);

        zeile.Grenze = " 0 ";
        Assert.Equal("0", zeile.Grenze);
        zeile.Grenze = "0";
        zeile.Grenze = "keine Zahl";
        Assert.Equal(string.Empty, zeile.Grenze);
        zeile.Grenze = "-3";
        zeile.Grenze = "12";
        Assert.Equal(
            [(Kostenkriterium.WechselFenster, 0), (Kostenkriterium.WechselFenster, (int?)null), (Kostenkriterium.WechselFenster, 12)],
            gesetzt);

        // Angezeigt wird die gespeicherte Grenze, ohne sie erneut zu setzen; rot, wenn der Plan darüber liegt.
        zeile.GrenzeAnzeigen(5, 7);
        Assert.Equal("5", zeile.Grenze);
        Assert.True(zeile.UeberGrenze);
        zeile.GrenzeAnzeigen(5, 5);
        Assert.False(zeile.UeberGrenze);
        zeile.GrenzeAnzeigen(null, 7);
        Assert.Equal(string.Empty, zeile.Grenze);
        Assert.False(zeile.UeberGrenze);
        Assert.Equal(3, gesetzt.Count);

        // Ohne Anzahl (z. B. Spieltaglänge mit Kosten) und ohne Bearbeitung gibt es keine Grenze.
        Assert.False(new Qualitaetszeile("C2", "Länge Spieltage", Kostenkriterium.Spieltaglaenge, bearbeitung).HatGrenze);
        Assert.False(new Qualitaetszeile("C1", "Serie über 3", Kostenkriterium.WechselFenster).HatGrenze);
    }

    /// <summary>Eine Grenze wird mit der Staffel gespeichert (Änderungsdatei) und gilt danach; ohne Wert wird sie gelöscht.</summary>
    /// <returns>Der Testlauf.</returns>
    [Fact]
    public async Task Grenze_wird_mit_der_Staffel_gespeichert_und_wieder_geloescht()
    {
        await hf.OeffnenCommand.ExecuteAsync(null);
        Assert.True(hf.IstGeoeffnet);
        if (hf.Einrichtung is EinrichtungViewModel einrichtung)
        {
            await einrichtung.AbschliessenCommand.ExecuteAsync(null);
        }

        string aenderungen = Path.ChangeExtension(datei, ".modifications");
        const string Gespeichert = "kriteriengrenzen=\"WechselFenster=0\"";
        await hf.GrenzeSetzenAsync(Kostenkriterium.WechselFenster, 0);
        Assert.Contains(Gespeichert, await File.ReadAllTextAsync(aenderungen), StringComparison.Ordinal);
        Assert.Equal(0, hf.Grenzen[Kostenkriterium.WechselFenster]);

        await hf.GrenzeSetzenAsync(Kostenkriterium.WechselFenster, null);
        Assert.DoesNotContain(Gespeichert, File.Exists(aenderungen) ? await File.ReadAllTextAsync(aenderungen) : string.Empty, StringComparison.Ordinal);
        Assert.Empty(hf.Grenzen);
    }
}
