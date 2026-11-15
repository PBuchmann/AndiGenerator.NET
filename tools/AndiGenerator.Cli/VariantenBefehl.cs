// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Cli;

/// <summary>
/// <c>andigen varianten</c>: vergleicht Verfahren des Automodus auf denselben Klassen bei gleicher Suchzeit. Je Klasse,
/// Wiederholung und Verfahren ein Lauf von <c>andigen optimieren</c> als eigener Prozess. Ausgegeben werden die exakten
/// Verstöße je Stufe des besten Plans, die Gesamtkosten, die Zeit bis zum letzten Fortschritt, die HiGHS-Grenzen und der
/// Verlauf des besten Standes aus dem Protokoll.
/// </summary>
internal static class VariantenBefehl
{
    public const string Hilfe = """
        Aufruf: andigen varianten <Ordner oder click-TT-Dateien …> [Optionen]
          --verfahren V,V,… aus: andi, highs, highs_ohne, neuplanen, nebenher und den Messarmen des Automodus (HiGHS
                            nebenher wie im Programm): grenzen, varianten, stufe_c, neuplanung, komplett (Standard: die ersten fünf)
          --optionen WAS    Optionen für alle Läufe: "programm", "auto" oder eine Optionsdatei (Standard: Standardoptionen)
          --sekunden N      Suchzeit je Lauf in Sekunden (Standard 60)
          --wiederholungen N  Wiederholungen je Klasse und Verfahren (Standard 1)
          --kerne N         Rechen-Threads je Lauf (Standard: Prozessorkerne - 1)
          --intervall N     Verlauf alle N Sekunden (Standard 2)
          --nur P,P,…       aus einem Ordner nur die Klassen, deren Name mit P_ beginnt (z. B. R21,R26)
          --ziel ORDNER     Ausgabe (Standard: Unterordner „varianten“ neben den Eingaben)
          --ausgabe DATEI   Bildschirmausgabe zusätzlich in diese Datei schreiben
        Ergebnis: ergebnis.csv (je Lauf eine Zeile) und verlauf.csv (bester Stand je Intervall), dazu je Lauf
        der beste Plan (.xml), das Protokoll (.csv) und die Ausgabe (.log) im Unterordner des Laufs.
        HiGHS rechnet die Schranke vor der Suche; diese Zeit kommt zur Suchzeit dazu (Spalte Sekunden).
        """;

    private static readonly Verfahren[] AlleVerfahren =
    [
        new("andi", "--auto", "Automodus ohne HiGHS"),
        new("highs", "--highs", "HiGHS vor der Suche"),
        new("highs_ohne", "--highs --ohne-varianten", "HiGHS vor der Suche, ohne B-Varianten"),
        new("neuplanen", "--neuplanen", "Automodus mit Teilneuplanung"),
        new("nebenher", "--highs --nebenher", "HiGHS neben der Suche"),

        // Messarme (Peter, 08.11.2026): HiGHS rechnet neben der Suche wie im Programm, jeweils mit einem Teil mehr als „grenzen“.
        new("grenzen", "--nebenher --ohne-varianten --ohne-c", "nur die Grenzen von A und B (Kette A1, A, B mit den Kriterien einzeln)", Messarm: true),
        new("varianten", "--nebenher --ohne-c", "Grenzen + B-Varianten, A und B zusammen, Nachbessern", Messarm: true),
        new("stufe_c", "--nebenher --ohne-varianten", "Grenzen + Stufe C und Feinschliff", Messarm: true),
        new("neuplanung", "--nebenher --ohne-varianten --ohne-c --neuplanen", "Grenzen + Teilneuplanung und Linien", Messarm: true),
        new("komplett", "--nebenher --neuplanen", "alles wie im Programm (Grenzen, Varianten, Stufe C, Teilneuplanung)", Messarm: true),
    ];

    /// <summary>Die Zeitpunkte der Zwischenstände (wie der Verlauf von <c>optimieren</c>), soweit vor dem Ende des Laufs.</summary>
    private static readonly int[] Zwischenpunkte = [60, 120, 180, 240, 300, 420, 600];

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private static StreamWriter? ausgabe;

    /// <summary>Führt den Vergleich aus.</summary>
    /// <param name="args">Die Argumente nach dem Befehl.</param>
    /// <returns>0, wenn alle Läufe ausgewertet werden konnten.</returns>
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
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
            {
                dateien.AddRange(Directory.Exists(args[i])
                    ? Directory.GetFiles(args[i], "*.xml").Order(StringComparer.OrdinalIgnoreCase)
                    : [args[i]]);
                i++;
                continue;
            }

            bool mitWert = i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal);
            werte[args[i]] = mitWert ? args[i + 1] : "ja";
            i += mitWert ? 2 : 1;
        }

        if (werte.TryGetValue("--nur", out string? nur))
        {
            string[] praefixe = nur.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            dateien = dateien.Where(f => praefixe.Any(p => Path.GetFileName(f).StartsWith(p + "_", StringComparison.Ordinal))).ToList();
        }

        string[] gewaehlt = werte.TryGetValue("--verfahren", out string? verfahrenText)
            ? verfahrenText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : AlleVerfahren.Where(v => !v.Messarm).Select(v => v.Name).ToArray();
        Verfahren[] verfahren = AlleVerfahren.Where(v => gewaehlt.Contains(v.Name)).ToArray();

        if (dateien.Count == 0 || verfahren.Length == 0)
        {
            Console.Error.WriteLine("Keine Klassen oder kein gültiges Verfahren angegeben.");
            return 2;
        }

        int sekunden = Zahl(werte, "--sekunden", 60);
        int wiederholungen = Zahl(werte, "--wiederholungen", 1);
        int kerne = Zahl(werte, "--kerne", Math.Max(1, Environment.ProcessorCount - 1));
        int intervall = Zahl(werte, "--intervall", 2);
        string ziel = werte.TryGetValue("--ziel", out string? zielWert)
            ? zielWert
            : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dateien[0])) ?? ".", "varianten");
        Directory.CreateDirectory(ziel);
        string? optionenAngabe = werte.GetValueOrDefault("--optionen");

        if (werte.TryGetValue("--ausgabe", out string? ausgabeDatei))
        {
            ausgabe = new StreamWriter(ausgabeDatei, append: false);
        }

        using var ergebnis = new StreamWriter(Path.Combine(ziel, "ergebnis.csv"), append: false);
        using var verlauf = new StreamWriter(Path.Combine(ziel, "verlauf.csv"), append: false);
        ergebnis.WriteLine("Klasse;Wiederholung;Verfahren;Harte;A;B;CAnzahl;C;Gesamtkosten;Sekunden;LetzterFortschrittSek;Verbesserungen;Untergrenzen;Zwischenstaende;VonInseln;VonHighs");
        verlauf.WriteLine("Klasse;Wiederholung;Verfahren;Sekunden;Kosten;Verbesserungen;Neustarts");

        Schreibe($"Läufe: {dateien.Count} Klassen × {wiederholungen} Wdh. × {verfahren.Length} Verfahren, je {sekunden} s Suche, {kerne} Threads, Verlauf alle {intervall} s.");
        Schreibe($"Ziel: {ziel}");
        Schreibe(string.Empty);
        foreach (Verfahren v in verfahren)
        {
            Schreibe($"  {v.Name,-11} {v.Beschreibung}");
        }

        int[] punkte = [.. Zwischenpunkte.Where(p => p < sekunden), sekunden];
        Schreibe(string.Empty);
        Schreibe("Werte: harte Fehler (nur wenn > 0, als H…)·Verstöße A·Verstöße B·Anzahl C des besten Plans; kleiner ist besser, von links nach rechts.");
        Schreibe($"Zwischenstände nach {string.Join(", ", punkte.Select(Zeit))}; „Verb. I/H“: so oft wurde ein Plan der Inseln bzw. von HiGHS bester Plan.");
        Schreibe(string.Empty);
        Schreibe($"{"Klasse",-26} Wdh  {"Verfahren",-11} {string.Join(" ", punkte.Select(p => Zeit(p).PadRight(14)))} Verb. I/H   HiGHS-Grenzen");

        var laeufe = dateien
            .SelectMany(datei => Enumerable.Range(1, wiederholungen).SelectMany(w => verfahren.Select(v => (datei, w, v))))
            .Select(l => Lauf(l.datei, l.w, l.v, sekunden, kerne, intervall, ziel, optionenAngabe, punkte, ergebnis, verlauf))
            .ToList();
        int fehler = laeufe.Count(l => l is null);

        Zusammenfassen([.. laeufe.OfType<Laufergebnis>()], verfahren, punkte);
        Schreibe(string.Empty);
        Schreibe(fehler == 0 ? $"Fertig. Ergebnis: {Path.Combine(ziel, "ergebnis.csv")}" : $"Fertig, {fehler} Lauf/Läufe nicht auswertbar – siehe die Protokolle (.log).");
        ausgabe?.Dispose();
        return fehler == 0 ? 0 : 1;
    }

    /// <summary>Ein Lauf als eigener Prozess, danach Auswertung des besten Plans, des Protokolls und der Zwischenstände.</summary>
    private static Laufergebnis? Lauf(string datei, int wiederholung, Verfahren v, int sekunden, int kerne, int intervall, string ziel, string? optionenAngabe, int[] punkte, StreamWriter ergebnis, StreamWriter verlauf)
    {
        string name = Path.GetFileNameWithoutExtension(datei);
        string basis = Path.Combine(ziel, $"{name}_{v.Name}_{wiederholung}");
        string planDatei = basis + ".xml";
        string protokoll = basis + ".csv";
        if (File.Exists(planDatei))
        {
            File.Delete(planDatei);
        }

        var info = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        var argumente = new List<string> { "optimieren", datei, "--sekunden", sekunden.ToString(CultureInfo.InvariantCulture), "--kerne", kerne.ToString(CultureInfo.InvariantCulture), "--intervall", intervall.ToString(CultureInfo.InvariantCulture), "--protokoll", protokoll, "--plan", planDatei };
        if (optionenAngabe is not null)
        {
            argumente.AddRange(["--optionen", optionenAngabe]);
        }

        argumente.AddRange(v.Schalter.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        foreach (string a in argumente)
        {
            info.ArgumentList.Add(a);
        }

        var uhr = Stopwatch.StartNew();
        using Process prozess = Process.Start(info) ?? throw new InvalidOperationException("Der Lauf ließ sich nicht starten.");
        string ausgabeText = prozess.StandardOutput.ReadToEnd();
        string fehlerText = prozess.StandardError.ReadToEnd();
        prozess.WaitForExit();
        uhr.Stop();
        File.WriteAllText(basis + ".log", ausgabeText + fehlerText);

        string kopf = $"{name,-26} {wiederholung,3}  {v.Name,-11}";
        if (prozess.ExitCode != 0 || !File.Exists(planDatei))
        {
            Schreibe($"{kopf} Lauf fehlgeschlagen (Exitcode {prozess.ExitCode}), siehe {basis}.log");
            return null;
        }

        Staffel staffel = OptimierenBefehl.StaffelLaden(datei, leer: true);
        (Berechnungsoptionen optionen, _) = OptimierenBefehl.OptionenLaden(optionenAngabe, staffel);
        List<Spiel>? spiele = BewertenBefehl.PlanLaden(staffel, planDatei);
        if (spiele is null)
        {
            Schreibe($"{kopf} der beste Plan lässt sich nicht lesen: {planDatei}");
            return null;
        }

        Planbewertung bewertung = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = spiele }, optionen);
        Stufenwert stufen = Stufeneinteilung.AusText(staffel.Kriterienstufen).Zaehlen(bewertung);
        string gesamt = bewertung.Gesamtkosten.ToString(CultureInfo.InvariantCulture);
        double sekundenGesamt = uhr.Elapsed.TotalSeconds;

        // Verlauf und letzter Fortschritt aus dem Protokoll des Laufs (Spalten: Sekunden;Durchlaeufe;PlaeneProSekunde;Kosten;Verbesserungen;Neustarts;Spezial)
        var verlaufZeilen = ProtokollLesen(protokoll);
        double letzterFortschritt = 0;
        double? vorher = null;
        foreach ((double sek, double kosten, long verb, long neu) in verlaufZeilen)
        {
            if (vorher is double v0 && kosten < v0)
            {
                letzterFortschritt = sek;
            }

            vorher = kosten;
            verlauf.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name};{wiederholung};{v.Name};{sek:0.0};{kosten:R};{verb};{neu}"));
        }

        long verbesserungen = verlaufZeilen.Count > 0 ? verlaufZeilen[^1].Verbesserungen : 0;
        string untergrenzen = UntergrenzenLesen(ausgabeText);

        // Zwischenstände aus der Zeile „Verlauf:“ von optimieren, am Ende der echte Stand des gespeicherten Plans.
        Dictionary<int, Stand> zwischen = ZwischenstaendeLesen(ausgabeText);
        Stand ende = new(stufen.Harte, stufen.A, stufen.B, stufen.CAnzahl);
        Stand? StandBei(int p)
        {
            if (p == punkte[^1])
            {
                return ende;
            }

            return zwischen.TryGetValue(p, out Stand st) ? st : null;
        }

        Stand?[] staende = [.. punkte.Select(StandBei)];
        (int vonInseln, int vonHighs) = HerkunftLesen(ausgabeText);

        string staendeText = string.Join(" ", punkte.Zip(staende, (p, st) => $"{Zeit(p)}={(st is { } x ? Text(x) : "-")}"));
        ergebnis.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name};{wiederholung};{v.Name};{stufen.Harte};{stufen.A};{stufen.B};{stufen.CAnzahl};{stufen.C};{gesamt};{sekundenGesamt:0};{letzterFortschritt:0.0};{verbesserungen};{untergrenzen};{staendeText};{vonInseln};{vonHighs}"));
        ergebnis.Flush();
        verlauf.Flush();

        Schreibe(string.Create(CultureInfo.InvariantCulture, $"{kopf} {string.Join(" ", staende.Select(st => (st is { } x ? Text(x) : "-").PadRight(14)))} {$"{vonInseln}/{vonHighs}",-11} {untergrenzen}"));
        return new Laufergebnis(name, wiederholung, v.Name, staende, vonInseln, vonHighs, untergrenzen);
    }

    /// <summary>
    /// Je Klasse die Läufe nebeneinander und die Rangfolge der Verfahren je Zeitpunkt: Alle Läufe einer Klasse werden je Zeitpunkt
    /// nach harten Fehlern, A, B und C geordnet; je Verfahren das Mittel der Plätze (kleiner ist besser, gleiche Stände teilen sich
    /// den Platz).
    /// </summary>
    private static void Zusammenfassen(List<Laufergebnis> laeufe, Verfahren[] verfahren, int[] punkte)
    {
        foreach (IGrouping<string, Laufergebnis> klasse in laeufe.GroupBy(l => l.Klasse))
        {
            Schreibe(string.Empty);
            Schreibe($"===== {klasse.Key}");
            Schreibe($"{"Verfahren",-11} {string.Join(" ", punkte.Select(p => ("nach " + Zeit(p)).PadRight(24)))} Verb. I/H");
            foreach (string vName in verfahren.Select(v => v.Name))
            {
                List<Laufergebnis> eigene = [.. klasse.Where(l => l.Verfahren == vName).OrderBy(l => l.Wiederholung)];
                if (eigene.Count == 0)
                {
                    continue;
                }

                IEnumerable<string> spalten = punkte.Select((_, t) => string.Join(" | ", eigene.Select(l => l.Staende[t] is { } x ? Text(x) : "-")).PadRight(24));
                Schreibe($"{vName,-11} {string.Join(" ", spalten)} {string.Join(" | ", eigene.Select(l => $"{l.VonInseln}/{l.VonHighs}"))}");
            }

            for (int t = 0; t < punkte.Length; t++)
            {
                List<(string Verfahren, Stand Stand)> mitStand = [.. klasse.Where(l => l.Staende[t] is not null).Select(l => (l.Verfahren, l.Staende[t]!.Value))];
                if (mitStand.Count == 0)
                {
                    continue;
                }

                // Plätze mit Gleichstand: gleiche Stände bekommen das Mittel ihrer Plätze.
                List<(string Verfahren, Stand Stand)> geordnet = [.. mitStand.OrderBy(e => e.Stand.Harte).ThenBy(e => e.Stand.A).ThenBy(e => e.Stand.B).ThenBy(e => e.Stand.C)];
                var platz = new double[geordnet.Count];
                for (int k = 0; k < geordnet.Count;)
                {
                    int bis = k;
                    while (bis + 1 < geordnet.Count && geordnet[bis + 1].Stand == geordnet[k].Stand)
                    {
                        bis++;
                    }

                    for (int m = k; m <= bis; m++)
                    {
                        platz[m] = ((k + bis) / 2.0) + 1;
                    }

                    k = bis + 1;
                }

                IEnumerable<string> rangfolge = geordnet.Select((e, k) => (e.Verfahren, Platz: platz[k]))
                    .GroupBy(e => e.Verfahren)
                    .Select(g => (Name: g.Key, Mittel: g.Average(e => e.Platz)))
                    .OrderBy(e => e.Mittel)
                    .Select(e => string.Create(Deutsch, $"{e.Name} {e.Mittel:0.0}"));
                Schreibe($"  Rangfolge nach {Zeit(punkte[t])}: {string.Join(" · ", rangfolge)}");
            }
        }
    }

    /// <summary>Die Zwischenstände aus der Zeile „Verlauf: 0:30 1·9·280  1:00 H2·3·8·280 …“ (Sekunden → Stand).</summary>
    private static Dictionary<int, Stand> ZwischenstaendeLesen(string ausgabeText)
    {
        var staende = new Dictionary<int, Stand>();
        Match zeile = Regex.Match(ausgabeText, "^Verlauf: (.+)$", RegexOptions.Multiline, TimeSpan.FromSeconds(5));
        if (!zeile.Success)
        {
            return staende;
        }

        foreach (GroupCollection g in Regex.Matches(zeile.Groups[1].Value, @"(\d+):(\d\d) (?:H(\d+)·)?(\d+)·(\d+)·(\d+)", RegexOptions.None, TimeSpan.FromSeconds(5)).Select(m => m.Groups))
        {
            int sek = (int.Parse(g[1].Value, CultureInfo.InvariantCulture) * 60) + int.Parse(g[2].Value, CultureInfo.InvariantCulture);
            int harte = g[3].Success ? int.Parse(g[3].Value, CultureInfo.InvariantCulture) : 0;
            staende[sek] = new Stand(harte, int.Parse(g[4].Value, CultureInfo.InvariantCulture), int.Parse(g[5].Value, CultureInfo.InvariantCulture), int.Parse(g[6].Value, CultureInfo.InvariantCulture));
        }

        return staende;
    }

    /// <summary>Die letzte Angabe „Verbesserungen: Inseln X, HiGHS Y“ der Ausgabe.</summary>
    private static (int Inseln, int Highs) HerkunftLesen(string ausgabeText)
    {
        MatchCollection treffer = Regex.Matches(ausgabeText, @"Verbesserungen: Inseln (\d+), HiGHS (\d+)", RegexOptions.None, TimeSpan.FromSeconds(5));
        return treffer.Count == 0
            ? (0, 0)
            : (int.Parse(treffer[^1].Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(treffer[^1].Groups[2].Value, CultureInfo.InvariantCulture));
    }

    /// <summary>„1 min“, „2 min“, „1:30 min“.</summary>
    private static string Zeit(int sekunden) => sekunden % 60 == 0
        ? string.Create(CultureInfo.InvariantCulture, $"{sekunden / 60} min")
        : string.Create(CultureInfo.InvariantCulture, $"{sekunden / 60}:{sekunden % 60:00} min");

    /// <summary>„3·8·280“ oder mit harten Fehlern „H2·3·8·280“.</summary>
    private static string Text(Stand s) => string.Create(CultureInfo.InvariantCulture, $"{(s.Harte > 0 ? $"H{s.Harte}·" : string.Empty)}{s.A}·{s.B}·{s.C}");

    /// <summary>Liest die Zeilen des Verlaufsprotokolls.</summary>
    private static List<VerlaufZeile> ProtokollLesen(string pfad)
    {
        var zeilen = new List<VerlaufZeile>();
        if (!File.Exists(pfad))
        {
            return zeilen;
        }

        foreach (string zeile in File.ReadLines(pfad).Skip(1))
        {
            string[] t = zeile.Split(';');
            if (t.Length < 7)
            {
                continue;
            }

            zeilen.Add(new VerlaufZeile(
                double.Parse(t[0], CultureInfo.InvariantCulture),
                double.Parse(t[3], CultureInfo.InvariantCulture),
                long.Parse(t[4], CultureInfo.InvariantCulture),
                long.Parse(t[5], CultureInfo.InvariantCulture)));
        }

        return zeilen;
    }

    /// <summary>Die Grenzen von HiGHS aus der Ausgabe: „HiGHS fertig: A ≥ …, B ≥ …“ (neben der Suche) oder „HiGHS: A ≥ …“ (davor); sonst „-“.</summary>
    private static string UntergrenzenLesen(string ausgabeText)
    {
        Match treffer = Regex.Match(ausgabeText, @"HiGHS fertig: (A ≥ .+)$", RegexOptions.Multiline, TimeSpan.FromSeconds(5));
        if (treffer.Success)
        {
            return treffer.Groups[1].Value.Trim();
        }

        treffer = Regex.Match(ausgabeText, @"^HiGHS:\s+(A ≥ .+)$", RegexOptions.Multiline, TimeSpan.FromSeconds(5));
        if (treffer.Success)
        {
            return treffer.Groups[1].Value.Trim();
        }

        // Neben der Suche und noch nicht fertig: die letzten bekannten Grenzen und woran HiGHS zuletzt rechnete.
        MatchCollection grenzen = Regex.Matches(ausgabeText, @"HiGHS-Grenzen: (A ≥ .+)$", RegexOptions.Multiline, TimeSpan.FromSeconds(5));
        MatchCollection schritte = Regex.Matches(ausgabeText, @"\] HiGHS: (.+)$", RegexOptions.Multiline, TimeSpan.FromSeconds(5));
        string grenze = grenzen.Count > 0 ? grenzen[^1].Groups[1].Value.Trim() : "keine Grenze";
        return schritte.Count > 0 ? $"{grenze} (rechnete noch: {schritte[^1].Groups[1].Value.Trim()})" : grenze;
    }

    private static int Zahl(IReadOnlyDictionary<string, string> werte, string schluessel, int standard) =>
        werte.TryGetValue(schluessel, out string? text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int zahl) ? zahl : standard;

    private static void Schreibe(string zeile)
    {
        Console.WriteLine(zeile);
        ausgabe?.WriteLine(zeile);
        ausgabe?.Flush();
    }

    /// <summary>Stand des besten Plans: harte Fehler, Verstöße A, Verstöße B, Anzahl C.</summary>
    /// <param name="Harte">Harte Fehler.</param>
    /// <param name="A">Verstöße A.</param>
    /// <param name="B">Verstöße B.</param>
    /// <param name="C">Anzahl der Verstöße C.</param>
    private readonly record struct Stand(int Harte, int A, int B, int C);

    /// <summary>Ein Verfahren des Vergleichs: Name und die Schalter für <c>andigen optimieren</c>.</summary>
    /// <param name="Name">Die Bezeichnung.</param>
    /// <param name="Schalter">Die Schalter, durch Leerzeichen getrennt.</param>
    /// <param name="Beschreibung">Was gerechnet wird.</param>
    /// <param name="Messarm">Ein Messarm des Automodus (nicht im Standard der Auswahl).</param>
    private sealed record Verfahren(string Name, string Schalter, string Beschreibung, bool Messarm = false);

    /// <summary>Ergebnis eines Laufs für die Zusammenfassung.</summary>
    /// <param name="Klasse">Die Klasse.</param>
    /// <param name="Wiederholung">Die Wiederholung.</param>
    /// <param name="Verfahren">Das Verfahren.</param>
    /// <param name="Staende">Der Stand je Zeitpunkt (<c>null</c>, wenn nicht bekannt).</param>
    /// <param name="VonInseln">So oft wurde ein Plan der Inseln bester Plan.</param>
    /// <param name="VonHighs">So oft wurde ein Plan von HiGHS bester Plan.</param>
    /// <param name="Grenzen">Die Grenzen von HiGHS.</param>
    private sealed record Laufergebnis(string Klasse, int Wiederholung, string Verfahren, Stand?[] Staende, int VonInseln, int VonHighs, string Grenzen);

    /// <summary>Eine Zeile des Verlaufsprotokolls.</summary>
    /// <param name="Sekunden">Die Zeit.</param>
    /// <param name="Kosten">Die Kosten des besten Standes.</param>
    /// <param name="Verbesserungen">Die Zahl der Verbesserungen bis dahin.</param>
    /// <param name="Neustarts">Die Zahl der Neustarts bis dahin.</param>
    private sealed record VerlaufZeile(double Sekunden, double Kosten, long Verbesserungen, long Neustarts);
}
