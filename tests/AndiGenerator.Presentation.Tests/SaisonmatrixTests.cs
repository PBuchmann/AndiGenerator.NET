// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Die Saisonmatrix (Peter, 28.11.2026): Wochen, Spiele und Verstöße an der richtigen Stelle; Schalter und Aufblitzen.</summary>
public sealed class SaisonmatrixTests
{
    private const string A = "TTC Lindenau";
    private const string B = "SV Birkhof II";

    private static readonly Stufeneinteilung Einteilung = new(
        [Kostenkriterium.Hallenbelegung],
        [Kostenkriterium.Sperrtermine],
        [Kostenkriterium.WechselFenster, Kostenkriterium.Spielverteilung, Kostenkriterium.Auswaertskoppel]);

    // Mo 7.9.2026 … : Spiele am Fr 11.9., Fr 18.9. (Woche 2) und Fr 16.10. (Woche 6).
    private static readonly Spiel[] Plan =
    [
        new(new DateTime(2026, 9, 11, 19, 30, 0, DateTimeKind.Unspecified), A, B, string.Empty),
        new(new DateTime(2026, 9, 18, 19, 30, 0, DateTimeKind.Unspecified), A, B, string.Empty),
        new(new DateTime(2026, 10, 16, 19, 30, 0, DateTimeKind.Unspecified), B, A, string.Empty),
    ];

    private static readonly Fundstelle[] Funde =
    [
        new(MannschaftsKostenart.Sperrtermine, B, new DateTime(2026, 9, 18, 0, 0, 0, DateTimeKind.Unspecified), new DateTime(2026, 9, 18, 0, 0, 0, DateTimeKind.Unspecified), "Spiel an einem Sperrtermin"),
        new(MannschaftsKostenart.WechselHeimAuswaerts, A, new DateTime(2026, 9, 18, 0, 0, 0, DateTimeKind.Unspecified), new DateTime(2026, 9, 18, 0, 0, 0, DateTimeKind.Unspecified), "2. Heimspiel hintereinander"),
        new(MannschaftsKostenart.Hallenbelegung, A, new DateTime(2026, 9, 11, 0, 0, 0, DateTimeKind.Unspecified), new DateTime(2026, 9, 11, 0, 0, 0, DateTimeKind.Unspecified), "Halle schon belegt"),
    ];

    private static readonly Dictionary<Kostenkriterium, int> Anzahlen = new()
    {
        [Kostenkriterium.Sperrtermine] = 1,
        [Kostenkriterium.WechselFenster] = 1,
        [Kostenkriterium.Auswaertskoppel] = 2,
    };

    /// <summary>Die Wochen reichen vom ersten bis zum letzten Spiel; jeder Verstoß sitzt in der Woche seines Spiels.</summary>
    [Fact]
    public void Verstoesse_sitzen_an_ihren_Spielen()
    {
        // Pause von B: Fr 18.9. bis Fr 16.10. (Delphi-Datum).
        double von = new DateTime(2026, 9, 18, 0, 0, 0, DateTimeKind.Unspecified).ToOADate();
        double bis = new DateTime(2026, 10, 16, 0, 0, 0, DateTimeKind.Unspecified).ToOADate();
        IReadOnlyList<IReadOnlyList<(double, double)>> pausen = [[], [(von, bis)]];

        Saisonmatrix m = Saisonmatrixbau.Bauen(Plan, [A, B], Funde, pausen, Einteilung, Anzahlen, new HashSet<Kostenkriterium>(), null);

        Assert.Equal(6, m.Wochen.Count);
        Assert.Equal(new DateOnly(2026, 9, 7), m.Wochen[0]);
        Saisonzeile a = m.Zeilen[0];
        Saisonzeile b = m.Zeilen[1];
        Assert.Equal(2, a.Hinweise);
        Assert.Equal(2, b.Hinweise);
        Assert.Contains(a.Zellen[0].Marken, x => x.Kriterium == Kostenkriterium.Hallenbelegung && x.Stufe == Stufe.A);
        Assert.True(a.Zellen[1].Spiele.Single().Unterstrichen);
        Assert.Equal("Bir II", a.Zellen[1].Spiele.Single().Kuerzel);
        Assert.Contains(b.Zellen[1].Marken, x => x.Kriterium == Kostenkriterium.Sperrtermine && x.Zeichen == Saisonzeichen.Rahmen);

        // Die Pause: die Wochen ohne Spiel dazwischen schraffiert, die Wochen der Spiele nicht.
        Assert.All(b.Zellen.Skip(2).Take(3), z => Assert.Contains(z.Marken, x => x.Zeichen == Saisonzeichen.Luecke));
        Assert.DoesNotContain(b.Zellen[5].Marken, x => x.Zeichen == Saisonzeichen.Luecke);

        // Schalter für alle Kriterien mit Anzahl, auch erfüllte (zum Verschieben); was an keinem Termin hängt, als „ohne Termin“ (Peter, 29.11.2026).
        Assert.Equal([Kostenkriterium.Sperrtermine, Kostenkriterium.Auswaertskoppel, Kostenkriterium.WechselFenster], m.Arten.Where(x => !x.Erfuellt).Select(x => x.Kriterium).Order());
        Assert.Equal(Enum.GetValues<Kostenkriterium>().Count(Stufeneinteilung.HatAnzahl), m.Arten.Count);
        Assert.Equal("✓", m.Arten.First(x => x.Erfuellt).Zahl);
        Saisonart fahrt = m.Arten.Single(x => x.Kriterium == Kostenkriterium.Auswaertskoppel);
        Assert.True(fahrt.OhneTermin);
        Assert.Equal(2, fahrt.Anzahl);
        Assert.Equal("Auswärtskoppel", fahrt.Name);
    }

    /// <summary>Ausgeblendete Arten verschwinden aus den Zellen; wo der vorige Plan mehr Verstöße hatte, blitzt es grün.</summary>
    [Fact]
    public void Ausblenden_und_Aufblitzen()
    {
        Saisonmatrix vorher = Saisonmatrixbau.Bauen(Plan, [A, B], Funde, null, Einteilung, Anzahlen, new HashSet<Kostenkriterium>(), null);
        Saisonmatrix ohneSperr = Saisonmatrixbau.Bauen(Plan, [A, B], Funde, null, Einteilung, Anzahlen, new HashSet<Kostenkriterium> { Kostenkriterium.Sperrtermine }, null);
        Saisonmatrix besser = Saisonmatrixbau.Bauen(Plan, [A, B], [.. Funde.Where(f => f.Art != MannschaftsKostenart.Sperrtermine)], null, Einteilung, Anzahlen, new HashSet<Kostenkriterium>(), vorher);

        Assert.Empty(ohneSperr.Zeilen[1].Zellen[1].Marken);
        Assert.False(ohneSperr.Arten.Single(x => x.Kriterium == Kostenkriterium.Sperrtermine).Sichtbar);
        Assert.Equal(1, ohneSperr.Zeilen[1].Zellen[1].Verstoesse);
        Assert.True(besser.Zeilen[1].Zellen[1].Geloest);
        Assert.False(besser.Zeilen[0].Zellen[1].Geloest);
    }

    /// <summary>Die Zeichnung misst sich in die Breite und hat je Zelle mit Spiel einen Hinweis.</summary>
    [Fact]
    public void Zeichnung_hat_Hinweise()
    {
        Saisonmatrix m = Saisonmatrixbau.Bauen(Plan, [A, B], Funde, null, Einteilung, Anzahlen, new HashSet<Kostenkriterium>(), null);
        var zeichner = new Saisonmatrixzeichner(m, new Messflaeche());

        AndiGenerator.Rendering.Zeichengroesse g = zeichner.Zeichnen(800);

        Assert.True(g.Breite <= 800);
        Assert.Equal(6, zeichner.Hinweise.Count);
        Assert.Contains(zeichner.Hinweise, h => h.Text.Contains("Sperrtermin", StringComparison.Ordinal));
    }
}
