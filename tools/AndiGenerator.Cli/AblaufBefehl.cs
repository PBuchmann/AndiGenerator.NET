// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Text;
using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Cli;

/// <summary>
/// <c>andigen ablauf</c> (Peter, 15.12.2026): vergleicht, wie der normale Modus 3-Tage-Abstand und 2 Spiele pro Woche am besten
/// behandelt – ohne Eingriff, mit Grenzversuch in verschiedenen Schrittweiten und Toleranzen, mit Hochstufen oder von Anfang an
/// als Pflicht. Je Staffel, Wiederholung und Variante ein Lauf wie im normalen Modus (Variantensuche mit Ausgleich und HiGHS),
/// ohne Oberfläche; die Wiederholungen laufen abwechselnd, damit sich Last und Wärme des Rechners verteilen.
/// </summary>
internal static class AblaufBefehl
{
    public const string Hilfe = """
        Aufruf: andigen ablauf <click-TT-Dateien …> [Optionen]
          --minuten N         Rechenzeit je Lauf (Standard 5, wie der normale Modus)
          --wiederholungen N  Läufe je Staffel und Variante (Standard 2)
          --varianten V,V,…   nur diese Varianten (Standard: alle, die zur Klasse passen)
          --ziel ORDNER       Ausgabe (Standard: Unterordner „ablauf“ neben der ersten Datei)
          --gespeichert ja    die in der Datei gespeicherte Einteilung nehmen (Standard: die Voreinstellung)
          --ausgabe DATEI     Bildschirmausgabe zusätzlich in diese Datei schreiben
        Statt Dateien geht auch ein Ordner (alle .xml darin).
        Varianten schwerer Klassen (Wechselregel im Fenster): standard, serieB, wechselB.
        Varianten einfacher Klassen (strenge Wechselregel): standard, wechselB.
        Auf Wunsch außerdem: ohne, hoch, danach, sofortA, viertel, haelfte, frueh, viertel20.
          standard   wie im Programm: Einteilung voreingestellt, Hochstufen von 3-Tage-Abstand und 2 Spiele pro Woche
          serieB     wie standard, aber lange Heim-/Auswärtsserien als Wunsch (B), der übrige Wechsel in C
          wechselB   wie standard, aber Heim-/Auswärtswechsel und lange Serien als Wunsch (B)
          ohne       wie bisher: keine Grenzen, kein Hochstufen
          viertel    Grenzversuch wie im Programm: je Schritt ein Viertel weniger, Wünsche höchstens 10 % mehr
          danach     erst die volle Rechenzeit ohne Eingriff, dann 2 Minuten Grenzversuch (ein Viertel, 10 %) mit dem Plan
                     danach als Bezug; wird er schlechter, gilt der Plan nach der Rechenzeit (Spalten „…5“: Stand davor)
          frueh      wie viertel, aber sofort nach HiGHS, ohne 30 s Ruhe abzuwarten
          haelfte    Grenzversuch mit je der Hälfte weniger
          viertel20  Grenzversuch mit einem Viertel, Wünsche höchstens 20 % mehr
          hoch       wie im Programm: beide in A, wenn HiGHS „Pflicht + beide“ Pflicht hält und Wünsche höchstens 10 % mehr
          sofortA    3-Tage-Abstand und 2 Spiele pro Woche von Anfang an in A
        Eine .modifications-Datei neben der XML-Datei wird berücksichtigt; es gilt die voreingestellte Einteilung (Sperrtermine
        mit wenigen in A, 3-Tage-Abstand und 2 Spiele pro Woche in C), geplant wird ohne bestehenden Plan. Ergebnis im Zielordner: ergebnis.csv (je Lauf eine
        Zeile), zusammenfassung.txt (je Staffel und Variante Mittel, bester und schlechtester Lauf) und je Lauf der Plan als CSV.
        """;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private static readonly string[] Schwer = ["standard", "serieB", "wechselB"];

    /// <summary>So lange rechnet „danach“ nach der eigentlichen Rechenzeit weiter.</summary>
    private static readonly TimeSpan Nachlauf = TimeSpan.FromMinutes(2);

    private static readonly string[] Einfach = ["standard", "wechselB"];

    /// <summary>Führt den Vergleich aus.</summary>
    /// <param name="args">Die Argumente nach dem Befehl.</param>
    /// <returns>0, wenn alle Läufe gerechnet wurden.</returns>
    public static int Ausfuehren(IReadOnlyList<string> args)
    {
        if (args.Count == 0 || args.Contains("--hilfe"))
        {
            Console.WriteLine(Hilfe);
            return args.Count == 0 ? 2 : 0;
        }

        var dateien = new List<string>();
        var werte = new Dictionary<string, string>(StringComparer.Ordinal);
        int i = 0;
        while (i < args.Count)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Count)
            {
                werte[args[i]] = args[i + 1];
                i += 2;
            }
            else
            {
                dateien.Add(args[i]);
                i++;
            }
        }

        dateien = [.. dateien.SelectMany(d => Directory.Exists(d) ? Directory.GetFiles(d, "*.xml").Order(StringComparer.Ordinal) : (IEnumerable<string>)[d])];
        if (dateien.Count == 0)
        {
            Console.WriteLine("Keine click-TT-Dateien gefunden.");
            return 2;
        }

        TextWriter konsole = Console.Out;
        using StreamWriter? ausgabe = werte.TryGetValue("--ausgabe", out string? log) ? new StreamWriter(log, append: false) { AutoFlush = true } : null;
        if (ausgabe is not null)
        {
            Console.SetOut(new DoppelSchreiber(konsole, ausgabe));
        }

        try
        {
            using var wach = Energiesparen.Verhindern();
            return Vergleichen(dateien, werte);
        }
        finally
        {
            Console.SetOut(konsole);
        }
    }

    private static int Vergleichen(List<string> dateien, Dictionary<string, string> werte)
    {
        int minuten = int.Parse(werte.GetValueOrDefault("--minuten", "5"), CultureInfo.InvariantCulture);
        int wiederholungen = int.Parse(werte.GetValueOrDefault("--wiederholungen", "2"), CultureInfo.InvariantCulture);
        string[]? nur = werte.TryGetValue("--varianten", out string? v) ? v.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : null;
        string ziel = werte.GetValueOrDefault("--ziel") ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dateien[0]))!, "ablauf");
        Directory.CreateDirectory(ziel);

        bool gespeichert = werte.GetValueOrDefault("--gespeichert") == "ja";
        var staffeln = dateien
            .Select(d => (Name: Path.GetFileNameWithoutExtension(d), Staffel: OptimierenBefehl.StaffelLaden(d, leer: true)))
            .Select(x => gespeichert ? x : x with { Staffel = x.Staffel with { Kriterienstufen = string.Empty } })
            .ToList();
        var plaene = new List<(string Name, Staffel Staffel, string Variante)>();
        foreach ((string name, Staffel staffel) in staffeln)
        {
            bool schwer = Wechselregeln.Wirksam(staffel) != Wechselregel.Streng;
            foreach (string variante in (schwer ? Schwer : Einfach).Where(x => nur is null || nur.Contains(x, StringComparer.OrdinalIgnoreCase)))
            {
                plaene.Add((name, staffel, variante));
            }

            Console.WriteLine($"{name}: {(schwer ? "schwere Klasse (Wechsel im Fenster)" : "einfache Klasse (strenger Wechsel)")}, Einteilung {Stufeneinteilung.FuerStaffel(staffel).Text()}");
        }

        TimeSpan gesamt = TimeSpan.FromMinutes(minuten * plaene.Count * wiederholungen);
        Console.WriteLine(string.Create(Deutsch, $"{plaene.Count * wiederholungen} Läufe à {minuten} min, zusammen etwa {gesamt.TotalHours:0.0} h. Ausgabe: {ziel}"));

        var zeilen = new List<Ergebnis>();
        string csv = Path.Combine(ziel, "ergebnis.csv");
        File.WriteAllText(csv, Ergebnis.Kopf + Environment.NewLine, Encoding.UTF8);
        int nummer = 0;
        for (int w = 1; w <= wiederholungen; w++)
        {
            foreach ((string name, Staffel staffel, string variante) in plaene)
            {
                nummer++;
                Console.WriteLine();
                Console.WriteLine($"[{nummer}/{plaene.Count * wiederholungen}] {DateTime.Now:HH:mm} {name} · {variante} · Lauf {w}");
                Ergebnis e = Rechnen(name, staffel, variante, w, TimeSpan.FromMinutes(minuten), ziel);
                zeilen.Add(e);
                File.AppendAllText(csv, e.Zeile() + Environment.NewLine, Encoding.UTF8);
                Console.WriteLine($"  → Pflicht {e.Pflicht} · Wünsche {e.Wuensche} · 3 Tage {e.DreiTage} · 2/Woche {e.ZweiSpiele} · Ungleich {e.Ungleich} · H/A {e.Wechsel} · Serien {e.Serie} · {e.Notiz}");
            }
        }

        string zusammenfassung = Zusammenfassen(zeilen);
        File.WriteAllText(Path.Combine(ziel, "zusammenfassung.txt"), zusammenfassung, Encoding.UTF8);
        Console.WriteLine();
        Console.WriteLine(zusammenfassung);
        return 0;
    }

    private static Ergebnis Rechnen(string name, Staffel staffel, string variante, int lauf, TimeSpan dauer, string ziel)
    {
        Berechnungsoptionen optionen = Berechnungsoptionen.Standard;
        Stufeneinteilung bezug = Stufeneinteilung.FuerStaffel(staffel);
        Stufeneinteilung einteilung = variante switch
        {
            "sofortA" => Variantensuche.Hochstufbar.Aggregate(bezug, (e, k) => e.Einstufen(k, Stufe.A)).Vervollstaendigt(),
            "serieB" => bezug.Einstufen(Kostenkriterium.WechselSerie, Stufe.B).Vervollstaendigt(),
            "wechselB" => bezug.Einstufen(Kostenkriterium.WechselFenster, Stufe.B).Einstufen(Kostenkriterium.WechselSerie, Stufe.B).Vervollstaendigt(),
            _ => bezug,
        };
        Staffel s = staffel with { Kriterienstufen = einteilung.Text() };
        Grenzversuch? grenzversuch = variante switch
        {
            "viertel" => new Grenzversuch(Grenzeinstellungen.Standard),
            "frueh" => new Grenzversuch(Grenzeinstellungen.Standard with { Ruhe = TimeSpan.Zero }),
            "danach" => new Grenzversuch(Grenzeinstellungen.Standard with { Ruhe = TimeSpan.Zero, Beginn = dauer }),
            "haelfte" => new Grenzversuch(Grenzeinstellungen.Standard with { Schrittanteil = 0.5 }),
            "viertel20" => new Grenzversuch(Grenzeinstellungen.Standard with { Toleranz = 0.2 }),
            _ => null,
        };
        bool hoch = variante is "hoch" or "standard" or "serieB" or "wechselB";
        var notizen = new List<string>();
        var bewertet = new Dictionary<IReadOnlyList<Spiel>, (Dictionary<Kostenkriterium, int> Werte, int Harte, Planbewertung B)>(ReferenceEqualityComparer.Instance);
        (Dictionary<Kostenkriterium, int> Werte, int Harte, Planbewertung B) Bewerten(IReadOnlyList<Spiel> plan)
        {
            if (!bewertet.TryGetValue(plan, out var x))
            {
                Planbewertung b = Referenzbewertung.Bewerten(s with { BestehenderSpielplan = plan }, optionen);
                (double[] anzahl, _) = Stufeneinteilung.Anzahlen(b);
                x = (Enum.GetValues<Kostenkriterium>().Where(Stufeneinteilung.HatAnzahl).ToDictionary(k => k, k => (int)Math.Round(anzahl[(int)k])), Harte(b), b);
                bewertet[plan] = x;
            }

            return x;
        }

        static int Summe(IEnumerable<Kostenkriterium> ks, IReadOnlyDictionary<Kostenkriterium, int> w) => ks.Sum(j => w.GetValueOrDefault(j));
        bool danach = variante == "danach";
        var zeiten = Variantenzeiten.Standard with { Gesamt = danach ? dauer + Nachlauf : dauer };
        IReadOnlyList<Spiel> plan = [];
        IReadOnlyList<Spiel>? nachDauer = null;
        using (var suche = Variantensuche.Starten(s, optionen, zeiten, ausgleich: true))
        {
            bool hochGeprueft = false;
            while (true)
            {
                Thread.Sleep(1000);
                Suchstand st = suche.Stand();
                plan = st.Laeufe.FirstOrDefault(l => l.Art == Laufart.Basis)?.Plan ?? plan;
                if (st.Fertig)
                {
                    break;
                }

                if (plan.Count == 0 || plan.Any(x => x.Zeitpunkt is null))
                {
                    continue;
                }

                (Dictionary<Kostenkriterium, int> jetzt, int harte, _) = Bewerten(plan);
                if (danach && nachDauer is null && st.Zeit >= dauer)
                {
                    nachDauer = plan;
                    Notieren(notizen, st, $"nach der Rechenzeit: Pflicht {Summe(einteilung.A, jetzt) + harte}, Wünsche {Summe(einteilung.B, jetzt)}, 3 Tage {jetzt.GetValueOrDefault(Kostenkriterium.DreiTageAbstand)}");
                }

                // Wie im normalen Modus (Peter, 16.12.2026): einmal „Pflicht + alle“ von HiGHS prüfen.
                if (hoch && !hochGeprueft && st.Highs.FirstOrDefault(h => h.Hoch is not null && h.Fertig) is { } alle)
                {
                    hochGeprueft = true;
                    Kostenkriterium[] kandidaten = [.. Variantensuche.Hochstufbar.Where(k => einteilung.StufeVon(k) == Stufe.C)];
                    if (kandidaten.Length > 0 && alle.Plan.Count > 0 && alle.Plan.All(x => x.Zeitpunkt is not null))
                    {
                        (Dictionary<Kostenkriterium, int> werteA, int harteA, _) = Bewerten(alle.Plan);
                        Hochstufungsergebnis ergebnis = Hochstufung.Pruefen(kandidaten, einteilung, jetzt, harte, (werteA, harteA));
                        if (ergebnis.Lohnt)
                        {
                            einteilung = kandidaten.Aggregate(einteilung, (e, k) => e.Einstufen(k, Stufe.A)).Vervollstaendigt();
                            suche.EinteilungAendern(einteilung, alle.Plan);
                        }

                        Notieren(notizen, st, $"alle in A {(ergebnis.Lohnt ? "übernommen" : "nicht übernommen")}: {ergebnis.Preis()}");
                    }
                }

                // Während der Suche erst, wenn HiGHS fertig ist; „danach“ wartet ohnehin bis nach der Rechenzeit.
                if (grenzversuch is { Fertig: false } g && (st.Phase >= 1 || danach))
                {
                    Kostenkriterium[] kandidaten = [.. Variantensuche.Hochstufbar.Where(k => einteilung.StufeVon(k) == Stufe.C)];
                    Grenzschritt? schritt = g.Weiter(st.Zeit, st.Gesamt - st.Zeit, Summe(einteilung.A, jetzt) + harte, Summe(einteilung.B, jetzt), jetzt, plan, kandidaten);
                    if (schritt is not null)
                    {
                        suche.GrenzenAendern(schritt.Grenzen);
                        if (schritt.Zurueck is { } zurueck)
                        {
                            suche.PlanEinspielen(zurueck, "Grenzversuch: zurück zum Plan davor");
                        }

                        Notieren(notizen, st, Grenzversuch.Beschreiben(schritt.Grenzen, k => k.ToString()) is { Length: > 0 } t ? t : "keine Grenze");
                    }
                }
            }
        }

        // „danach“ kann das Ergebnis nur verbessern: Ist der Plan schlechter als nach der Rechenzeit, gilt jener.
        if (nachDauer is { } vorher && plan.Count > 0)
        {
            var v = Bewerten(vorher);
            var n = Bewerten(plan);
            int bV = Summe(einteilung.B, v.Werte);
            if (Summe(einteilung.A, n.Werte) + n.Harte > Summe(einteilung.A, v.Werte) + v.Harte || Summe(einteilung.B, n.Werte) > bV + Grenzversuch.Wunschtoleranz(bV))
            {
                plan = vorher;
                notizen.Add("Plan nach der Rechenzeit behalten");
            }
        }

        (Dictionary<Kostenkriterium, int> werte, int harteFehler, Planbewertung bewertung) = Bewerten(plan);
        string datei = Path.Combine(ziel, $"{name}_{variante}_{lauf}.csv");
        PlanSchreiben(datei, plan);
        string notiz = string.Join("; ", notizen);
        if (grenzversuch is { } gv)
        {
            notiz = notizen.Any(t => t.Contains("höchstens", StringComparison.Ordinal)) ? "keine Grenze gehalten" : "nicht begonnen (Pflicht und Wünsche nie lange genug gleich)";
            if (gv.Erreicht.Count > 0)
            {
                notiz = "erreicht " + Grenzversuch.Beschreiben(gv.Erreicht, k => k.ToString());
            }
        }

        return new Ergebnis(
            name,
            variante,
            lauf,
            Summe(bezug.A, werte) + harteFehler,
            Summe(bezug.B, werte),
            werte.GetValueOrDefault(Kostenkriterium.DreiTageAbstand),
            werte.GetValueOrDefault(Kostenkriterium.ZweiSpieleProWoche),
            werte.GetValueOrDefault(Kostenkriterium.UngleichHeimAuswaerts),
            werte.GetValueOrDefault(Kostenkriterium.WechselFenster),
            werte.GetValueOrDefault(Kostenkriterium.WechselSerie),
            werte.GetValueOrDefault(Kostenkriterium.ParalleleSpiele),
            werte.GetValueOrDefault(Kostenkriterium.Sperrtermine) + werte.GetValueOrDefault(Kostenkriterium.SperrtermineViele),
            werte.GetValueOrDefault(Kostenkriterium.Auswaertskoppel),
            Summe(bezug.C, werte),
            bewertung.Gesamtkosten,
            notiz,
            string.Join(" | ", notizen));
    }

    private static int Harte(Planbewertung b) => (int)Math.Round(b.NichtTerminiert + b.UngueltigeSpiele + b.SpieleAnSpielfreienTagen);

    private static void Notieren(List<string> notizen, Suchstand st, string text)
    {
        string zeile = $"{st.Zeit.TotalSeconds:0}s {text}";
        notizen.Add(zeile);
        Console.WriteLine("  " + zeile);
    }

    private static void PlanSchreiben(string datei, IReadOnlyList<Spiel> plan)
    {
        var sb = new StringBuilder("Nr.;Datum;Uhrzeit;Heim-Mannschaft;Gast-Mannschaft").AppendLine();
        int i = 0;
        foreach (Spiel g in plan.Where(x => x.Zeitpunkt is not null).OrderBy(x => x.Zeitpunkt))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{++i};{g.Zeitpunkt:dd.MM.yyyy};{g.Zeitpunkt:HH:mm};{g.Heim};{g.Gast}");
        }

        File.WriteAllText(datei, sb.ToString(), Encoding.UTF8);
    }

    private static string Zusammenfassen(List<Ergebnis> zeilen)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Je Staffel und Variante: Mittel [bester … schlechtester Lauf]; Pflicht und Wünsche nach der Einteilung der Staffel.");
        foreach (IGrouping<string, Ergebnis> staffel in zeilen.GroupBy(z => z.Staffel))
        {
            sb.AppendLine();
            sb.AppendLine(staffel.Key);
            sb.AppendLine(Deutsch, $"  {"Variante",-10} {"Pflicht",-14} {"Wünsche",-14} {"Parallele",-14} {"3 Tage",-14} {"2/Woche",-14} {"Ungleich",-14} {"H/A-Wechsel",-16} {"Serien",-14} {"C gesamt",-16}");
            foreach (IGrouping<string, Ergebnis> v in staffel.GroupBy(z => z.Variante))
            {
                string Spalte(Func<Ergebnis, int> f, int breite) =>
                    string.Create(Deutsch, $"{v.Average(f):0.0} [{v.Min(f)}…{v.Max(f)}]").PadRight(breite);
                sb.AppendLine(Deutsch, $"  {v.Key,-10} {Spalte(e => e.Pflicht, 14)} {Spalte(e => e.Wuensche, 14)} {Spalte(e => e.Parallele, 14)} {Spalte(e => e.DreiTage, 14)} {Spalte(e => e.ZweiSpiele, 14)} {Spalte(e => e.Ungleich, 14)} {Spalte(e => e.Wechsel, 16)} {Spalte(e => e.Serie, 14)} {Spalte(e => e.C, 16)}");
            }
        }

        return sb.ToString();
    }

    /// <summary>Ein Lauf.</summary>
    private sealed record Ergebnis(string Staffel, string Variante, int Lauf, int Pflicht, int Wuensche, int DreiTage, int ZweiSpiele, int Ungleich, int Wechsel, int Serie, int Parallele, int Sperr, int Auswaertskoppel, int C, double Kosten, string Notiz, string Verlauf)
    {
        public const string Kopf = "Staffel;Variante;Lauf;Pflicht;Wünsche;DreiTage;ZweiSpiele;Ungleich;Wechsel;Serien;Parallele;Sperrtermine;Auswärtskoppel;C;Kosten;Ergebnis;Verlauf";

        public string Zeile() => string.Join(';', Staffel, Variante, Lauf, Pflicht, Wuensche, DreiTage, ZweiSpiele, Ungleich, Wechsel, Serie, Parallele, Sperr, Auswaertskoppel, C, Kosten.ToString("0", CultureInfo.InvariantCulture), Notiz.Replace(';', ','), Verlauf.Replace(';', ','));
    }
}
