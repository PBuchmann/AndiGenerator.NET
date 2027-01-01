// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Turniere;
using AndiGenerator.Persistence.Gemeinsam;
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

    /// <summary>Holt kurze Zeiten für den Test: eine halbe Minute insgesamt, Schritte von wenigen Sekunden.</summary>
    private static Variantenzeiten Kurz => Variantenzeiten.Standard with
    {
        Gesamt = TimeSpan.FromSeconds(30),
        HighsHoechstens = TimeSpan.FromSeconds(20),
        Mindestens = TimeSpan.FromSeconds(15),
        Vorlauf = TimeSpan.FromSeconds(6),
        Schrittzeit = TimeSpan.FromSeconds(5),
        Weiterrechnen = TimeSpan.FromSeconds(8),
        Nachlauf = TimeSpan.FromSeconds(10),
    };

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
    /// Nach dem Öffnen beginnt die Planung sofort (Automodus, keine Einrichtung); am Ende der Suche geht es gleich zur Bewertung
    /// (Peter, 23.11.2026): Fazit, Belege, Diagramme und der Stern zum Abwägen (Peter, 25.11.2026) – ein Punkt zeigt Gewinn und
    /// Preis, „Diesen Plan nehmen“ übernimmt ihn. „Weiter planen“ beginnt neu.
    /// </summary>
    /// <returns>Erledigt.</returns>
    [HighsFact]
    [Trait("Kategorie", "Lang")]
    public async Task Oeffnen_rechnet_und_zeigt_danach_die_Bewertung_mit_dem_Stern()
    {
        // Wie auf dem echten UI-Thread: Aufrufe der Oberfläche laufen erst beim Warten, auf dem Thread des Tests.
        o.Sammeln = true;
        using HauptfensterViewModel hf = Neu();
        NormalmodusViewModel n = hf.Normal;
        n.Zeiten = Kurz;
        n.MitPlanwahl = false; // die alte Seite „Rechnen“ (bis zum Rückbau)
        n.SternRegel = new Laufzeitregel(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(1));
        n.VerringernDauer = TimeSpan.FromSeconds(8);
        Assert.False(n.PlanErstellenCommand.CanExecute(null));

        // Öffnen führt immer durch die Einrichtung (Peter, 19.12.2026); danach plant der Automodus, HiGHS daneben.
        await n.OeffnenCommand.ExecuteAsync(null);
        Assert.True(n.IstGeoeffnet);
        Assert.True(n.Dateien[0].Geladen);
        Assert.False(n.HatHinderung);
        Assert.True(hf.ZeigtEinrichtung);
        Assert.True(n.EinrichtungAnzeigen);
        Assert.False(hf.ZeigtNormalAnsicht);
        Assert.Contains(hf.Einrichtung!.Schritte, s => s.Titel == "Verbandsprofil" && s.Zustand == Schrittzustand.Offen);
        Assert.False(n.Laeuft);
        await hf.Einrichtung.AbschliessenCommand.ExecuteAsync(null);
        Assert.False(hf.ZeigtEinrichtung);
        Assert.False(n.EinrichtungAnzeigen);
        await WartenAsync(() => n.Laeuft, 10);
        Assert.True(n.Laeuft);
        Assert.False(hf.Laeuft);
        Assert.Equal(Normalseite.Planung, n.Seite);
        Assert.NotEmpty(n.HighsText);
        Assert.True(hf.ExperteCommand.CanExecute(null));

        // Pause und Weiter.
        n.PauseCommand.Execute(null);
        Assert.True(n.Pausiert);
        Assert.Equal("Weiter", n.PauseText);
        n.PauseCommand.Execute(null);
        Assert.True(n.Rechnet);

        // Verringern beim Rechnen (Peter, 29.11.2026): Klick auf ein Kriterium, „Verringern“ – der Hauptlauf versucht weniger.
        await WartenAsync(() => n.Saisongruppen.Count > 0 || n.Seite == Normalseite.Ergebnis, 30);
        if (n.Seite == Normalseite.Planung && n.Saisongruppen.SelectMany(g => g.Arten).OrderByDescending(a => a.Anzahl).FirstOrDefault() is { } beimRechnen)
        {
            n.SaisonartCommand.Execute(beimRechnen);
            Assert.True(n.HatArtwahl);
            Assert.Equal(beimRechnen.Kriterium, n.Artwahl!.Kriterium);
            n.VerringernCommand.Execute(null);
            Assert.True(n.HatVerringernMeldung);

            // Höchstens (Peter, 30.11.2026): gilt beim Rechnen sofort, nur für diese Sitzung; leer hebt die Grenze auf.
            n.GrenzeEingabe = "0";
            n.GrenzeCommand.Execute(null);
            Assert.Equal(0, n.Grenzen[beimRechnen.Kriterium]);
            Assert.Contains("höchstens 0", n.ArtwahlZeile, StringComparison.Ordinal);
            Assert.True(n.HatGrenzeMeldung);
            Assert.EndsWith("max 0", n.Saisongruppen.SelectMany(g => g.Arten).Single(a => a.Kriterium == beimRechnen.Kriterium).Zahl, StringComparison.Ordinal);
            Assert.True(string.IsNullOrEmpty(hf.Sitzung?.Staffel.Kriteriengrenzen));
            n.GrenzeEingabe = string.Empty;
            n.GrenzeCommand.Execute(null);
            Assert.Empty(n.Grenzen);
            n.ArtSchliessenCommand.Execute(null);
            Assert.False(n.HatArtwahl);
        }

        // Ist die Suche zu Ende, kommt gleich die Bewertung mit dem besten Plan.
        await WartenAsync(() => n.Seite == Normalseite.Ergebnis, 120);
        Assert.Equal(Normalseite.Ergebnis, n.Seite);
        Assert.False(n.Laeuft);
        Assert.NotEmpty(n.FazitTitel);
        Assert.NotEmpty(n.Belege);
        Assert.NotNull(n.Terminplan);
        Assert.NotNull(n.Diagramme);
        Assert.True(n.ExportierenCommand.CanExecute(null));
        Assert.Single(Directory.GetFiles(Basis, Normalplanung.BesterPlanName + ".*", SearchOption.AllDirectories));

        // Tachos und Saisonmatrix (Peter, 28.11.2026): jede Mannschaft eine Zeile; ein Schalter blendet seine Art aus.
        Assert.True(n.HatSaison);
        Assert.Equal(3, n.Ergebnistachos.Count);
        Assert.Equal(n.Saison!.Zeilen.Count, n.Saison.Zeilen.Select(z => z.Mannschaft).Distinct().Count());
        if (n.Saisongruppen.SelectMany(g => g.Arten).FirstOrDefault() is { } art)
        {
            // Klick auf eine Art (Peter, 28.11.2026): nur sie in der Matrix, darunter ihre Karte; noch ein Klick zeigt alle.
            n.SaisonartCommand.Execute(art);
            Assert.All(n.Saison.Arten, a => Assert.Equal(a.Kriterium == art.Kriterium, a.Sichtbar));
            Assert.All(n.Saison.Zeilen.SelectMany(z => z.Zellen).SelectMany(c => c.Marken), x => Assert.Equal(art.Kriterium, x.Kriterium));
            Assert.True(n.Saisongruppen.SelectMany(g => g.Arten).Single(a => a.Kriterium == art.Kriterium).Gewaehlt);
            Assert.True(n.Artkarte is null || n.Artkarte.Kriterium == art.Kriterium);
            n.SaisonartCommand.Execute(n.Saisongruppen.SelectMany(g => g.Arten).Single(a => a.Kriterium == art.Kriterium));
            Assert.All(n.Saison.Arten, a => Assert.True(a.Sichtbar));
            Assert.Null(n.Artkarte);
            n.VerbessernCommand.Execute(null);
            Assert.True(n.VerbessernOffen);
            n.SaisonstufeCommand.Execute(n.Saisongruppen.First(g => g.Stufe == art.Stufe));
            Assert.All(n.Saison.Arten, a => Assert.Equal(a.Stufe == art.Stufe, a.Sichtbar));
            n.SaisonstufeCommand.Execute(n.Saisongruppen.First(g => g.Stufe == art.Stufe));
            Assert.All(n.Saison.Arten, a => Assert.True(a.Sichtbar));

            // Verschieben (Peter, 29.11.2026): ▶ weniger wichtig, ◀ zurück – nur für diese Sitzung, die Staffel bleibt, wie sie war.
            string? stufenVorher = hf.Sitzung?.Staffel.Kriterienstufen;
            Saisonart schieben = n.Saisongruppen.SelectMany(g => g.Arten).First(a => a.KannRechts);
            n.RechtsCommand.Execute(schieben);
            Assert.Equal(schieben.Stufe + 1, n.Saisongruppen.SelectMany(g => g.Arten).Single(a => a.Kriterium == schieben.Kriterium).Stufe);
            Assert.True(n.HatVerschiebeMeldung);
            n.LinksCommand.Execute(n.Saisongruppen.SelectMany(g => g.Arten).Single(a => a.Kriterium == schieben.Kriterium));
            Assert.Equal(schieben.Stufe, n.Saisongruppen.SelectMany(g => g.Arten).Single(a => a.Kriterium == schieben.Kriterium).Stufe);
            Assert.Equal(stufenVorher, hf.Sitzung?.Staffel.Kriterienstufen);

            // Höchstens in der Bewertung (Peter, 30.11.2026): gilt beim nächsten Rechnen.
            Saisonart begrenzt = n.Saisongruppen.SelectMany(g => g.Arten).First();
            n.SaisonartCommand.Execute(begrenzt);
            n.GrenzeEingabe = "2";
            n.GrenzeCommand.Execute(null);
            Assert.Contains("nächsten Rechnen", n.GrenzeMeldung, StringComparison.Ordinal);
            Assert.EndsWith("max 2", n.Saisongruppen.SelectMany(g => g.Arten).Single(a => a.Kriterium == begrenzt.Kriterium).Zahl, StringComparison.Ordinal);
            n.GrenzeEingabe = string.Empty;
            n.GrenzeCommand.Execute(null);
            Assert.Empty(n.Grenzen);
            n.ArtSchliessenCommand.Execute(null);

            // Verringern in der Bewertung: vom Plan aus weiterrechnen, danach wieder die Bewertung.
            if (n.Saisongruppen.SelectMany(g => g.Arten).FirstOrDefault(a => a.Anzahl > 0) is { } mehr)
            {
                n.SaisonartCommand.Execute(mehr);
                n.VerringernCommand.Execute(null);
                Assert.Equal(Normalseite.Planung, n.Seite);
                Assert.True(n.HatVerringernMeldung);
                await WartenAsync(() => n.Seite == Normalseite.Ergebnis, 120);
                Assert.Equal(Normalseite.Ergebnis, n.Seite);
                Assert.True(n.HatSaison);
            }
        }

        // Der Stern rechnet im Hintergrund; jeder Punkt verbessert sein Kriterium und schützt Muss (Peter, 25.11.2026).
        Assert.NotNull(n.Sternbild);
        Assert.NotEmpty(n.SternStatus);
        await WartenAsync(() => n.Sternbild?.Achsen.Any(a => a.Punkte.Count > 0) == true || !n.SternRechnet, 40);
        if (n.Sternbild?.Achsen.SelectMany(a => a.Punkte).FirstOrDefault() is { } punkt)
        {
            Sternachsenbild achse = n.Sternbild.Achsen.First(a => a.Kriterium == punkt.Kriterium);
            Assert.True(punkt.Wert < achse.Plan);
            n.SternWaehlenCommand.Execute(punkt);
            Assert.True(n.HatSternwahl);
            Assert.Same(punkt, n.Sternbild.Gewaehlt);
            Assert.Contains(n.Sternzeilen, z => z.IstAchse && z.Besser);
            Assert.All(n.Sternzeilen.Where(z => z.Gewicht == Stufe.A), z => Assert.Equal("geschützt", z.Unterschied));
            Assert.NotEmpty(n.SternBegruendung);

            // Nehmen: Der Plan wird gespeichert, der Stern rechnet von ihm aus neu.
            await n.SternNehmenCommand.ExecuteAsync(null);
            Assert.False(n.HatSternwahl);
            Assert.NotEmpty(n.SternMeldung);
            Assert.Equal(punkt.Wert, n.Sternbild.Achsen.FirstOrDefault(a => a.Kriterium == punkt.Kriterium)?.Plan ?? 0);

            // Ihre Änderungen (Peter, 27.11.2026): der beste gefundene Plan und der übernommene; zurück geht jederzeit.
            Assert.True(n.HatAenderungen);
            Assert.Equal(2, n.Aenderungen.Count);
            Assert.True(n.Aenderungen[1].Aktuell);
            Assert.True(n.Aenderungen[0].KannZurueck);
            await n.StandZurueckCommand.ExecuteAsync(n.Aenderungen[0]);
            Assert.Equal(2, n.Aenderungen.Count);
            Assert.True(n.Aenderungen[0].Aktuell);
            Assert.Equal(achse.Plan, n.Sternbild.Achsen.First(a => a.Kriterium == punkt.Kriterium).Plan);
        }

        // Neu planen: wieder rechnen.
        await n.PlanErstellenCommand.ExecuteAsync(null);
        Assert.True(n.Laeuft);
        Assert.Equal(Normalseite.Planung, n.Seite);
    }

    /// <summary>Der Fortschritt ist zu sehen; ist ein Plan gut genug, endet die Suche auf Wunsch sofort und der beste Plan wird bewertet.</summary>
    /// <returns>Ein <see cref="Task"/>.</returns>
    [HighsFact]
    public async Task Gut_genug_beendet_die_Suche_frueh()
    {
        o.Sammeln = true;
        using HauptfensterViewModel hf = Neu();
        NormalmodusViewModel n = hf.Normal;
        n.Zeiten = Kurz;
        n.MitPlanwahl = false; // die alte Seite „Rechnen“ (bis zum Rückbau)
        await n.OeffnenCommand.ExecuteAsync(null);
        await hf.Einrichtung!.AbschliessenCommand.ExecuteAsync(null);
        await WartenAsync(() => n.Laeuft, 10);
        Assert.Equal(Normalseite.Planung, n.Seite);
        Assert.False(n.JetztBeendenCommand!.CanExecute(null));

        // Fortschritt: HiGHS-Zeilen, Balken, und sobald es einen Plan gibt, wie gut er ist.
        // (HiGHS meldet sich auf seinem Faden an; unter Last kann der erste Plan schon vorher da sein.)
        await WartenAsync(() => n.HatBesten && n.Highszeilen.Count > 0, 90);
        Assert.NotEmpty(n.Highszeilen);
        Assert.NotEmpty(n.FortschrittText);
        Assert.InRange(n.Fortschritt, 0, 100);
        Assert.StartsWith("Letzte Verbesserung vor", n.BesterText, StringComparison.Ordinal);
        Assert.NotEmpty(n.Empfehlung);
        Assert.NotEmpty(n.Urteil);
        Assert.Equal(3, n.Tachos.Count);
        Assert.All(n.Tachos, t => Assert.InRange(t.Prozent, 0, 100));
        Assert.True(n.Fahrplan.Count >= 3);
        Assert.True(n.OhneProbleme || n.BestePunkte.Count > 0);
        Assert.All(n.BestePunkte, p => Assert.Contains(" × ", p.Text, StringComparison.Ordinal));
        Assert.True(n.JetztBeendenCommand.CanExecute(null));

        // Länger rechnen (Peter, 30.11.2026): auf Wunsch, so oft man will.
        Assert.True(n.LaengerCommand.CanExecute(null));
        n.LaengerCommand.Execute(null);
        Assert.Contains("Auf Ihren Wunsch 5:00 min länger", n.LaengerText, StringComparison.Ordinal);

        // Jetzt beenden: keine Suche mehr, gleich die Bewertung des besten Plans.
        await n.JetztBeendenCommand.ExecuteAsync(null);
        Assert.False(n.Rechnet);
        Assert.False(n.Laeuft);
        Assert.Equal(Normalseite.Ergebnis, n.Seite);
        Assert.NotEmpty(n.FazitTitel);
        Assert.False(n.JetztBeendenCommand.CanExecute(null));

        // Der normale Modus liest nur den Import; im Expertenmodus wird die Staffel mit ihren Änderungen neu geöffnet.
        Assert.True(hf.Sitzung!.NurImSpeicher);
        hf.ExperteCommand.Execute(null);
        await WartenAsync(() => hf.Sitzung is { NurImSpeicher: false }, 10);
        Assert.False(hf.Sitzung.NurImSpeicher);
    }

    /// <summary>Jedes Kriterium hat eine Erklärung; die Diagramme passen zu den Kriterien.</summary>
    [Fact]
    public void Jedes_Kriterium_ist_erklaert()
    {
        foreach (Kostenkriterium k in Enum.GetValues<Kostenkriterium>())
        {
            Assert.False(string.IsNullOrWhiteSpace(Kriteriumserklaerung.Text(k)));
            Assert.StartsWith("3 × ", Kriteriumserklaerung.Problem(k, 3), StringComparison.Ordinal);
            Assert.Equal(Kriteriumserklaerung.Diagramm(k) is null, Kriteriumserklaerung.Lesehilfe(k).Length == 0);
        }

        Assert.Equal(Rendering.Diagrammteil.WechselHeimAuswaerts, Kriteriumserklaerung.Diagramm(Kostenkriterium.WechselHeimAuswaerts));
        Assert.Null(Kriteriumserklaerung.Diagramm(Kostenkriterium.Sperrtermine));
    }

    /// <summary>
    /// Alles auf einer Seite (Peter, 01.01.2027): Öffnen rechnet einen Plan, die Seite zeigt ihn mit Verlauf, Mannschaften, Terminplan
    /// und Diagrammen; ein gewähltes Ziel blendet die übrigen aus.
    /// </summary>
    /// <returns>Erledigt.</returns>
    [HighsFact]
    [Trait("Kategorie", "Lang")]
    public async Task Ein_Plan_mit_allen_Ansichten()
    {
        o.Sammeln = true;
        using HauptfensterViewModel hf = Neu();
        NormalmodusViewModel n = hf.Normal;
        n.Wahlzeiten = new Schwerpunktzeiten(
            TimeSpan.FromSeconds(40),
            TimeSpan.FromSeconds(4),
            TimeSpan.FromSeconds(4));
        await n.OeffnenCommand.ExecuteAsync(null);
        await hf.Einrichtung!.AbschliessenCommand.ExecuteAsync(null);
        await WartenAsync(() => n.Laeuft, 10);
        Assert.Equal(Normalseite.Wahl, n.Seite);
        Assert.True(n.Laeuft);
        Assert.Equal(Planansicht.Verlauf, n.Ansicht);

        await WartenAsync(() => n.Planstand is { HatPlan: true }, 60);
        Assert.True(n.Planstand!.HatPlan);
        Assert.Equal([Zielliste.Pflicht, Zielliste.Wuensche, Zielliste.Guete, Zielliste.Feinschliff], n.Ziele.Select(g => g.Name));
        Assert.NotEmpty(n.WahlStatus);

        // Nach der Rechenzeit fragt das Programm (oder alle sind schon fertig).
        await WartenAsync(() => !n.Laeuft || n.HatWahlFrage, 90);
        if (n.HatWahlFrage)
        {
            Assert.Contains("Weiterrechnen", n.WahlFrage, StringComparison.Ordinal);
            n.JetztWaehlenCommand.Execute(null);
        }

        Assert.False(n.Laeuft);

        // Ein Klick auf ein Ziel zeigt, wen es trifft (Peter, 26.12.2026), hier mit seinem Diagramm; die Kästchen der Mannschaften ergeben die Zahl.
        Zielzeile ziel = n.Ziele.SelectMany(g => g.Offene).First(z => z.IstWaehlbar && Kriteriumserklaerung.Diagramm(z.Kriterien[0]) is not null);
        Assert.Equal(ziel.Wert, ziel.Zellen.Sum(z => z.Anzahl));
        Assert.Equal(n.Mannschaftskoepfe.Count, ziel.Zellen.Count);
        Assert.All(n.Mannschaftskoepfe, k => Assert.InRange(k.Anteile.Sum(), 0, 1.0001));

        // Der Plan sinkt nur, die bewiesene Grenze steigt nur, und sie liegt nie über ihm.
        Kurvenbild kurve = n.Kurve!;
        Assert.All(kurve.Staende.Zip(kurve.Staende.Skip(1)), p => Assert.True(p.Second.Plan <= p.First.Plan && p.Second.Grenze >= p.First.Grenze - 1e-6));
        Assert.All(kurve.Staende, s => Assert.True(s.Grenze <= s.Plan + 1e-6));

        // Kurve und Liste nennen dieselben Strafpunkte.
        Assert.EndsWith(": " + n.Laufvergleich!.Zeilen[0].Punkte, kurve.Plantext, StringComparison.Ordinal);
        Assert.EndsWith(": " + n.Laufvergleich.Grenzpunkte, kurve.Grenztext, StringComparison.Ordinal);

        // Den Feinschliff zeigt die Liste auf Wunsch.
        Assert.Equal("Feinschliff zeigen", n.Feinschlifftext);
        n.FeinschliffCommand.Execute(null);
        Assert.Equal("Feinschliff ausblenden", n.Feinschlifftext);

        // Ein Klick auf ein Ziel: nur noch dieses; von der Kurve, die immer alle zeigt, geht es zu den Mannschaften.
        n.ZielWaehlenCommand.Execute(ziel);
        Assert.Equal((Planansicht.Mannschaften, true, ziel.Name), (n.Ansicht, n.HatZielwahl, n.Zielwahlname));
        Assert.All(n.Zielzeilen, z => Assert.Equal(z.Name != ziel.Name, z.Blass));
        Assert.Equal(ziel.Kriterien, n.Laufvergleich.Spalten.Single(s => s.Gewaehlt).Kriterien);
        n.AnsichtCommand.Execute(nameof(Planansicht.Diagramme));
        Assert.Equal((true, false), (n.ZeigtZielbild, n.ZeigtAlleDiagramme));
        Assert.StartsWith(ziel.Name + ": ", n.DiagrammTitel, StringComparison.Ordinal);
        Assert.True(n.Planbild!.HatDiagramm);
        Assert.Single(n.Planbild.Teile);
        n.ZielWaehlenCommand.Execute(ziel); // noch einmal: wieder alle
        Assert.Equal((false, false, true), (n.HatZielwahl, n.HatPlanbild, n.ZeigtAlleDiagramme));
        Assert.NotNull(n.Diagramme!.Daten);
        n.AnsichtCommand.Execute(nameof(Planansicht.Nachoptimieren));
        Assert.Equal((true, true, false), (n.ZeigtZieltabelle, n.ZeigtWunschspalte, n.ZeigtMannschaften));
        n.AnsichtCommand.Execute(nameof(Planansicht.Terminplan));
        Assert.NotEmpty(n.Terminplan!.Wochen);

        // Der Plan steht allein in der Liste, mit Namen, und lässt sich exportieren.
        Assert.True(n.Planstand.HatUrteil);
        Assert.Equal(3, n.Planstand.Urteil!.Gruende.Count);
        Assert.NotEmpty(n.Plansatz);
        Laufvergleichszeile zeile = Assert.Single(n.Laufvergleich.Zeilen);
        Assert.StartsWith("Lauf von heute", zeile.Name, StringComparison.Ordinal);
        Assert.Equal((true, false), (zeile.Gezeigt, zeile.Rechnet));
        Assert.Equal(Zielliste.Pflicht, n.Laufvergleich.Spalten[0].Name);
        Assert.True(n.ExportierenCommand.CanExecute(null));

        // Der beste Plan des Laufs ist aufgehoben.
        string aufgehoben = Assert.Single(hf.Sitzung!.Laufplaene()).Pfad;
        Assert.True(n.HatFruehere);

        // Auch was er bewiesen hat: Nach dem nächsten Öffnen steht es schon vor der ersten Rechnung da (Peter, 01.01.2027).
        Assert.True(File.Exists(Path.Combine(hf.Sitzung.Staffelordner, Grenzablage.Dateiname)));
        using HauptfensterViewModel spaeter = Neu();
        NormalmodusViewModel m = spaeter.Normal;
        m.Wahlzeiten = n.Wahlzeiten;
        await m.OeffnenCommand.ExecuteAsync(null);
        await spaeter.Einrichtung!.FruehereCommand.ExecuteAsync(null);
        await WartenAsync(() => m.Laufvergleich is { HatGrenzen: true }, 30);
        Assert.Equal((true, false), (m.Laufvergleich!.HatGrenzen, m.Laeuft));
        Assert.All(m.Laufvergleich.Spalten.Zip(m.Laufvergleich.Grenzen, m.Laufvergleich.Zeilen[0].Zellen), p => Assert.True(p.Second.Wert is not { } g || g <= Zahl(p.Third), p.First.Name));

        // Weiterrechnen beginnt bei diesem Plan; schlechter wird er nicht.
        int zahl = Zahl(m.Laufvergleich.Zeilen[0].Zellen[0]);
        m.VonHierWeiterCommand.Execute(null);
        Assert.Equal((true, false, Planansicht.Verlauf), (m.Laeuft, m.VonHierWeiterCommand.CanExecute(null), m.Ansicht));
        await WartenAsync(() => m.Planstand is { HatPlan: true } && m.HatVerlauf, 20);
        m.JetztWaehlenCommand.Execute(null);
        await WartenAsync(() => !m.Laeuft, 20);
        Assert.Contains(spaeter.Sitzung!.Laufplaene(), l => l.Pfad == aufgehoben);
        Assert.InRange(Zahl(m.Laufvergleich.Zeilen[0].Zellen[0]), 0, zahl);

        static int Zahl(Laufvergleichszelle z) => int.Parse(z.Zahl, System.Globalization.NumberStyles.Integer | System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.GetCultureInfo("de-DE"));
    }

    /// <summary>Die Pläne früherer Läufe lassen sich ohne neue Rechnung vergleichen, zeigen, exportieren, umbenennen und löschen (Peter, 01.01.2027).</summary>
    /// <returns>Erledigt.</returns>
    [Fact]
    public async Task Plaene_frueherer_Laeufe_vergleichen_exportieren_und_loeschen()
    {
        o.Sammeln = true;
        using HauptfensterViewModel hf = Neu();
        NormalmodusViewModel n = hf.Normal;
        await n.OeffnenCommand.ExecuteAsync(null);
        Assert.False(n.HatFruehere);
        Plansitzung s = hf.Sitzung!;
        IReadOnlyList<Spiel>[] plaene = [.. new[] { 1, 2 }.Select(i => Zufallsplan.Bilden(s.Staffel, s.Optionen, i))];
        s.LaufplanSpeichern(string.Empty, TimeSpan.FromSeconds(310), wieMeinl: false, plaene[0]);
        s.LaufplanSpeichern("Mein Plan", TimeSpan.FromSeconds(20), wieMeinl: false, plaene[1]);

        n.FruehereZeigenCommand.Execute(null);
        Assert.Equal("Frühere Pläne ansehen (2)", n.Fruehertext);
        Assert.Equal((Normalseite.Wahl, true, false, Planansicht.Mannschaften), (n.Seite, n.HatPlaene, n.HatVerlauf, n.Ansicht));
        Laufvergleich liste = n.Laufvergleich!;
        Assert.Equal(2, liste.Zeilen.Count);
        Assert.All(liste.Zeilen, z => Assert.Equal(liste.Spalten.Count, z.Zellen.Count));

        // Beim nächsten Öffnen führt auch die Einrichtung dorthin, ohne zu rechnen.
        using (HauptfensterViewModel spaeter = Neu())
        {
            await spaeter.Normal.OeffnenCommand.ExecuteAsync(null);
            Assert.Equal("Frühere Pläne ansehen (2)", spaeter.Einrichtung!.Fruehertext);
            await spaeter.Einrichtung.FruehereCommand.ExecuteAsync(null);
            Assert.Equal((Normalseite.Wahl, true, false), (spaeter.Normal.Seite, spaeter.Normal.HatPlaene, spaeter.Normal.Laeuft));
        }

        // Gezeigt werden Ziele und Urteil des angeklickten Plans; an ihm werden die anderen gemessen.
        Laufvergleichszeile meiner = liste.Zeilen.Single(z => z.Name == "Mein Plan");
        n.PlanZeigenCommand.Execute(meiner);
        meiner = n.Laufvergleich!.Zeilen.Single(z => z.Name == "Mein Plan");
        Assert.True(meiner.Gezeigt);
        Assert.All(meiner.Zellen, z => Assert.Equal(0, z.Mehr));
        Assert.Contains(n.Laufvergleich.Zeilen.Single(z => !z.Gezeigt).Zellen, z => z.Mehr != 0);
        Assert.Equal("Mein Plan", n.Planstand!.Fazit.Optimierung);
        double[] anzahl = Stufeneinteilung.Anzahlen(s.Bewerten(plaene[1])).Anzahl;
        Assert.All(n.Ziele.SelectMany(g => g.Offene).Where(z => z.Kriterien.Count > 0), z => Assert.Equal(anzahl[(int)z.Kriterien[0]], z.Wert));

        // Exportiert wird genau der gezeigte Plan.
        o.Antwort = true;
        o.DateiZumSpeichern = Path.Combine(Basis, "plan.csv");
        await n.ExportierenCommand.ExecuteAsync(null);
        string[] csv = await File.ReadAllLinesAsync(o.DateiZumSpeichern);
        Assert.Equal(plaene[1].Count, csv.Count(z => z.Length > 0) - 1);
        Spiel erstes = plaene[1].First(p => p.Zeitpunkt is not null);
        Assert.Contains(csv, z => z.Contains(erstes.Heim, StringComparison.Ordinal) && z.Contains(erstes.Gast, StringComparison.Ordinal) && z.Contains(erstes.Zeitpunkt!.Value.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
        Assert.Equal(2, s.Laufplaene().Count); // er stand schon in der Liste

        // Umbenennen: Der Name bleibt auch nach dem nächsten Öffnen; leer heißt er wieder nach seinem Zeitpunkt.
        o.Texteingabe = "Weniger Serien";
        await n.UmbenennenCommand.ExecuteAsync(null);
        Assert.Equal("Weniger Serien", n.Laufvergleich.Zeilen.Single(z => z.Gezeigt).Name);
        Assert.Contains(s.Laufplaene(), l => l.Name == "Weniger Serien");

        o.Antwort = false;
        await n.PlanLoeschenCommand.ExecuteAsync(null);
        Assert.Equal(2, s.Laufplaene().Count);
        o.Antwort = true;
        await n.PlanLoeschenCommand.ExecuteAsync(null);
        Assert.Single(s.Laufplaene());
        Assert.True(Assert.Single(n.Laufvergleich.Zeilen).Gezeigt);
        await n.PlanLoeschenCommand.ExecuteAsync(null);
        Assert.Equal((Normalseite.Start, false), (n.Seite, n.HatFruehere));
    }

    /// <summary>
    /// Nachoptimieren (Peter, 01.01.2027): Von einem Plan der Liste aus weniger von einem Ziel; der Ausgangspunkt bleibt, der neue Plan steht
    /// darüber, und der Satz nennt den Preis.
    /// </summary>
    /// <returns>Erledigt.</returns>
    [HighsFact]
    [Trait("Kategorie", "Lang")]
    public async Task Nachoptimieren_mit_Weniger_und_Halten()
    {
        o.Sammeln = true;
        using HauptfensterViewModel hf = Neu();
        NormalmodusViewModel n = hf.Normal;
        await n.OeffnenCommand.ExecuteAsync(null);
        Plansitzung s = hf.Sitzung!;
        IReadOnlyList<Spiel> plan = [];
        using (var suche = new AndiGenerator.Engine.Kern.Abkuehlsuche(s.Staffel, s.Optionen, hf.Einteilung, [], 2, p => plan = p))
        {
            await WartenAsync(() => suche.Bewegung().Versuche.Count >= 2, 300);
        }

        s.LaufplanSpeichern("Ausgang", TimeSpan.FromSeconds(60), wieMeinl: false, plan);
        n.FruehereZeigenCommand.Execute(null);
        Assert.Equal((true, false), (n.KannNachoptimieren, n.ZeigtWunschspalte));
        n.AnsichtCommand.Execute(nameof(Planansicht.Nachoptimieren));
        Assert.Equal((true, false), (n.ZeigtWunschspalte, n.Laeuft));
        Assert.Contains("„Ausgang“", n.Nachsatz, StringComparison.Ordinal);
        Assert.All(n.Zielzeilen, z => Assert.Equal(z.Kriterien.Count == 1 && hf.Einteilung.StufeVon(z.Kriterien[0]) != Stufe.A, z.MitWunsch));

        // Halten allein rechnet noch nicht.
        Zielzeile Zeile(Kostenkriterium k) => n.Zielzeilen.Single(z => z.Kriterien.Contains(k));
        Zielzeile pausen = Zeile(Kostenkriterium.Spielverteilung);
        Zielzeile andere = n.Zielzeilen.First(z => z.MitWunsch && z != pausen);
        n.HaltenCommand.Execute(andere);
        Assert.Equal((false, andere.Wert), (n.Laeuft, Assert.Single(n.Nachwuensche).Hoechstens));
        Assert.True(Zeile(andere.Kriterien[0]).Gewuenscht);

        // Weniger davon sucht sofort; der neue Plan steht oben, der alte darunter.
        n.WenigerCommand.Execute(Zeile(Kostenkriterium.Spielverteilung));
        int hoechstens = n.Nachwuensche.Single(w => w.Kriterium == Kostenkriterium.Spielverteilung).Hoechstens;
        Assert.True(hoechstens < pausen.Wert);
        Assert.True(n.Laeuft);
        Assert.Equal(["Ausgang", "Lange Pausen max. " + hoechstens], n.Laufvergleich!.Zeilen.Select(z => z.Name).Order());
        Laufvergleichszeile neuer = n.Laufvergleich.Zeilen.Single(z => z.Rechnet);
        Assert.Equal((true, "Lange Pausen max. " + hoechstens), (neuer.Gezeigt, neuer.Name));

        // Woanders nachsehen und zurück: Die Wünsche stehen noch da (Peter, 01.01.2027: „Da muss man immer hinkommen können“).
        n.AnsichtCommand.Execute(nameof(Planansicht.Terminplan));
        Assert.False(n.ZeigtWunschspalte);
        n.PlanZeigenCommand.Execute(n.Laufvergleich.Zeilen.Single(z => !z.Rechnet));
        n.AnsichtCommand.Execute(nameof(Planansicht.Nachoptimieren));
        Assert.Equal((true, 2), (n.ZeigtWunschspalte, n.Nachwuensche.Count));
        n.PlanZeigenCommand.Execute(n.Laufvergleich.Zeilen.Single(z => z.Rechnet));
        Assert.Equal(Planansicht.Nachoptimieren, n.Ansicht);
        await WartenAsync(() => n.Nachsatz.StartsWith("Gegenüber „Ausgang“: ", StringComparison.Ordinal), 300);
        Assert.Contains($"Lange Pausen {pausen.Wert} → ", n.Nachsatz, StringComparison.Ordinal);

        // Beenden: Der Plan ist aufgehoben, der Ausgangspunkt auch.
        n.JetztWaehlenCommand.Execute(null);
        Assert.Equal((false, true), (n.Laeuft, n.HatNachwuensche));
        Assert.Equal(["Ausgang", string.Empty], s.Laufplaene().Select(l => l.Name).OrderDescending());
        Assert.StartsWith("Lange Pausen max. ", s.Laufplaene().Single(l => l.Name.Length == 0).Wunsch, StringComparison.Ordinal);
        Assert.InRange(n.Zielzeilen.SingleOrDefault(z => z.Kriterien.Contains(andere.Kriterien[0]))?.Wert ?? 0, 0, andere.Wert);

        // Jeden Wunsch kann man streichen; danach ist der gezeigte Plan der Ausgangspunkt.
        n.WunschWegCommand.Execute(n.Nachwuensche.Single(w => w.Kriterium == Kostenkriterium.Spielverteilung));
        Assert.Equal((false, 1), (n.Laeuft, n.Nachwuensche.Count));
        n.WuenscheLoeschenCommand.Execute(null);
        Assert.Equal((0, true), (n.Nachwuensche.Count, n.ZeigtWunschspalte));
        Assert.StartsWith("Ausgangspunkt ist „" + n.Laufvergleich.Zeilen.Single(z => z.Gezeigt).Name + "“", n.Nachsatz, StringComparison.Ordinal);
        Assert.Equal(2, n.Laufvergleich.Zeilen.Count);

        // Auch während einer Rechnung: Der erste Wunsch beendet sie, ihr bester Plan bleibt und ist der Ausgangspunkt.
        n.VonHierWeiterCommand.Execute(null);
        n.AnsichtCommand.Execute(nameof(Planansicht.Nachoptimieren));
        await WartenAsync(() => n.ZeigtWunschspalte && n.Laufvergleich is { Zeilen.Count: 3 } && Pausen() is { WenigerGeht: true }, 60);
        Assert.True(n.Laeuft);
        Assert.Contains("Die laufende Rechnung endet dann", n.Nachsatz, StringComparison.Ordinal);
        n.WenigerCommand.Execute(Pausen());
        Assert.Equal((true, 1), (n.Laeuft, n.Nachwuensche.Count));
        int aufgehoben = s.Laufplaene().Count;
        Assert.InRange(aufgehoben, 2, 3); // fand sie nichts Besseres, ist es der Plan, von dem sie ausging
        Assert.Equal(aufgehoben + 1, n.Laufvergleich.Zeilen.Count);
        n.WuenscheLoeschenCommand.Execute(null);
        Assert.Equal((false, true), (n.Laeuft, n.KannNachoptimieren));

        Zielzeile? Pausen() => n.Zielzeilen.SingleOrDefault(z => z.Kriterien.Contains(Kostenkriterium.Spielverteilung));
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
