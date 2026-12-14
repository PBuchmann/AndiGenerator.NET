// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using Xunit;

namespace AndiGenerator.Presentation.Tests;

/// <summary>
/// Fahrplan und Tachos der Seite „Rechnen“ (Peter, 23.11.2026): genau ein Schritt läuft, der nächste ist markiert, und
/// die Tachos zeigen denselben Stand – fertig, in Arbeit oder kommt noch – samt dem, was bewiesen ist.
/// </summary>
public sealed class NormalfahrplanTests
{
    private static readonly IReadOnlyList<Normaltacho> Grundtachos =
    [
        new("Muss-Kriterien", Stufe.A, 100, 100, "alles erfüllt"),
        new("Soll-Kriterien", Stufe.B, 96, 96, "10 offen"),
        new("Kann-Kriterien", Stufe.C, 85, null, "61 offen"),
    ];

    [Fact]
    public void Solange_HiGHS_rechnet_laufen_die_Muss_Kriterien_und_werden_geprueft()
    {
        var gemerkt = new List<(string, int?)>();
        var lage = new Beweislage(2, null, 14, null, HighsFertig: false, SucheFertig: false);
        IReadOnlyList<Normalschritt> plan = Normalurteil.Fahrplan(lage, [], (t, w) =>
        {
            gemerkt.Add((t, w));
            return ("25 s", 9);
        });

        Assert.Equal([Schrittart.Aktuell, Schrittart.Naechster, Schrittart.Kommt], plan.Select(s => s.Art));
        Assert.Equal("9", plan[0].Von);
        Assert.Equal("2", plan[0].Jetzt);
        Assert.Equal("−7", plan[0].Gewinn);
        Assert.Equal("Schritt 1 von 3 · seit 25 s", plan[0].Kopf);
        Assert.Contains("HiGHS rechnet gleichzeitig", plan[0].Erklaerung, StringComparison.Ordinal);
        Assert.Equal([("Muss-Kriterien", (int?)2)], gemerkt);
        Assert.True(plan[^1].Letzter);

        IReadOnlyList<Normaltacho> tachos = Normalurteil.MitZustand(Grundtachos, plan, lage);
        Assert.Equal([Tachozustand.InArbeit, Tachozustand.KommtNoch, Tachozustand.KommtNoch], tachos.Select(t => t.Zustand));
        Assert.True(tachos[0].WirdGeprueft);
        Assert.Equal(Beweisstand.NichtBeweisbar, tachos[2].Beweis);
    }

    [Fact]
    public void In_der_Kette_sind_Muss_und_Soll_bewiesen_fertig_und_der_laufende_Schritt_hat_seine_Zahlen()
    {
        var lage = new Beweislage(0, 0, 10, 10, HighsFertig: true, SucheFertig: false);
        IReadOnlyList<Kettenschritt> kette =
        [
            new(Kostenkriterium.DreiTageAbstand, 14, 10, 9, false, true, "14 → 10"),
            new(Kostenkriterium.WechselHeimAuswaerts, 47, 35, null, true, false, "47 → 35"),
            new(Kostenkriterium.UngleichHeimAuswaerts, null, null, null, false, false, string.Empty),
        ];
        IReadOnlyList<Normalschritt> plan = Normalurteil.Fahrplan(lage, kette, (_, _) => ("1:20 min", 50));

        Assert.Equal([Schrittart.Erledigt, Schrittart.Erledigt, Schrittart.Erledigt, Schrittart.Aktuell, Schrittart.Naechster], plan.Select(s => s.Art));
        Assert.True(plan[0].Bewiesen);
        Assert.Equal("alle erfüllt", plan[0].Ergebnis);
        Assert.True(plan[1].Bewiesen);
        Assert.Equal("10 Verstöße – unvermeidbar", plan[1].Ergebnis);
        Assert.False(plan[2].Bewiesen);
        Assert.StartsWith("14 → 10", plan[2].Ergebnis, StringComparison.Ordinal);

        // Der laufende Schritt beginnt bei seinem eigenen Startwert, nicht beim gemerkten.
        Assert.Equal("47", plan[3].Von);
        Assert.Equal("35", plan[3].Jetzt);
        Assert.Equal("−12", plan[3].Gewinn);
        Assert.Equal("Schritt 4 von 5 · seit 1:20 min", plan[3].Kopf);

        IReadOnlyList<Normaltacho> tachos = Normalurteil.MitZustand(Grundtachos, plan, lage);
        Assert.Equal([Tachozustand.Fertig, Tachozustand.Fertig, Tachozustand.InArbeit], tachos.Select(t => t.Zustand));
        Assert.True(tachos[0].IstBewiesen);
        Assert.Equal("BEWIESEN: besser geht es nicht", tachos[0].BeweisText);
        Assert.Equal("BEWIESEN: 10 Verstöße sind unvermeidbar", tachos[1].BeweisText);
        Assert.EndsWith("· jetzt: " + plan[3].Titel, tachos[2].Unterzeile, StringComparison.Ordinal);
    }

    [Fact]
    public void Ohne_Beweis_geht_die_Suche_weiter_und_sagt_was_nicht_bewiesen_ist()
    {
        var lage = new Beweislage(0, 0, 12, 8, HighsFertig: true, SucheFertig: false);
        IReadOnlyList<Kettenschritt> kette = [new(Kostenkriterium.DreiTageAbstand, 14, 12, null, true, false, "14 → 12")];
        IReadOnlyList<Normalschritt> plan = Normalurteil.Fahrplan(lage, kette, (_, _) => ("5 s", null));

        Assert.Equal(Schrittart.Erledigt, plan[1].Art);
        Assert.False(plan[1].Bewiesen);
        Assert.Equal("12 Verstöße – mindestens 8 unvermeidbar", plan[1].Ergebnis);
        IReadOnlyList<Normaltacho> tachos = Normalurteil.MitZustand(Grundtachos, plan, lage);
        Assert.Equal(Beweisstand.NichtBewiesen, tachos[1].Beweis);
        Assert.Equal("mindestens 8 unvermeidbar – mehr ist nicht bewiesen", tachos[1].BeweisText);
    }

    [Fact]
    public void Nach_der_Suche_laeuft_nichts_mehr_und_alle_Tachos_sind_fertig()
    {
        var lage = new Beweislage(0, 0, 10, 10, HighsFertig: true, SucheFertig: true);
        IReadOnlyList<Kettenschritt> kette =
        [
            new(Kostenkriterium.DreiTageAbstand, 14, 10, null, false, true, "14 → 10"),
            new(Kostenkriterium.WechselHeimAuswaerts, null, null, null, false, false, string.Empty),
        ];
        IReadOnlyList<Normalschritt> plan = Normalurteil.Fahrplan(lage, kette, (_, _) => throw new InvalidOperationException("Kein Schritt läuft."));

        Assert.DoesNotContain(plan, s => s.IstAktuell || s.IstNaechster);
        Assert.Equal("nicht mehr drangekommen", plan[^1].Ergebnis);
        Assert.All(Normalurteil.MitZustand(Grundtachos, plan, lage), t => Assert.True(t.IstFertig));
    }
}
