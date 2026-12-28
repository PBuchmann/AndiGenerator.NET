// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Text;
using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Persistence.Tests;

/// <summary>CSV-Export für click-TT mit Kompaktspieltagen: die Spiellokale.</summary>
public sealed class KompaktCsvTests : IDisposable
{
    private readonly string ordner = Path.Combine(Path.GetTempPath(), "andigen-kompaktcsv-" + Guid.NewGuid().ToString("N"));

    public KompaktCsvTests() => Directory.CreateDirectory(ordner);

    public void Dispose() => Directory.Delete(ordner, recursive: true);

    /// <summary>
    /// Peter, 29.12.2026: „Jede Mannschaft hat in der Planung eine Halle. Warum sind dann in click-TT nur einige Hallen hochgeladen?“ Ohne
    /// eingetragenes Lokal zeigt die Planung Halle 1, in der CSV fehlte sie.
    /// </summary>
    [Fact]
    public void Ausrichter_ohne_eingetragenes_Lokal_bekommt_Halle_1()
    {
        string datei = Path.Combine(ordner, "staffel.xml");
        File.Copy(Path.Combine(Testdaten.Referenz, "datendialoge", "D01_Allgemein.xml"), datei);
        Plansitzung sitzung = Plansitzung.Oeffnen(datei, Path.Combine(ordner, "basis"));
        string[] m = [.. sitzung.Staffel.Mannschaften.Where(x => x.Spiellokal.Length == 0 && x.Heimspieltermine.All(t => t.Spiellokal.Length == 0)).Take(3).Select(x => x.Name)];
        Assert.Equal(3, m.Length);
        DateOnly tag = sitzung.Staffel.Rueckrundenbeginn!.Value.AddDays(14);
        Spiel[] spiele =
        [
            new(tag.ToDateTime(new TimeOnly(10, 0)), m[0], m[1], "1"),
            new(tag.ToDateTime(new TimeOnly(13, 0)), m[1], m[2], string.Empty),
            new(tag.ToDateTime(new TimeOnly(16, 0)), m[0], m[2], "1"),
        ];
        Kompaktspieltag Spieltag(string? ausrichter) => new(tag, Turnierform.Dreier, ausrichter, m, spiele, ausrichter is null ? [] : [spiele[1]], [], [], 0);

        Assert.Equal(["1", string.Empty, "1"], Lokale(sitzung, spiele, Spieltag(m[0])));

        // Ohne eindeutigen Ausrichter wird nichts geraten.
        Assert.Equal([string.Empty, string.Empty, string.Empty], Lokale(sitzung, spiele, Spieltag(null)));
    }

    private string[] Lokale(Plansitzung sitzung, Spiel[] spiele, Kompaktspieltag spieltag)
    {
        string csv = Path.Combine(ordner, "plan.csv");
        sitzung.KompaktCsvExportieren(csv, spiele, [spieltag]);
        return [.. File.ReadAllLines(csv, Encoding.Latin1).Skip(1).Select(z => z.Split(';')[14])];
    }
}
