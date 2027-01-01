// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Persistence.Tests;

/// <summary>Die Pläne früherer Läufe im Staffelordner (Peter, 01.01.2027).</summary>
public sealed class LaufplandateiTests : IDisposable
{
    private static readonly GespeichertesSpiel Spiel = new(new DateTime(2026, 9, 5, 18, 30, 0, DateTimeKind.Local), "A", "B", "1");

    private readonly string ordner = Directory.CreateTempSubdirectory("andigen-laeufe-").FullName;

    public void Dispose() => Directory.Delete(ordner, recursive: true);

    [Fact]
    public void Laeufe_bleiben_mit_Zeit_Wertung_und_Namen()
    {
        DateTime zeit = new(2027, 1, 1, 14, 20, 5, DateTimeKind.Local);
        Laufplandatei.Speichern(ordner, string.Empty, zeit, TimeSpan.FromSeconds(310), wieMeinl: false, [Spiel]);
        Laufplandatei.Speichern(ordner, "Weniger Serien", zeit, TimeSpan.FromSeconds(20), wieMeinl: true, [Spiel with { Zeitpunkt = null }], "Lange Serien max. 16");

        IReadOnlyList<Laufplan> alle = Laufplandatei.Alle(ordner);
        Assert.Equal([string.Empty, "Weniger Serien"], alle.Select(l => l.Name).Order());
        Laufplan lauf = alle.Single(l => l.Name.Length == 0);
        Assert.Equal((zeit, TimeSpan.FromSeconds(310), false), (lauf.Zeitpunkt, lauf.Rechenzeit, lauf.WieMeinl));
        Assert.Equal([Spiel], lauf.Spiele);
        Assert.Equal((true, "Lange Serien max. 16", string.Empty), (alle.Single(l => l.Name.Length > 0).WieMeinl, alle.Single(l => l.Name.Length > 0).Wunsch, lauf.Wunsch));

        // Unter den gemerkten Plänen stehen sie nicht, und eine kaputte Datei stört nicht.
        Assert.Empty(Gemeinsam.Staffelordner.GemerktePlaene(ordner));
        File.WriteAllText(Path.Combine(ordner, "Laeufe", "kaputt.xml"), "<plan");
        Assert.Equal(2, Laufplandatei.Alle(ordner).Count);
    }

    [Fact]
    public void Die_aeltesten_ohne_Namen_fallen_weg()
    {
        DateTime zeit = new(2027, 1, 1, 8, 0, 0, DateTimeKind.Local);
        Laufplandatei.Speichern(ordner, "Mein Plan", zeit.AddDays(-1), TimeSpan.Zero, wieMeinl: false, [Spiel]);
        for (int i = 0; i < Laufplandatei.Hoechstens + 2; i++)
        {
            Laufplandatei.Speichern(ordner, string.Empty, zeit.AddMinutes(i), TimeSpan.Zero, wieMeinl: false, [Spiel]);
        }

        IReadOnlyList<Laufplan> alle = Laufplandatei.Alle(ordner);
        Assert.Equal(Laufplandatei.Hoechstens + 1, alle.Count);
        Assert.Equal("Mein Plan", alle[^1].Name);
        Assert.Equal(zeit.AddMinutes(2), alle[^2].Zeitpunkt);
    }
}
