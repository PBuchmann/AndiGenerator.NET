// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Persistence.Tests;

/// <summary>Grenzen des Staffelleiters je Kriterium (Peter, 09.11.2026): als Text und mit der Staffel gespeichert.</summary>
public sealed class KriteriengrenzenTests
{
    [Fact]
    public void Grenzen_werden_gelesen_und_geschrieben()
    {
        IReadOnlyDictionary<Kostenkriterium, int> grenzen = Kriteriengrenzen.Lesen("Sperrtermine=3; ParalleleSpiele = 10;Unbekannt=2;Heimkoppel=-1;Spieltaglaenge=4");

        // Unbekanntes, Negatives und Kriterien ohne Anzahl (Spieltage) fallen weg.
        Assert.Equal(new Dictionary<Kostenkriterium, int> { [Kostenkriterium.Sperrtermine] = 3, [Kostenkriterium.ParalleleSpiele] = 10 }, grenzen);
        Assert.Equal(grenzen, Kriteriengrenzen.Lesen(Kriteriengrenzen.Text(grenzen)));
        Assert.Empty(Kriteriengrenzen.Lesen(null));

        IReadOnlyDictionary<Kostenkriterium, int> mit = Kriteriengrenzen.Mit(grenzen, Kostenkriterium.Heimkoppel, 0);
        Assert.Equal(0, mit[Kostenkriterium.Heimkoppel]);
        Assert.DoesNotContain(Kostenkriterium.Sperrtermine, Kriteriengrenzen.Mit(mit, Kostenkriterium.Sperrtermine, null).Keys);
    }

    [Fact]
    public void Grenzen_bleiben_mit_der_Staffel_erhalten()
    {
        Staffel staffel = Staffel.Leer with { Name = "Test", Kriteriengrenzen = "Sperrtermine=3" };

        Staffel gelesen = StaffelAbbildung.AusPlanDaten(StaffelAbbildung.NachPlanDaten(staffel));

        Assert.Equal("Sperrtermine=3", gelesen.Kriteriengrenzen);
    }
}
