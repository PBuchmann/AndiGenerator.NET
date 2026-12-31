// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation.Tests;

/// <summary>Dialog „Über“: Urheber, Rechtshinweise nach GPL-3.0 Abschnitt 5d und Version.</summary>
public sealed class UeberTests
{
    [Fact]
    public async Task Ueber_nennt_Urheber_Lizenz_und_oeffnet_den_Lizenztext()
    {
        var o = new TestOberflaeche();
        var ueber = new UeberViewModel(o, "1.2.3");

        Assert.Equal("Version 1.2.3", ueber.Version);
        Assert.Contains("Andreas Hofmann", UeberViewModel.Original, StringComparison.Ordinal);
        Assert.Contains("Peter Buchmann", UeberViewModel.Portierung, StringComparison.Ordinal);
        Assert.Contains("Claude", UeberViewModel.Entstehung, StringComparison.Ordinal);
        Assert.Contains("GNU General Public License, Version 3", UeberViewModel.Lizenzhinweis, StringComparison.Ordinal);
        Assert.Contains("OHNE JEDE GEWÄHRLEISTUNG", UeberViewModel.Lizenzhinweis, StringComparison.Ordinal);
        Assert.NotEmpty(UeberViewModel.Programm);
        Assert.NotEmpty(UeberViewModel.Beschreibung);
        Assert.Contains("SkiaSharp", UeberViewModel.Drittbibliotheken, StringComparison.Ordinal);

        await ueber.LizenzAnzeigenCommand.ExecuteAsync(null);

        Assert.Equal(new Uri(UeberViewModel.Lizenzadresse), Assert.Single(o.Adressen));
    }

    [Fact]
    public void Version_ohne_Quelltextstand()
    {
        string version = UeberViewModel.VersionVon(typeof(UeberViewModel).Assembly);
        Assert.DoesNotContain('+', version);
        Assert.Matches(@"^\d+\.\d+", version);
    }

    [Fact]
    public void Update_Suche_ist_standardmaessig_an_und_wird_gespeichert()
    {
        var o = new TestOberflaeche();
        string basis = Path.Combine(Path.GetTempPath(), "andigen-ueber-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.False(new UeberViewModel(o, "1.0").HatEinstellungen);
            Assert.True(Programmeinstellungen.Laden(basis).UpdatesSuchen);

            var ueber = new UeberViewModel(o, "1.0", basis);
            Assert.True(ueber.HatEinstellungen);
            Assert.True(ueber.UpdatesSuchen);

            ueber.UpdatesSuchen = false;
            Assert.False(Programmeinstellungen.Laden(basis).UpdatesSuchen);
            Assert.False(new UeberViewModel(o, "1.0", basis).UpdatesSuchen);

            // Der Versuch mit Gedächtnis und Szenarien ist an und bleibt beim Speichern anderer Einstellungen erhalten.
            Assert.True(Programmeinstellungen.Laden(basis).VersuchSzenarien);
            (Programmeinstellungen.Laden(basis) with { VersuchSzenarien = false }).Speichern(basis);
            ueber.UpdatesSuchen = true;
            Assert.False(Programmeinstellungen.Laden(basis).VersuchSzenarien);

            File.WriteAllLines(Path.Combine(basis, Programmeinstellungen.Dateiname), ["unbekannt=1", "updates-suchen=vielleicht"]);
            Assert.True(Programmeinstellungen.Laden(basis).UpdatesSuchen);
            Assert.Empty(o.Meldungen);
        }
        finally
        {
            if (Directory.Exists(basis))
            {
                Directory.Delete(basis, recursive: true);
            }
        }
    }

    [Fact]
    public void Verband_ist_standardmaessig_RTTVR_und_wird_mit_den_Programmeinstellungen_gespeichert()
    {
        string basis = Path.Combine(Path.GetTempPath(), "andigen-verband-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal(Verband.Rttvr, Programmeinstellungen.Laden(basis).GewaehlterVerband);

            Assert.False(Programmeinstellungen.Laden(basis).VerbandFestgelegt);

            // Ohne Wahl wird kein Verband gespeichert (dann ist der RTTVR vorgewählt), mit Wahl schon.
            (Programmeinstellungen.Laden(basis) with { UpdatesSuchen = false }).Speichern(basis);
            Assert.DoesNotContain(File.ReadAllLines(Path.Combine(basis, Programmeinstellungen.Dateiname)), z => z.StartsWith("verband=", StringComparison.Ordinal));
            Assert.False(Programmeinstellungen.Laden(basis).VerbandFestgelegt);
            (Programmeinstellungen.Laden(basis) with { VerbandKennung = Verband.Rttvr.Kennung }).Speichern(basis);
            Assert.Contains("verband=rttvr", File.ReadAllLines(Path.Combine(basis, Programmeinstellungen.Dateiname)));
            Assert.True(Programmeinstellungen.Laden(basis).VerbandFestgelegt);

            // Eine unbekannte Kennung gilt als Standard, die übrigen Einstellungen bleiben.
            File.WriteAllLines(Path.Combine(basis, Programmeinstellungen.Dateiname), ["verband=unbekannt", "updates-suchen=nein"]);
            Assert.Equal(Verband.Standard, Programmeinstellungen.Laden(basis).GewaehlterVerband);
            Assert.False(Programmeinstellungen.Laden(basis).VerbandFestgelegt);
            Assert.False(Programmeinstellungen.Laden(basis).UpdatesSuchen);
        }
        finally
        {
            if (Directory.Exists(basis))
            {
                Directory.Delete(basis, recursive: true);
            }
        }
    }

    [Fact]
    public void Verbandsprofile_teilen_jedes_Kriterium_genau_einmal_ein()
    {
        Assert.Equal(Stufeneinteilung.Standard.Vervollstaendigt().Text(), Verbandsprofil.Einteilung(Verband.Rttvr).Text());
        foreach (Verband verband in Verband.Alle)
        {
            Stufeneinteilung e = Verbandsprofil.Einteilung(verband);
            List<Kostenkriterium> alle = [.. e.A, .. e.B, .. e.C];
            Assert.Equal(alle.Count, alle.Distinct().Count());
            Assert.Equal(Enum.GetValues<Kostenkriterium>().Count(k => !Stufeneinteilung.Ersetzt(k)), alle.Count);
            Assert.Contains(Kostenkriterium.Hallenbelegung, e.A);
            Assert.Contains(Kostenkriterium.Sperrtermine, e.A);
        }

        // Meinl: „zusammen/im Wechsel mit“ ist im HTTV schwer, Pflichtspiele prüft der BTTV nicht (ganz hinten in C).
        Verband httv = Verband.Alle.Single(v => v.Kennung == "httv");
        Verband bttv = Verband.Alle.Single(v => v.Kennung == "bttv");
        Assert.Contains(Kostenkriterium.GleicheHeimtermine, Verbandsprofil.Einteilung(httv).A);

        // „Nicht unter der Woche bei diesem Gegner“ ist überall Pflicht (Peter, 31.12.2026); eine Einteilung von vorher gilt weiter als die eines Profils.
        Assert.All(Verband.Alle, v =>
        {
            Stufeneinteilung e = Verbandsprofil.Einteilung(v);
            Assert.Contains(Kostenkriterium.SechzigKilometerRegel, e.A);
            Assert.True(Verbandsprofil.IstEinteilungEinesProfils(e with { A = [.. e.A.Where(k => k != Kostenkriterium.SechzigKilometerRegel)], C = [.. e.C, Kostenkriterium.SechzigKilometerRegel] }));
        });
        Assert.Contains(Kostenkriterium.Heimkoppel, Verbandsprofil.Einteilung(bttv).A);
        Assert.Contains(Kostenkriterium.Pflichtspieltage, Verbandsprofil.Einteilung(bttv).C.TakeLast(3));

        // Bei allen Verbänden des Meinl-Generators alle Sperrtermine in A (Peter, 25.12.2026), beim RTTVR die von Mannschaften mit vielen in B.
        Verband dttb = Verband.Alle.Single(v => v.Kennung == "dttb");
        Assert.All(Verband.Alle, v => Assert.Contains(Kostenkriterium.SperrtermineViele, v == Verband.Rttvr ? Verbandsprofil.Einteilung(v).B : Verbandsprofil.Einteilung(v).A));

        // Ausweichtermine bieten BTTV und TTVWH nicht an (Screenshots 20.12.2026): ganz hinten in C.
        Verband ttvwh = Verband.Alle.Single(v => v.Kennung == "ttvwh");
        Assert.Equal(Kostenkriterium.Ausweichtermine, Verbandsprofil.Einteilung(bttv).C[^1]);
        Assert.Equal(Kostenkriterium.Ausweichtermine, Verbandsprofil.Einteilung(ttvwh).C[^1]);

        // Der Mindestabstand ist bei ihnen ein Wunsch (Peter, 25.12.2026).
        Assert.All(Verband.Alle, v => Assert.Equal(v != Verband.Rttvr, Verbandsprofil.Einteilung(v).B.Contains(Kostenkriterium.DreiTageAbstand)));

        // Was der Verband nicht prüft, steht in keiner anderen Stufe als C und zählt dort nicht (Peter, 22.12.2026).
        Assert.Empty(Verbandsprofil.Unberuecksichtigt(Verband.Rttvr));
        Assert.All(Verband.Alle, v => Assert.All(Verbandsprofil.Unberuecksichtigt(v), a => Assert.Equal(Stufe.C, Verbandsprofil.Einteilung(v).StufeVon((Kostenkriterium)(int)a))));
        Assert.Contains(MannschaftsKostenart.ParalleleSpiele, Verbandsprofil.Unberuecksichtigt(dttb));

        // Parallele Spiele wie bei Meinl, auf Wunsch überall als Wunsch der Vereine (Peter, 27.12.2026).
        Assert.Equal(["bttv", "rttvr"], Verband.Alle.Where(Verbandsprofil.ParalleleZaehlen).Select(v => v.Kennung).Order());
        Assert.All(Verband.Alle, v =>
        {
            Assert.DoesNotContain(MannschaftsKostenart.ParalleleSpiele, Verbandsprofil.Unberuecksichtigt(v, true));
            Assert.Equal(v.Kennung != "bttv" && v != Verband.Rttvr, Verbandsprofil.Unberuecksichtigt(v, false).Contains(MannschaftsKostenart.ParalleleSpiele));
            Assert.True(Verbandsprofil.GuterPlan(v, null) && !Verbandsprofil.Gewaehlt(v, null).WieMeinl);
            Assert.Equal(v != Verband.Rttvr, Verbandsprofil.Gewaehlt(v, false).WieMeinl);
            Stufeneinteilung mit = Verbandsprofil.MitParallelen(Verbandsprofil.Einteilung(v), true);
            Assert.Contains(Kostenkriterium.ParalleleSpiele, mit.B);
            Assert.True(Verbandsprofil.IstEinteilungEinesProfils(mit));

            // Lange Serien und enge Spiele stehen immer vor den parallelen, nur beim RTTVR nicht (Peter, 28.12.2026).
            Stufeneinteilung gut = Stufeneinteilung.AusText(Verbandsprofil.Gewaehlt(v, null).Text());
            Assert.True(Verbandsprofil.IstEinteilungEinesProfils(gut));
            Assert.Equal(v == Verband.Rttvr ? Vorgabenvorrang.Gleich : Vorgabenvorrang.VorParallelen, gut.Vorrang);
            Assert.Equal(v == Verband.Rttvr, Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, gut).B.Contains(Kostenkriterium.ParalleleSpiele));
            Assert.Equal(v == Verband.Rttvr, Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, gut).B.Contains(Kostenkriterium.Ausweichtermine));
            foreach (bool koppeln in new[] { true, false })
            {
                Stufeneinteilung suche = Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, gut, koppeln);
                if (suche.StufeVon(Kostenkriterium.ParalleleSpiele) == Stufe.C)
                {
                    Assert.Contains(Kostenkriterium.ParalleleSpiele, Schwerpunkte.Vorgaben(Schwerpunkt.Wuensche, gut, koppeln).Keys);
                    int erwartet = v == Verband.Rttvr ? 5 : 50;
                    Assert.Equal((erwartet, 1), (suche.Vorgabengewicht(Kostenkriterium.WechselSerie), suche.Vorgabengewicht(Kostenkriterium.ParalleleSpiele)));
                }
            }
        });

        // Abstände nach Meinl: 5 Tage, beim HTTV höchstens ein Spiel je Woche; der RTTVR wie bisher.
        Assert.Equal((5, true, 14), Verbandsprofil.Abstaende(httv));
        Assert.Equal((5, false, 14), Verbandsprofil.Abstaende(bttv));
        Assert.Equal((Berechnungsoptionen.StandardMindestabstand, false, 0), Verbandsprofil.Abstaende(Verband.Rttvr));
    }

    /// <summary>Das Verfahren „zusammen/im Wechsel mit“ (Peter, 25.12.2026): beide Wünsche und Sperrtermine Pflicht, Koppeln und parallele Spiele zählen nicht.</summary>
    [Fact]
    public void Zusammen_und_im_Wechsel_mit_haben_eine_eigene_Einteilung()
    {
        Stufeneinteilung e = Verbandsprofil.EinteilungNachVereinswuenschen();
        List<Kostenkriterium> alle = [.. e.A, .. e.B, .. e.C];
        Assert.Equal(Enum.GetValues<Kostenkriterium>().Count(k => !Stufeneinteilung.Ersetzt(k)), alle.Distinct().Count());
        Assert.Equal(alle.Count, alle.Distinct().Count());
        Assert.Equal(Stufe.A, e.StufeVon(Kostenkriterium.GleicheHeimtermine));
        Assert.Equal(Stufe.A, e.StufeVon(Kostenkriterium.SperrtermineViele));
        Assert.Equal(Stufe.B, e.StufeVon(Kostenkriterium.Ausweichtermine));
        Assert.All(Verbandsprofil.OhneBeiVereinswuenschen(), a => Assert.Equal(Stufe.C, e.StufeVon((Kostenkriterium)(int)a)));

        // Nach der Pflicht zählt alles zusammen mit Meinls Preisen; das bleibt beim Speichern erhalten und gilt nur hier.
        Assert.True(Stufeneinteilung.AusText(e.Text()).WieMeinl);
        Assert.All(Verband.Alle, v => Assert.False(Verbandsprofil.Einteilung(v).WieMeinl));
        Stufeneinteilung suche = Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, e);
        Assert.Empty(suche.B);
        Assert.Equal(e.A, suche.A);
        Assert.Empty(Schwerpunkte.Vorgaben(Schwerpunkt.Wuensche, e));
    }

    [Fact]
    public void Plaene_zur_Wahl_beschreiben_Abstand_und_Wuensche_des_Verbands()
    {
        static string Text(string kennung, Schwerpunkt s)
        {
            Verband v = Verband.Alle.Single(x => x.Kennung == kennung);
            (int tage, bool wochenende, _) = Verbandsprofil.Abstaende(v);
            return Schwerpunkte.Beschreibung(s, Verbandsprofil.Einteilung(v), Berechnungsoptionen.Standard with { Mindestabstand = tage, WochenendeDazwischen = wochenende });
        }

        Assert.Equal(
            "Erst die Wünsche der Vereine (Koppeln, gleich viele Heim- und Auswärtsspiele, Ausweichtermine), dann Mindestabstand (5 Tage) und keine langen Serien, dann der Rest.",
            Text("dttb", Schwerpunkt.Wuensche));
        Assert.Equal("Erst Heim-/Auswärtswechsel und Mindestabstand (4 Tage), dann die Wünsche der Vereine.", Text("rttvr", Schwerpunkt.Wechsel));
        Assert.Equal("Erst höchstens ein Spiel je Woche, dann zählen die übrigen Wünsche der Vereine, lange Serien und 2 Spiele pro Woche gleich viel.", Text("httv", Schwerpunkt.WenigeDoppelbelastungen));

        // Mit Koppeln stehen sie vor dem Wechsel (Peter, 24.12.2026); den Plan „Wechsel“ des RTTVR nimmt KoppelnZuerst aus.
        Assert.Equal(
            "Erst die Koppeln, dann Heim-/Auswärtswechsel und Mindestabstand (4 Tage), dann die übrigen Wünsche der Vereine.",
            Schwerpunkte.Beschreibung(Schwerpunkt.Wechsel, Verbandsprofil.Einteilung(Verband.Rttvr), Berechnungsoptionen.Standard, koppeln: true));

        // Beim TTVWH ist der Abstand selbst ein Wunsch: Er steht in der Aufzählung, nicht noch einmal für sich.
        Assert.Equal(
            "Erst die Wünsche der Vereine (Koppeln, gleich viele Heim- und Auswärtsspiele), dann Mindestabstand (5 Tage) und keine langen Serien, dann der Rest.",
            Text("ttvwh", Schwerpunkt.Wuensche));
        Assert.Equal("Wünsche der Vereine und Heim-/Auswärtswechsel zählen gleich viel; 2 Spiele pro Woche, wo es nichts kostet.", Text("ttvwh", Schwerpunkt.Ausgewogen));
    }

    [Fact]
    public void Nur_beim_RTTVR_steht_im_Plan_Wechsel_der_Wechsel_vor_den_Koppeln()
    {
        foreach (Verband v in Verband.Alle)
        {
            bool rttvr = v == Verband.Rttvr;
            bool vorKoppeln = Verbandsprofil.WechselVorKoppeln(v);
            Assert.Equal(rttvr, vorKoppeln);
            foreach (Schwerpunkt s in Enum.GetValues<Schwerpunkt>())
            {
                Assert.Equal(!(rttvr && s == Schwerpunkt.Wechsel), Schwerpunkte.KoppelnZuerst(s, koppeln: true, vorKoppeln));
                Assert.False(Schwerpunkte.KoppelnZuerst(s, koppeln: false, vorKoppeln));
            }
        }

        Stufeneinteilung basis = Verbandsprofil.Einteilung(Verband.Rttvr);
        bool koppeln = Schwerpunkte.KoppelnZuerst(Schwerpunkt.Wechsel, koppeln: true, wechselVorKoppeln: true);
        Stufeneinteilung wechsel = Schwerpunkte.Einteilung(Schwerpunkt.Wechsel, basis, koppeln);
        Assert.Equal([Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie, Kostenkriterium.DreiTageAbstand], wechsel.B);
        Assert.Equal(basis.A, wechsel.A);
        Assert.Contains(Kostenkriterium.Heimkoppel, Schwerpunkte.Vorgaben(Schwerpunkt.Wechsel, basis, koppeln).Keys);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Kein_Plan_zur_Wahl_laesst_lange_Serien_liegen(bool koppeln)
    {
        // Peter, 27.12.2026: Jeder Plan drückt sie vorn (B) oder als Vorgabe, keiner erst im übrigen Feinschliff.
        foreach (Stufeneinteilung basis in Verband.Alle.Select(Verbandsprofil.Einteilung))
        {
            foreach (Schwerpunkt s in new[] { Schwerpunkt.Wuensche, Schwerpunkt.WenigeDoppelbelastungen, Schwerpunkt.Ausgewogen, Schwerpunkt.Wechsel })
            {
                Assert.True(Schwerpunkte.Einteilung(s, basis, koppeln).B.Contains(Kostenkriterium.WechselSerie)
                    || Schwerpunkte.Vorgaben(s, basis, koppeln).ContainsKey(Kostenkriterium.WechselSerie));
            }
        }
    }

    [Fact]
    public void Koppeln_stehen_in_jedem_Plan_zur_Wahl_vor_dem_Wechsel()
    {
        Kostenkriterium[] koppeln = [Kostenkriterium.Heimkoppel, Kostenkriterium.Auswaertskoppel];
        foreach (Verband v in Verband.Alle)
        {
            Stufeneinteilung basis = Verbandsprofil.Einteilung(v);
            foreach (Schwerpunkt s in new[] { Schwerpunkt.Wuensche, Schwerpunkt.Ausgewogen, Schwerpunkt.Wechsel, Schwerpunkt.WenigeDoppelbelastungen })
            {
                Stufeneinteilung e = Schwerpunkte.Einteilung(s, basis, koppeln: true);
                IReadOnlyDictionary<Kostenkriterium, int> vorgaben = Schwerpunkte.Vorgaben(s, basis, koppeln: true);
                int Rang(Kostenkriterium k) => (int)e.StufeVon(k) + (e.StufeVon(k) == Stufe.C && !vorgaben.ContainsKey(k) ? 1 : 0);

                Assert.Equal(basis.A, e.A);
                Assert.True(koppeln.Max(Rang) < Rang(Kostenkriterium.WechselFenster), $"{v.Kennung} {s}");

                // Lange Serien stehen nur bei „Keine Spiele kurz hintereinander“ gleichauf mit den Koppeln (Peter, 27.12.2026).
                int abstand = Rang(Kostenkriterium.WechselSerie) - koppeln.Max(Rang);
                Assert.True(s == Schwerpunkt.WenigeDoppelbelastungen ? abstand == 0 : abstand > 0, $"{v.Kennung} {s}");
            }

            // Gleich viele Heim- und Auswärtsspiele bleiben ein Wunsch, wo sie einer sind; Abstand und Serien folgen gleich gewichtet.
            Stufeneinteilung wuensche = Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, basis, koppeln: true);
            Assert.Equal(basis.StufeVon(Kostenkriterium.UngleichHeimAuswaerts), wuensche.StufeVon(Kostenkriterium.UngleichHeimAuswaerts));
            IReadOnlyDictionary<Kostenkriterium, int> danach = Schwerpunkte.Vorgaben(Schwerpunkt.Wuensche, basis, koppeln: true);
            Assert.Contains(Kostenkriterium.DreiTageAbstand, danach.Keys);
            Assert.Contains(Kostenkriterium.WechselSerie, danach.Keys);

            // Heimkoppeln „wenn möglich“ stehen unter den übrigen Koppeln (Peter, 28.12.2026).
            Assert.Contains(Kostenkriterium.HeimkoppelWennMoeglich, danach.Keys);
            Assert.DoesNotContain(Kostenkriterium.HeimkoppelWennMoeglich, wuensche.B);

            // Parallele Spiele der Nachbarmannschaften kommen nach den Koppeln, ohne Koppeln bleiben sie ein Wunsch (Peter, 25.12.2026).
            bool parallele = basis.B.Contains(Kostenkriterium.ParalleleSpiele);
            Assert.DoesNotContain(Kostenkriterium.ParalleleSpiele, wuensche.B);
            Assert.Equal(parallele, danach.ContainsKey(Kostenkriterium.ParalleleSpiele));
            Assert.Equal(parallele, Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, basis).B.Contains(Kostenkriterium.ParalleleSpiele));
            Assert.False(Schwerpunkte.Vorgaben(Schwerpunkt.WenigeDoppelbelastungen, basis, koppeln: true).ContainsKey(Kostenkriterium.ParalleleSpiele));
        }
    }

    [Fact]
    public void Mindestspiele_des_Verbands_werden_Pflichtspielzeiten_in_der_Saison()
    {
        var beginn = new DateOnly(2025, 9, 5);
        var ende = new DateOnly(2026, 5, 12);
        Verband dttb = Verband.Alle.Single(v => v.Kennung == "dttb");
        Verband battv = Verband.Alle.Single(v => v.Kennung == "battv");

        Assert.Equal(
            [
                new Pflichtspielzeit(beginn, new DateOnly(2025, 10, 31), 3),
                new Pflichtspielzeit(new DateOnly(2025, 11, 1), new DateOnly(2025, 12, 31), 3),
                new Pflichtspielzeit(new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 28), 3),
                new Pflichtspielzeit(new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 30), 3),
            ],
            Verbandsprofil.Mindestspielzeiten(dttb, beginn, ende));
        IReadOnlyList<Pflichtspielzeit> baden = Verbandsprofil.Mindestspielzeiten(battv, beginn, ende);
        Assert.Equal([1, 2, 1, 1, 1, 1, 1, 2], baden.Select(z => z.Anzahl));
        Assert.Equal(new DateOnly(2026, 4, 30), baden[^1].Bis);
        Assert.Empty(Verbandsprofil.Mindestspielzeiten(Verband.Rttvr, beginn, ende));
    }

    [Fact]
    public void Mindestspiele_eines_anderen_Verbands_bleiben_nach_dem_Wechsel_nicht_stehen()
    {
        var beginn = new DateOnly(2026, 9, 1);
        var ende = new DateOnly(2027, 4, 30);
        Verband dttb = Verband.Alle.Single(v => v.Kennung == "dttb");
        Verband battv = Verband.Alle.Single(v => v.Kennung == "battv");
        var woche = new Pflichtspielzeit(new DateOnly(2027, 4, 12), new DateOnly(2027, 4, 18), 1);
        IReadOnlyList<Pflichtspielzeit> baden = Verbandsprofil.Mindestspielzeiten(battv, beginn, ende);
        IReadOnlyList<Pflichtspielzeit> bund = Verbandsprofil.Mindestspielzeiten(dttb, beginn, ende);

        // Der ganze Satz des anderen Verbands geht, der eigene und die Zeiten aus click-TT bleiben.
        Assert.Equal([.. bund, woche], Verbandsprofil.OhneAndereVerbaende([.. bund, .. baden, woche], dttb, beginn, ende));
        Assert.Equal([woche], Verbandsprofil.OhneAndereVerbaende([.. baden, woche], Verband.Rttvr, beginn, ende));

        // Einzelne Zeiträume können vom Klassenleiter stammen: Sie bleiben.
        Assert.Equal([baden[0], woche], Verbandsprofil.OhneAndereVerbaende([baden[0], woche], dttb, beginn, ende));
    }

    [Fact]
    public void Mindestspiele_wechseln_mit_dem_Profil_und_lassen_eigene_Zeitraeume_stehen()
    {
        var beginn = new DateOnly(2026, 9, 1);
        var ende = new DateOnly(2027, 4, 30);
        string basis = Directory.CreateTempSubdirectory("andigen-mindestspiele-").FullName;
        string datei = Path.Combine(basis, "leer.xml");
        Plansitzung.NeueDateiAnlegen(datei);
        Datenbearbeitung d = Plansitzung.Oeffnen(datei, basis).DatenBearbeiten();
        Directory.Delete(basis, recursive: true);
        var eigene = new Pflichtspielzeit(new DateOnly(2027, 4, 12), new DateOnly(2027, 4, 18), 1);
        d.PflichtspielzeitenSpeichern([eigene]);
        Verband dttb = Verband.Finden("dttb");
        Verband battv = Verband.Finden("battv");

        // Ohne Mindestspiele und ohne Reste bleibt alles, wie es ist.
        Assert.False(d.MindestspieleAnwenden(Verband.Rttvr, beginn, ende));

        Assert.True(d.MindestspieleAnwenden(dttb, beginn, ende));
        Assert.Equal(5, d.Pflichtspielzeiten().Count);

        // Dasselbe Profil noch einmal: Was der Staffelleiter danach geändert hat, bleibt.
        List<Pflichtspielzeit> geaendert = [.. d.Pflichtspielzeiten().Skip(1).Select(z => z == eigene ? z : z with { Anzahl = 2 })];
        d.PflichtspielzeitenSpeichern(geaendert);
        Assert.False(d.MindestspieleAnwenden(dttb, beginn, ende));
        Assert.Equal(geaendert, d.Pflichtspielzeiten());

        // Der Wechsel entfernt auch geänderte und unvollständige Reste.
        Assert.True(d.MindestspieleAnwenden(battv, beginn, ende));
        Assert.Equal(Verbandsprofil.Mindestspielzeiten(battv, beginn, ende).Append(eigene).OrderBy(z => z.Von).ThenBy(z => z.Bis), d.Pflichtspielzeiten());
        Assert.True(d.MindestspieleAnwenden(Verband.Rttvr, beginn, ende));
        Assert.Equal([eigene], d.Pflichtspielzeiten());
        Assert.False(d.MindestspieleAnwenden(Verband.Rttvr, beginn, ende));
    }

    [Fact]
    public async Task Hauptfenster_zeigt_Ueber()
    {
        var o = new TestOberflaeche();
        string basis = Path.Combine(Path.GetTempPath(), "andigen-ueber-" + Guid.NewGuid().ToString("N"));
        using var hf = new HauptfensterViewModel(o, () => throw new InvalidOperationException("Keine Fenster im Test"), basis, null);

        await hf.UeberCommand.ExecuteAsync(null);

        Assert.Equal(["Über"], o.Aufrufe);
        Assert.StartsWith("Version ", o.Ueber!.Version, StringComparison.Ordinal);
    }
}
