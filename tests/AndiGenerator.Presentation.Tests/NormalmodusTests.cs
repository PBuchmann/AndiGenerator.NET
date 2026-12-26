// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Turniere;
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
    /// Pläne zur Wahl (Peter, 16.12.2026): Öffnen rechnet die Schwerpunkte, die Seite zeigt sie als Kacheln; eine wählen zeigt das
    /// Ergebnis, „Andere Pläne“ führt zurück.
    /// </summary>
    /// <returns>Erledigt.</returns>
    [HighsFact]
    [Trait("Kategorie", "Lang")]
    public async Task Plaene_zur_Wahl_als_Kacheln_waehlen_und_zurueck()
    {
        o.Sammeln = true;
        using HauptfensterViewModel hf = Neu();
        NormalmodusViewModel n = hf.Normal;
        n.Wahlzeiten = new Schwerpunktzeiten(
            TimeSpan.FromSeconds(40),
            TimeSpan.FromSeconds(4),
            TimeSpan.FromSeconds(4),
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(3),
            TimeSpan.FromSeconds(8));
        await n.OeffnenCommand.ExecuteAsync(null);
        await hf.Einrichtung!.AbschliessenCommand.ExecuteAsync(null);
        await WartenAsync(() => n.Laeuft, 10);
        Assert.Equal(Normalseite.Wahl, n.Seite);
        Assert.True(n.Laeuft);

        await WartenAsync(() => n.Kacheln.Any(k => k.HatPlan), 60);
        Assert.Contains(n.Kacheln, k => k.HatPlan);
        Assert.Contains(n.Vergleich, z => z.Name == "Mindestabstand" && z.Werte.Count == n.Kacheln.Count);
        Assert.NotEmpty(n.WahlStatus);

        // Nach der Rechenzeit fragt das Programm (oder alle sind schon fertig).
        await WartenAsync(() => !n.Laeuft || n.HatWahlFrage, 90);
        if (n.HatWahlFrage)
        {
            Assert.Contains("Weiterrechnen", n.WahlFrage, StringComparison.Ordinal);
            n.JetztWaehlenCommand.Execute(null);
        }

        Assert.False(n.Laeuft);

        // Ein Klick auf einen Wert zeigt das Diagramm des Kriteriums für alle Pläne, der angeklickte hervorgehoben.
        Planvergleichszeile drei = n.Vergleich.First(z => z.Name == "Mindestabstand");
        Assert.True(drei.HatDiagramm);
        Planvergleichswert wert = drei.Werte.First(w => w.HatDiagramm);
        n.DiagrammCommand.Execute(wert);
        Assert.True(n.HatVergleichsdiagramme);
        Assert.Equal(n.Kacheln.Count(k => k.HatPlan), n.Vergleichsdiagramme.Count);
        Assert.Single(n.Vergleichsdiagramme, d => d.Hervorgehoben);
        Assert.Contains("Mindestabstand", n.DiagrammTitel, StringComparison.Ordinal);
        Assert.All(n.Vergleichsdiagramme, d => Assert.True(d.HatDiagramm));

        // Jede Zahl ist anklickbar (Peter, 26.12.2026): Die Summe zeigt, wen es trifft, der angeklickte Plan steht vorn.
        Assert.All(n.Vergleich, z => Assert.True(z.HatDiagramm));
        n.DiagrammCommand.Execute(n.Vergleich.First(z => z.Name == "Wünsche der Vereine offen").Werte[^1]);
        Assert.StartsWith("Wünsche der Vereine", n.DiagrammTitel, StringComparison.Ordinal);
        Assert.True(n.Vergleichsdiagramme[0].Hervorgehoben);
        Assert.All(n.Vergleichsdiagramme, d => Assert.False(d.HatDiagramm));
        n.DiagrammSchliessenCommand.Execute(null);
        Assert.False(n.HatVergleichsdiagramme);

        Plankachel kachel = n.Kacheln.First(k => k.HatPlan);
        Assert.True(kachel.HatUrteil);
        Assert.Equal(3, kachel.Urteil!.Gruende.Count);
        Assert.NotEmpty(kachel.Urteil.Besser);
        Assert.NotEmpty(kachel.Fazit.Optimierung);
        Assert.True(kachel.Fazit.HatEmpfehlung);
        Assert.Contains(kachel.Beschreibung, kachel.Einzelheiten, StringComparison.Ordinal);
        Assert.True(n.NehmenCommand.CanExecute(kachel));

        await n.NehmenCommand.ExecuteAsync(kachel);
        Assert.Equal(Normalseite.Ergebnis, n.Seite);
        Assert.NotEmpty(n.FazitTitel);
        Assert.True(n.HatAuswahl);

        n.AuswahlCommand.Execute(null);
        Assert.Equal(Normalseite.Wahl, n.Seite);
        Assert.NotEmpty(n.Kacheln);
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
