// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Persistence.Tests;

/// <summary>Bewiesene Grenzen gelten über mehrere Läufe (Peter, 01.01.2027).</summary>
public sealed class GrenzgedaechtnisTests
{
    [Fact]
    public void Gleiche_Aufgaben_haben_denselben_Fingerabdruck()
    {
        static Ganzzahlmodell Modell(bool andersherum, double grenze)
        {
            var m = new Ganzzahlmodell();
            int a = m.Zahl(0, 1);
            int b = m.Zahl(0, 5);
            (List<(int, double)> Zeile, double Unten, double Oben)[] zeilen = [([(a, 1.0), (b, 2.0)], 1, double.PositiveInfinity), ([(a, 1.0), (b, -1.0)], double.NegativeInfinity, grenze)];
            foreach ((List<(int, double)> zeile, double unten, double oben) in andersherum ? zeilen.Reverse() : zeilen)
            {
                if (andersherum)
                {
                    m.Zeile([.. zeile.AsEnumerable().Reverse()], unten, oben);
                    m.Zeile([(b, 1.0)], 0, 9); // verbietet nichts
                    m.Zeile(zeile, unten, double.IsInfinity(oben) ? oben : oben + 3); // dieselbe Zeile, nur weiter
                }
                else
                {
                    m.Zeile(zeile, unten, oben);
                }
            }

            return m;
        }

        List<(int, double)> ziel = [(0, 1.0), (1, 3.0)];
        string eins = Modell(andersherum: false, 2).Fingerabdruck(ziel);
        Assert.Equal(eins, Modell(andersherum: true, 2).Fingerabdruck([(1, 3.0), (0, 1.0)]));
        Assert.NotEqual(eins, Modell(andersherum: false, 1).Fingerabdruck(ziel));
        Assert.NotEqual(eins, Modell(andersherum: false, 2).Fingerabdruck([(0, 1.0), (1, 2.0)]));
    }

    [Fact]
    public void Eine_Grenze_sinkt_nicht_wieder_und_bleibt_in_der_Datei()
    {
        var g = new Grenzgedaechtnis();
        g.Merken("a", 7, 9, TimeSpan.FromSeconds(20));
        g.Merken("a", 5, null, TimeSpan.FromSeconds(30));
        Assert.Equal((7, false, 50.0), (g.Holen("a")!.Wert, g.Holen("a")!.Erreicht, g.Holen("a")!.Gerechnet.TotalSeconds));
        g.Merken("a", 8, 8, TimeSpan.Zero);
        g.Merken("a", 8, 9, TimeSpan.Zero); // schlechter gefunden, aber die 8 gibt es
        Assert.Equal((8, true), (g.Holen("a")!.Wert, g.Holen("a")!.Erreicht));

        string ordner = Directory.CreateTempSubdirectory("grenzen").FullName;
        try
        {
            var wissen = new Grenzwissen("ABC", 4, null, [new Gruppengrenze(new Dictionary<Kostenkriterium, int> { [Kostenkriterium.WechselSerie] = 50, [Kostenkriterium.Auswaertskoppel] = 5000 }, 40_050) { Art = Grenzart.Vorn }]);
            Grenzablage.Speichern(ordner, g, wissen);
            (Grenzgedaechtnis wieder, Grenzwissen? gelesen) = Grenzablage.Laden(ordner);
            Assert.Equal(g.Holen("a"), wieder.Holen("a"));
            Assert.Equal(("ABC", 4, null), (gelesen!.Abdruck, gelesen.Pflicht, gelesen.Wuensche));
            Gruppengrenze vorn = Assert.Single(gelesen.Grenzen);
            Assert.Equal((Grenzart.Vorn, 40_050, 5000), (vorn.Art, vorn.Wert, vorn.Gewichte[Kostenkriterium.Auswaertskoppel]));

            File.WriteAllText(Path.Combine(ordner, Grenzablage.Dateiname), "<grenzen><aufgabe wert=\"x\"/>");
            Assert.Null(Grenzablage.Laden(ordner).Wissen); // unlesbar: von vorn
        }
        finally
        {
            Directory.Delete(ordner, recursive: true);
        }
    }

    [Fact]
    public void Wissen_waechst_und_gilt_fuer_den_naechsten_Lauf()
    {
        var vorn = new Dictionary<Kostenkriterium, int> { [Kostenkriterium.Auswaertskoppel] = 5000, [Kostenkriterium.WechselSerie] = 50 };
        static Gruppengrenze Eins(Kostenkriterium k, int wert, Grenzart art) => new(new Dictionary<Kostenkriterium, int> { [k] = 1 }, wert) { Art = art };
        Schwerpunktlauf Lauf(int serien, int grenze, params Gruppengrenze[] mehr) => new(Schwerpunkt.Wuensche, [], new Planmerkmale(0, 0, 0, 0, new Dictionary<Kostenkriterium, int> { [Kostenkriterium.Auswaertskoppel] = 8, [Kostenkriterium.WechselSerie] = serien }), Schwerpunktzustand.Ausgereizt, TimeSpan.Zero, 4, 8)
        {
            Grenzen = [new Gruppengrenze(vorn, grenze) { Art = Grenzart.Vorn }, .. mehr],
        };

        // Ohne Beweis bei der ersten Gruppe gelten die Grenzen danach nur für diesen einen Plan.
        Grenzwissen w = new Grenzwissen("ABC", null, null, []).Mit(Lauf(20, 40_500, Eins(Kostenkriterium.ParalleleSpiele, 30, Grenzart.Danach), Eins(Kostenkriterium.ParalleleSpiele, 12, Grenzart.Allein)));
        Assert.Equal((4, 8), (w.Pflicht, w.Wuensche));
        Assert.Equal([Grenzart.Vorn, Grenzart.Allein], w.Grenzen.Select(g => g.Art));
        w = w.Mit(Lauf(20, 41_000, Eins(Kostenkriterium.ParalleleSpiele, 30, Grenzart.Danach), Eins(Kostenkriterium.ParalleleSpiele, 10, Grenzart.Allein)));
        Assert.Equal([(Grenzart.Vorn, 41_000), (Grenzart.Allein, 12), (Grenzart.Danach, 30)], w.Grenzen.Select(g => (g.Art, g.Wert)));

        Schwerpunktlauf neu = w.Ergaenzen(Lauf(25, 40_000) with { SchrankeA = null });
        Assert.Equal((4, 41_000), (neu.SchrankeA, neu.Grenzen[0].Wert));
    }

    /// <summary>Der zweite Lauf kennt den Beweis des ersten: Er meldet ihn, sobald ein Plan ihn erreicht, und rechnet an nichts Bewiesenem mehr.</summary>
    [HighsFact]
    [Trait("Kategorie", "Lang")]
    public void Der_zweite_Lauf_beweist_nichts_noch_einmal()
    {
        (Staffel staffel, Domain.Optionen.Berechnungsoptionen optionen, Stufeneinteilung einteilung) = GruppenbeweisTests.WieMeinl(Path.Combine(Testdaten.Referenz, "eingabe", "R26_Liga mit Koppelterminen.xml"));
        Assert.Equal(Ligaschranke.Abdruck(staffel, optionen, einteilung), Ligaschranke.Abdruck(staffel, optionen, einteilung));
        Assert.NotEqual(Ligaschranke.Abdruck(staffel, optionen, einteilung), Ligaschranke.Abdruck(staffel with { Mannschaften = [staffel.Mannschaften[0] with { Heimspieltermine = [.. staffel.Mannschaften[0].Heimspieltermine.Skip(1)] }, .. staffel.Mannschaften.Skip(1)] }, optionen, einteilung));

        Kostenkriterium[] teuer = [Kostenkriterium.Auswaertskoppel, Kostenkriterium.WechselSerie, Kostenkriterium.UngleichHeimAuswaerts];
        var gedaechtnis = new Grenzgedaechtnis();
        (Gruppenbeweis Beweis, List<Gruppengrenze> Grenzen, IReadOnlyList<Spiel> Plan) Lauf()
        {
            Gruppenbeweis? beweis = null;
            var grenzen = new List<Gruppengrenze>();
            var sperre = new Lock();
            var uhr = Stopwatch.StartNew();
            Schrankenbericht bericht = Ligaschranke.Berechnen(
                staffel,
                optionen,
                new Cpsatbruecke(2),
                TimeSpan.FromSeconds(20),
                einteilung,
                f =>
                {
                    lock (sperre)
                    {
                        beweis = f.Beweis ?? beweis;
                        if (f.Grenze is { } g)
                        {
                            grenzen.Add(g);
                        }
                    }
                },
                aufhoeren: () => uhr.Elapsed > TimeSpan.FromMinutes(5) || (uhr.Elapsed > TimeSpan.FromSeconds(10) && Fertig()),
                laufzeit: Stufenschranke.Laufzeit,
                mitVarianten: false,
                danach: [teuer, [.. teuer, Kostenkriterium.Spielverteilung]],
                gedaechtnis: gedaechtnis);
            Assert.NotNull(beweis);
            return (beweis, grenzen, bericht.Plan);

            // Der Beweis ist da und danach wenigstens eine Grenze für ein Ziel allein.
            bool Fertig()
            {
                lock (sperre)
                {
                    return beweis is not null && grenzen.Exists(g => g.Art == Grenzart.Allein);
                }
            }
        }

        (Gruppenbeweis erster, List<Gruppengrenze> grenzen1, IReadOnlyList<Spiel> plan) = Lauf();
        Grenzeintrag[] bewiesen = [.. gedaechtnis.Eintraege().Where(e => e.Erreicht)];
        Assert.NotEmpty(bewiesen);

        // Für sich allein geht bei keinem Ziel weniger, als der Plan hat.
        double[] anzahl = Stufeneinteilung.Anzahlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen)).Anzahl;
        Gruppengrenze[] allein = [.. grenzen1.Where(g => g.Art == Grenzart.Allein)];
        Assert.NotEmpty(allein);
        Assert.All(allein, g => Assert.True(g.Wert <= anzahl[(int)g.Gewichte.Keys.Single()], g.Gewichte.Keys.Single().ToString()));

        (Gruppenbeweis zweiter, List<Gruppengrenze> grenzen2, _) = Lauf();
        Assert.Equal(erster.Wert, zweiter.Wert);
        Assert.Equal(erster.Wert, grenzen2.First(g => g.Art == Grenzart.Vorn).Wert); // gleich die höchste
        Assert.All(bewiesen, e => Assert.Equal((e.Wert, true), (gedaechtnis.Holen(e.Schluessel)!.Wert, gedaechtnis.Holen(e.Schluessel)!.Erreicht)));
    }
}
