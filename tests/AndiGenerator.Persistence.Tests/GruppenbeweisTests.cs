// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Persistence.Tests;

/// <summary>Der Beweis für Koppeln, lange Serien und gleich viele Heimspiele zusammen (Peter, 31.12.2026).</summary>
public sealed class GruppenbeweisTests
{
    [Fact]
    public void Erreicht_ist_er_wenn_die_gewichtete_Summe_stimmt()
    {
        var beweis = new Gruppenbeweis(new Dictionary<Kostenkriterium, int> { [Kostenkriterium.Auswaertskoppel] = 500, [Kostenkriterium.WechselSerie] = 1000 }, 8500);
        static Dictionary<Kostenkriterium, int> Plan(int koppeln, int serien) => new() { [Kostenkriterium.Auswaertskoppel] = koppeln, [Kostenkriterium.WechselSerie] = serien, [Kostenkriterium.Spielverteilung] = 400 };

        // Zwei Koppeln mehr für eine Serie weniger sind gleich gut.
        Assert.True(beweis.Erreicht(Plan(15, 1)));
        Assert.True(beweis.Erreicht(Plan(13, 2)));
        Assert.False(beweis.Erreicht(Plan(17, 1)));
        Assert.False(beweis.Erreicht(Plan(13, 3)));
    }

    /// <summary>Der Löser meldet den Beweis, und sein Plan erreicht ihn auch nach unserer Bewertung.</summary>
    [HighsFact]
    public void Der_Loeser_meldet_den_Beweis_und_erreicht_ihn()
    {
        Plansitzung sitzung = Plansitzung.OeffnenNurImport(Path.Combine(Testdaten.Referenz, "eingabe", "R26_Liga mit Koppelterminen.xml"), Path.GetTempPath());
        Verband dttb = Verband.Finden("dttb");
        (int tage, bool wochenende, int pause) = Verbandsprofil.Abstaende(dttb);
        sitzung.AbstaendeFuerDieseSitzung(tage, wochenende, pause);
        sitzung.KostenartenWeglassenFuerDieseSitzung(Verbandsprofil.Unberuecksichtigt(dttb));
        Stufeneinteilung einteilung = Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, Verbandsprofil.EinteilungWieMeinl(dttb)!.Vervollstaendigt(), koppeln: true);
        Staffel staffel = sitzung.Staffel with { BestehenderSpielplan = [], Kriterienstufen = einteilung.Text() };
        Kostenkriterium[] teuer = [Kostenkriterium.Auswaertskoppel, Kostenkriterium.WechselSerie, Kostenkriterium.UngleichHeimAuswaerts];
        Gruppenbeweis? beweis = null;
        IReadOnlyList<Spiel> plan = [];
        Schrankenbericht bericht = Ligaschranke.Berechnen(
            staffel,
            sitzung.Optionen,
            new Cpsatbruecke(2),
            TimeSpan.FromSeconds(20),
            einteilung,
            f =>
            {
                Volatile.Write(ref beweis, f.Beweis ?? Volatile.Read(ref beweis));
                plan = f.Plan is { Count: > 0 } neu ? neu : plan;
            },
            aufhoeren: () => Volatile.Read(ref beweis) is not null,
            laufzeit: Stufenschranke.Laufzeit,
            mitVarianten: false,
            danach: [teuer, [.. teuer, Kostenkriterium.Spielverteilung]]);

        Assert.NotNull(beweis);
        Assert.Contains(Kostenkriterium.Auswaertskoppel, beweis.Gewichte.Keys);
        Assert.Contains(Kostenkriterium.WechselSerie, beweis.Gewichte.Keys);
        int Summe(IReadOnlyList<Spiel> p)
        {
            double[] anzahl = Stufeneinteilung.Anzahlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = p }, sitzung.Optionen)).Anzahl;
            return beweis.Gewichte.Sum(g => g.Value * (int)Math.Round(anzahl[(int)g.Key]));
        }

        Assert.Equal(beweis.Wert, Math.Min(Summe(bericht.Plan), Summe(plan)));
    }
}
