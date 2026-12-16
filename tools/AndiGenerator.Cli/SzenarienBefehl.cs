// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Globalization;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Import;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Cli;

/// <summary>
/// <c>andigen szenarien</c> – Messung für den normalen Modus (Peter, 15.11.2026). Je Staffel drei Phasen:
/// <list type="number">
/// <item>HiGHS gleichzeitig für die Einteilung der Staffel (Basis) und je B-Kriterium „A + Kriterium“. Danach steht fest, was die
/// Basis bestenfalls erreicht und welche B-Kriterien sich ohne Preis (frei) oder nur gegen andere Wünsche (Tausch) verbessern.</item>
/// <item>Automodus (eigene Prozesse wie <c>andigen optimieren</c>, mit den Grenzen und dem Plan aus HiGHS): die Basis mit den
/// freien Kriterien in A, daneben die Tausch-Szenarien.</item>
/// <item>Herausforderung (Peter, 15.11.2026): Für Wünsche aus C wie den Wechsel Heim/Auswärts sinkt eine weiche Grenze je
/// Kriterium Schritt für Schritt um 5 %, beginnend beim Plan der Basis – ohne Nachteil für A und B. So zeigt sich, wo die Grenze
/// liegt und wie sich die übrigen Wünsche verschieben, ohne das Kriterium zu verschieben.</item>
/// </list>
/// </summary>
internal static class SzenarienBefehl
{
    public const string Hilfe = """
        Aufruf: andigen szenarien <click-TT-Exportdateien.xml oder Ordner> [Optionen]
          --nur K,K,…        bei Ordnern nur diese Klassen (Präfix vor dem ersten _, z. B. R21,R09)
          --optionen WAS     "programm" (Standard): Optionen aus dem Staffelordner von AndiGenerator.NET wie im Programm;
                             "auto": Staffelordner des Originals; sonst eine Optionsdatei (.options)
          --highs N          Phase 1 (HiGHS) höchstens N Sekunden (Standard 150; meist früher fertig)
          --phase2 N         Phase 2 (Automodus) N Sekunden, ein Zwischenstand von optimieren (30, 60, 90, 120, 180 …; Standard 90)
          --phase3 N         Phase 3 (Herausforderung) höchstens N Sekunden (Standard 180)
          --schritt X        Herausforderung: die weiche Grenze sinkt je Schritt um diesen Anteil (Standard 0.05, mindestens 1)
          --schrittsekunden N  so lange darf ein Schritt dauern (Standard 45)
          --herausfordern K,K,…  Kriterien der Herausforderung (Standard: WechselHeimAuswaerts, UngleichHeimAuswaerts,
                             DreiTageAbstand, ZweiSpieleProWoche – die aus C mit Verstößen in der Basis)
          --ordner DATEI     Ergebnisordner (Standard: Unterordner "szenarien" neben der ersten Eingabe)
        Je Staffel: szenarien.txt (Ausgabe), szenarien.csv, Pläne und Protokolle der Läufe im Unterordner der Staffel;
        dazu uebersicht.txt im Ergebnisordner. Eine .modifications-Datei neben der XML-Datei wird berücksichtigt.
        """;

    private const int TauschHoechstens = 3;

    /// <summary>Zeitpunkt des Endplans eines Laufs in <see cref="Lauf.Plan"/>.</summary>
    private const int Schluss = int.MaxValue / 2;

    private static readonly Kostenkriterium[] StandardHerausforderung =
        [Kostenkriterium.WechselHeimAuswaerts, Kostenkriterium.UngleichHeimAuswaerts, Kostenkriterium.DreiTageAbstand, Kostenkriterium.ZweiSpieleProWoche];

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private static readonly Lock Ausgabe = new();

    public static int Ausfuehren(IReadOnlyList<string> args)
    {
        if (Argumente.Lesen(args) is not { } a)
        {
            Console.WriteLine(Hilfe);
            return 1;
        }

        if (!HighsLoeser.Verfuegbar)
        {
            Console.Error.WriteLine("HiGHS ist auf diesem Rechner nicht verfügbar.");
            return 2;
        }

        List<string> dateien = Dateien(a);
        if (dateien.Count == 0)
        {
            Console.Error.WriteLine("Keine click-TT-Exportdatei gefunden.");
            return 1;
        }

        string basisordner = a.Ordner ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dateien[0])) ?? ".", "szenarien");
        Directory.CreateDirectory(basisordner);
        TextWriter konsole = Console.Out;
        var uebersicht = new List<string>();
        foreach (string datei in dateien)
        {
            string ordner = Path.Combine(basisordner, Path.GetFileNameWithoutExtension(datei));
            Directory.CreateDirectory(ordner);
            using (var text = new StreamWriter(Path.Combine(ordner, "szenarien.txt"), append: false))
            using (var doppelt = new DoppelSchreiber(konsole, text))
            {
                Console.SetOut(doppelt);
                try
                {
                    uebersicht.AddRange(Messen(a, datei, ordner));
                }
                finally
                {
                    Console.SetOut(konsole);
                }
            }

            File.WriteAllLines(Path.Combine(basisordner, "uebersicht.txt"), uebersicht);
        }

        Console.WriteLine();
        foreach (string zeile in uebersicht)
        {
            Console.WriteLine(zeile);
        }

        return 0;
    }

    private static List<string> Dateien(Argumente a)
    {
        var liste = new List<string>();
        foreach (string e in a.Eingaben)
        {
            if (Directory.Exists(e))
            {
                liste.AddRange(Directory.GetFiles(e, "*.xml")
                    .Where(d => a.Nur.Length == 0 || a.Nur.Contains(Path.GetFileName(d).Split('_')[0], StringComparer.OrdinalIgnoreCase))
                    .Order(StringComparer.Ordinal));
            }
            else if (File.Exists(e))
            {
                liste.Add(e);
            }
        }

        return liste;
    }

    private static List<string> Messen(Argumente a, string datei, string ordner)
    {
        Staffel staffel = OptimierenBefehl.StaffelLaden(datei, leer: true);
        (Berechnungsoptionen optionen, string herkunft) = OptimierenBefehl.OptionenLaden(a.Optionen, staffel);
        staffel = staffel with { BestehenderSpielplan = Vorrunde.Festhalten(OptimierenBefehl.StaffelLaden(datei, leer: false), optionen, null) };
        Stufeneinteilung basis = Stufeneinteilung.FuerStaffel(staffel);
        var ctx = new Kontext(a, datei, staffel, optionen, basis, ordner);
        Console.WriteLine($"Staffel:      {staffel.Name} ({staffel.Mannschaften.Count} Mannschaften, {staffel.VorgegebeneSpiele.Count} Vorgabespiele)");
        Console.WriteLine($"Optionen:     {herkunft}");
        Console.WriteLine($"Einteilung:   A: {string.Join(", ", basis.A)}");
        Console.WriteLine($"              B: {string.Join(", ", basis.B)}");
        Console.WriteLine($"Rechner:      {Environment.ProcessorCount} logische Prozessoren");
        if (Ligaschranke.Unbekannt(staffel, optionen) is { Count: > 0 } unbekannt)
        {
            Console.WriteLine($"HiGHS kennt nicht: {string.Join(", ", unbekannt)}");
        }

        var uhr = Stopwatch.StartNew();

        // Phase 1: HiGHS für die Basis und je B-Kriterium „A + Kriterium“, gleichzeitig.
        List<Lauf> phase1 = [new("Basis", basis, null, null), .. basis.B.Where(Stufeneinteilung.HatAnzahl).Select(k => new Lauf($"A + {Kurz(k)}", basis.Einstufen(k, Stufe.A).Vervollstaendigt(), k, null))];
        Console.WriteLine();
        Console.WriteLine($"===== Phase 1: HiGHS ({phase1.Count} Rechnungen, höchstens {a.HighsSekunden} s) =====");
        Highs(ctx, phase1, uhr);
        int ende1 = (int)uhr.Elapsed.TotalSeconds;
        if (phase1[0].Plan(ende1) is not { } basisplan)
        {
            Console.WriteLine("Die Basis hat keinen Plan aus HiGHS – Messung abgebrochen.");
            return [$"{staffel.Name}: kein Plan aus HiGHS"];
        }

        Wertung b0 = Werten(ctx, basisplan);
        Console.WriteLine();
        Console.WriteLine(string.Create(Deutsch, $"Nach {ende1} s: Basis {Text(b0.Stufen)} (bewiesen: {Grenzen(phase1[0])})"));
        var frei = new List<Lauf>();
        var tausch = new List<(Lauf Lauf, double Gewinn)>();
        foreach (Lauf s in phase1.Skip(1))
        {
            Kostenkriterium k = s.Kriterium!.Value;
            if (s.Plan(ende1) is not { } plan)
            {
                Console.WriteLine($"  {s.Name,-14} kein Plan");
                continue;
            }

            Wertung w = Werten(ctx, plan);
            double gewinn = b0.Anzahl[(int)k] - w.Anzahl[(int)k];
            string urteil;
            if (gewinn <= 0)
            {
                urteil = "kein Gewinn";
            }
            else if (w.Stufen.Harte > b0.Stufen.Harte || w.Stufen.A > b0.Stufen.A)
            {
                urteil = "A schlechter";
            }
            else if (basis.A.Concat(basis.B).All(x => x == k || w.Anzahl[(int)x] <= b0.Anzahl[(int)x]))
            {
                // Frei: kein anderes Kriterium in A oder B wird schlechter (sonst ein Tausch, auch bei gleicher Summe B).
                urteil = "frei";
                frei.Add(s);
            }
            else
            {
                urteil = $"Tausch: {Preis(ctx, b0, w, k)}";
                tausch.Add((s, gewinn));
            }

            Console.WriteLine(string.Create(Deutsch, $"  {s.Name,-14} {Kurz(k),-6} {w.Anzahl[(int)k],4:F0} statt {b0.Anzahl[(int)k],4:F0}, Stufen {Text(w.Stufen),-14} (bewiesen: {Grenzen(s)}) {urteil}"));
        }

        // Phase 2: Automodus für die Basis (mit den freien Kriterien in A) und die Tausch-Szenarien.
        Stufeneinteilung e2 = frei.Aggregate(basis, (e, s) => e.Einstufen(s.Kriterium!.Value, Stufe.A)).Vervollstaendigt();

        // Mit einem freien Kriterium gelten die Grenzen seines Szenarios; mit mehreren sind sie unbekannt (HiGHS rechnet nebenher).
        Lauf? einzig = frei.Count switch { 0 => phase1[0], 1 => frei[0], _ => null };
        Lauf haupt = new(frei.Count == 0 ? "Basis" : $"Basis + {string.Join(" + ", frei.Select(s => Kurz(s.Kriterium!.Value)))}", e2, null, null)
        {
            Start = frei.Count == 0 ? basisplan : BesterPlan(ctx, phase1, e2, ende1),
            SchrankeA = einzig?.SchrankeA,
            SchrankeB = einzig?.SchrankeB,
        };
        List<Lauf> tauschlaeufe = [.. tausch.OrderByDescending(t => t.Gewinn).Take(TauschHoechstens).Select(t => new Lauf(t.Lauf.Name, t.Lauf.Einteilung, t.Lauf.Kriterium, null) { Start = t.Lauf.Plan(ende1), SchrankeA = t.Lauf.SchrankeA, SchrankeB = t.Lauf.SchrankeB })];
        Kostenkriterium[] herausforderung = [.. a.Herausfordern.Where(k => e2.C.Contains(k) && Stufeneinteilung.HatAnzahl(k))];
        int kerne = Math.Max(2, Environment.ProcessorCount / (1 + tauschlaeufe.Count + herausforderung.Length));
        Console.WriteLine();
        Console.WriteLine($"===== Phase 2: Automodus {a.Phase2} s ({haupt.Name}{string.Concat(tauschlaeufe.Select(t => ", " + t.Name))}; je {kerne} Rechen-Threads) =====");
        int beginn2 = (int)uhr.Elapsed.TotalSeconds;
        Prozesslauf hauptlauf = Starten(ctx, haupt, a.Phase2 + a.Phase3, kerne, beginn2);
        List<Prozesslauf> tauschprozesse = [.. tauschlaeufe.Select(t => Starten(ctx, t, a.Phase2 + a.Phase3, kerne, beginn2))];

        // Phase 3: Herausforderung. Damit sie so lange rechnet wie die Basis, beginnt jeder Lauf mit ihr beim selben Plan; nach Phase 2
        // sinkt seine weiche Grenze Schritt für Schritt (Vorlauf). Gelingt ein Schritt nicht, rechnet er mit der letzten erreichten
        // Grenze bis zum Ende weiter.
        var herausforderer = new List<(Lauf Lauf, Prozesslauf Prozess)>();
        foreach (Kostenkriterium k in herausforderung)
        {
            var lauf = new Lauf($"{Kurz(k)} senken", e2, k, null) { Start = haupt.Start, SchrankeA = haupt.SchrankeA, SchrankeB = haupt.SchrankeB, Herausfordern = true };
            herausforderer.Add((lauf, Starten(ctx, lauf, a.Phase2 + a.Phase3, kerne, beginn2)));
        }

        int ende2 = beginn2 + a.Phase2;
        if (hauptlauf.Zwischenplan(a.Phase2, TimeSpan.FromSeconds(a.Phase2 + 60)) is { } plan2)
        {
            haupt.Setzen(ende2, plan2);
            Console.WriteLine();
            Console.WriteLine(string.Create(Deutsch, $"===== Phase 3: Herausforderung {a.Phase3} s ({string.Join(", ", herausforderung.Select(Kurz))}; je Schritt {a.Schritt:P0} weniger; Basis nach Phase 2: {Text(Werten(ctx, plan2).Stufen)}) ====="));
        }

        foreach ((Lauf l, Prozesslauf p) in new[] { (haupt, hauptlauf) }.Concat(tauschlaeufe.Zip(tauschprozesse)).Concat(herausforderer))
        {
            p.Warten(l);
        }

        int ende3 = (int)uhr.Elapsed.TotalSeconds;
        foreach (Lauf t in tauschlaeufe)
        {
            if (t.Zwischen.GetValueOrDefault(a.Phase2) is { } z)
            {
                t.Setzen(ende2, z);
            }
        }

        // Bericht: je Lauf die Verstöße nach Phase 1, 2 und am Ende.
        Kostenkriterium[] spalten = [.. e2.A, .. basis.A.Concat(basis.B).Where(k => !e2.A.Contains(k)), .. herausforderung];
        spalten = [.. spalten.Distinct().Where(Stufeneinteilung.HatAnzahl)];
        Console.WriteLine();
        Console.WriteLine("Verstöße (Stufen nach der Einteilung der Staffel: harte Fehler · A · B · C-Anzahl)");
        Console.WriteLine($"Spalten: {string.Join(", ", spalten.Select(k => $"{Kurz(k)} = {k}"))}");
        using var csv = new StreamWriter(Path.Combine(ordner, "szenarien.csv"), append: false);
        csv.WriteLine("Lauf;Zeitpunkt;Sekunden;Harte;A;B;CAnzahl;" + string.Join(';', spalten.Select(Kurz)));
        List<Lauf> alle = [.. phase1, haupt, .. tauschlaeufe, .. herausforderer.Select(h => h.Lauf)];
        foreach ((string titel, int zeit) in new[] { ("nach Phase 1 (HiGHS)", ende1), ("nach Phase 2", ende2), ("am Ende", ende3) })
        {
            Console.WriteLine();
            Console.WriteLine(string.Create(Deutsch, $"{titel}, {zeit} s"));
            Console.WriteLine($"  {"Lauf",-24} {"Stufen",-14} {string.Join(" ", spalten.Select(k => Kurz(k).PadLeft(6)))}");
            foreach (Lauf l in alle)
            {
                // Am Ende zählt der Endplan jedes Laufs (Läufe der Herausforderung enden oft früher).
                if (l.Plan(zeit == ende3 ? Schluss : zeit) is not { } plan || (zeit > ende1 && phase1.Exists(p => ReferenceEquals(p, l))))
                {
                    continue;
                }

                Wertung w = Werten(ctx, plan);
                double[] je = [.. spalten.Select(k => w.Anzahl[(int)k])];
                Console.WriteLine(string.Create(Deutsch, $"  {l.Name,-24} {Text(w.Stufen),-14} {string.Join(" ", je.Select(z => z.ToString("F0", Deutsch).PadLeft(6)))}"));
                csv.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{l.Name};{titel};{zeit};{w.Stufen.Harte};{w.Stufen.A};{w.Stufen.B};{w.Stufen.CAnzahl};{string.Join(';', je.Select(z => z.ToString("F0", CultureInfo.InvariantCulture)))}"));
            }
        }

        // Übersicht: Basis, freie und Tausch-Kriterien, Herausforderungen mit Preis gegenüber der Basis am Ende.
        var zeilen = new List<string> { string.Empty, $"=== {staffel.Name} ({staffel.Mannschaften.Count} Mannschaften) ===" };
        Wertung? bEnde = haupt.Plan(Schluss) is { } he ? Werten(ctx, he) : null;
        zeilen.Add(string.Create(Deutsch, $"HiGHS nach {ende1} s: A ≥ {phase1[0].SchrankeA?.ToString(Deutsch) ?? "?"}, B ≥ {phase1[0].SchrankeB?.ToString(Deutsch) ?? "?"}; Plan {Text(b0.Stufen)}"));
        zeilen.Add($"Frei nach A: {(frei.Count == 0 ? "keins" : string.Join(", ", frei.Select(s => Kurz(s.Kriterium!.Value))))}");
        zeilen.Add($"Tausch: {(tausch.Count == 0 ? "keins" : string.Join(", ", tausch.Select(t => t.Lauf.Name)))}");
        zeilen.Add(bEnde is null ? $"{haupt.Name}: kein Plan" : $"{haupt.Name} am Ende: {Text(bEnde.Stufen)}, {string.Join(", ", herausforderung.Select(k => string.Create(Deutsch, $"{Kurz(k)} {bEnde.Anzahl[(int)k]:F0}")))}");
        foreach (Lauf t in tauschlaeufe)
        {
            if (bEnde is not null && t.Plan(Schluss) is { } tp)
            {
                Wertung w = Werten(ctx, tp);
                zeilen.Add(string.Create(Deutsch, $"  {t.Name,-22} {Kurz(t.Kriterium!.Value)} {w.Anzahl[(int)t.Kriterium.Value]:F0} statt {bEnde.Anzahl[(int)t.Kriterium.Value]:F0}; {Preis(ctx, bEnde, w, t.Kriterium.Value)}"));
            }
        }

        foreach ((Lauf l, Prozesslauf p) in herausforderer)
        {
            if (bEnde is not null && l.Plan(Schluss) is { } hp)
            {
                Wertung w = Werten(ctx, hp);
                Kostenkriterium k = l.Kriterium!.Value;
                zeilen.Add(string.Create(Deutsch, $"  {l.Name,-22} {w.Anzahl[(int)k]:F0} (Basis am Ende {bEnde.Anzahl[(int)k]:F0}); {Preis(ctx, bEnde, w, k)}"));
                zeilen.Add($"    Schritte: {p.Schritte()}");
            }
        }

        zeilen.Add(string.Create(Deutsch, $"Dauer: {ende3} s"));
        foreach (string z in zeilen)
        {
            Console.WriteLine(z);
        }

        return zeilen;
    }

    private static void Highs(Kontext ctx, List<Lauf> laeufe, Stopwatch uhr)
    {
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = laeufe.Count };
        Parallel.For(0, laeufe.Count, parallel, i =>
        {
            Lauf l = laeufe[i];
            Schrankenbericht bericht = Ligaschranke.Berechnen(
                ctx.Staffel,
                ctx.Optionen,
                new SchrankeBefehl.Highsschranke(),
                Ligaschranke.StandardZeitJeStufe,
                l.Einteilung,
                f =>
                {
                    if ((f.Plan ?? f.Zwischenbericht?.Plan) is { Count: > 0 } plan)
                    {
                        l.Setzen((int)uhr.Elapsed.TotalSeconds, plan);
                    }
                },
                aufhoeren: () => uhr.Elapsed.TotalSeconds >= ctx.Argumente.HighsSekunden,
                laufzeit: SchrankeBefehl.Laufzeit,
                mitVarianten: false,
                mitStufeC: false);
            if (bericht.Plan.Count > 0)
            {
                l.Setzen((int)uhr.Elapsed.TotalSeconds, bericht.Plan);
            }

            l.SchrankeA = bericht.SchrankeA;
            l.SchrankeB = bericht.SchrankeB;
            l.BewiesenA = bericht.SummeA?.Bewiesen == true;
            l.BewiesenB = bericht.SummeB?.Bewiesen == true;
            Melden(string.Create(Deutsch, $"{uhr.Elapsed.TotalSeconds,6:F0} s  HiGHS fertig: {l.Name} ({Grenzen(l)})"));
        });
    }

    private static Prozesslauf Starten(Kontext ctx, Lauf l, int sekunden, int kerne, int beginn)
    {
        string plan = Path.Combine(ctx.Ordner, Dateiname(l.Name) + ".xml");
        string? start = l.Start is { Count: > 0 } s ? PlanSchreiben(Path.Combine(ctx.Ordner, Dateiname(l.Name) + " start.xml"), s) : null;
        var argumente = new List<string>
        {
            "optimieren", ctx.Datei, "--leer", "--neuplanen", "--stufen", l.Einteilung.Text(), "--sekunden", sekunden.ToString(CultureInfo.InvariantCulture),
            "--kerne", kerne.ToString(CultureInfo.InvariantCulture), "--intervall", "30", "--plan", plan, "--zwischenplaene",
        };
        if (ctx.Argumente.Optionen is { } o)
        {
            argumente.AddRange(["--optionen", o]);
        }

        if (start is not null)
        {
            argumente.AddRange(["--start", start]);
        }

        // Grenzen aus HiGHS: Der Automodus rechnet sie nicht neu (mit Teilneuplanung, ohne Schranke nebenher).
        if (l.SchrankeA is not null || l.SchrankeB is not null)
        {
            argumente.AddRange(["--schranke", $"{l.SchrankeA?.ToString(CultureInfo.InvariantCulture) ?? "?"}:{l.SchrankeB?.ToString(CultureInfo.InvariantCulture) ?? "?"}"]);
        }
        else
        {
            argumente.Add("--nebenher");
        }

        if (l.Herausfordern && l.Kriterium is { } h)
        {
            argumente.AddRange(["--herausfordern", h.ToString(), "--vorlauf", ctx.Argumente.Phase2.ToString(CultureInfo.InvariantCulture), "--schritt", ctx.Argumente.Schritt.ToString(CultureInfo.InvariantCulture), "--schrittsekunden", ctx.Argumente.Schrittsekunden.ToString(CultureInfo.InvariantCulture)]);
        }

        if (l.Grenzwerte is not null)
        {
            argumente.AddRange(["--grenzen", l.Grenzwerte]);
        }

        return new Prozesslauf(ctx, l.Name, plan, argumente, beginn);
    }

    /// <summary>Was ein Plan gegenüber dem Vergleichsplan kostet: mehr Verstöße in A, B und den übrigen Kriterien mit Anzahl.</summary>
    private static string Preis(Kontext ctx, Wertung vergleich, Wertung w, Kostenkriterium ohne)
    {
        var teile = new List<string>();
        foreach (Kostenkriterium k in Enum.GetValues<Kostenkriterium>().Where(k => k != ohne && Stufeneinteilung.HatAnzahl(k)))
        {
            double d = w.Anzahl[(int)k] - vergleich.Anzahl[(int)k];
            if (Math.Abs(d) >= 1 && (ctx.Basis.StufeVon(k) != Stufe.C || ctx.Argumente.Herausfordern.Contains(k)))
            {
                teile.Add(string.Create(Deutsch, $"{Kurz(k)} {d:+0;-0}"));
            }
        }

        string stufen = string.Create(Deutsch, $"A {w.Stufen.A - vergleich.Stufen.A:+0;-0;±0}, B {w.Stufen.B - vergleich.Stufen.B:+0;-0;±0}, C-Anzahl {w.Stufen.CAnzahl - vergleich.Stufen.CAnzahl:+0;-0;±0}");
        return teile.Count == 0 ? stufen : $"{stufen} ({string.Join(", ", teile)})";
    }

    /// <summary>Der beste Plan der Läufe zu diesem Zeitpunkt, gezählt nach der Einteilung.</summary>
    private static IReadOnlyList<Spiel>? BesterPlan(Kontext ctx, IEnumerable<Lauf> laeufe, Stufeneinteilung e, int zeit) => laeufe
        .Select(l => l.Plan(zeit))
        .OfType<IReadOnlyList<Spiel>>()
        .OrderBy(p => Rang(e.Zaehlen(Referenzbewertung.Bewerten(ctx.Staffel with { BestehenderSpielplan = p }, ctx.Optionen))))
        .FirstOrDefault();

    private static (int Harte, int A, int B, double C) Rang(Stufenwert w) => (w.Harte, w.A, w.B, w.C);

    private static Wertung Werten(Kontext ctx, IReadOnlyList<Spiel> plan)
    {
        Planbewertung bewertung = Referenzbewertung.Bewerten(ctx.Staffel with { BestehenderSpielplan = plan }, ctx.Optionen);
        (double[] anzahl, _) = Stufeneinteilung.Anzahlen(bewertung);
        return new Wertung(ctx.Basis.Zaehlen(bewertung), anzahl);
    }

    private static string Grenzen(Lauf l) =>
        $"A ≥ {l.SchrankeA?.ToString(Deutsch) ?? "?"}{(l.BewiesenA ? " fertig" : string.Empty)}, B ≥ {l.SchrankeB?.ToString(Deutsch) ?? "?"}{(l.BewiesenB ? " fertig" : string.Empty)}";

    private static string PlanSchreiben(string pfad, IReadOnlyList<Spiel> plan)
    {
        GespeicherterPlanDatei.Speichern(pfad, plan.Select(s => new GespeichertesSpiel(s.Zeitpunkt, s.Heim, s.Gast)));
        return pfad;
    }

    private static string Dateiname(string name) => name.Replace(" + ", "+", StringComparison.Ordinal).Replace(" ≤ ", " bis ", StringComparison.Ordinal).Replace(' ', '_');

    private static string Text(Stufenwert w) => string.Create(Deutsch, $"{w.Harte}·{w.A}·{w.B}·{w.CAnzahl}");

    private static void Melden(string zeile)
    {
        lock (Ausgabe)
        {
            Console.WriteLine(zeile);
        }
    }

    /// <summary>Kurzname für die Tabelle (höchstens 6 Zeichen).</summary>
    private static string Kurz(Kostenkriterium k) => k switch
    {
        Kostenkriterium.VereinsinterneSpieleAmAnfang => "Verein",
        Kostenkriterium.Hallenbelegung => "Halle",
        Kostenkriterium.Pflichtspieltage => "Pflich",
        Kostenkriterium.Auswaertskoppel => "AKopp",
        Kostenkriterium.ParalleleSpiele => "Paral",
        Kostenkriterium.Heimkoppel => "HKopp",
        Kostenkriterium.HeimkoppelWennMoeglich => "HKwm",
        Kostenkriterium.Sperrtermine => "Sperr",
        Kostenkriterium.SperrtermineViele => "SperrV",
        Kostenkriterium.WechselSerie => "Serie",
        Kostenkriterium.Ausweichtermine => "Ausw",
        Kostenkriterium.DreiTageAbstand => "3Tage",
        Kostenkriterium.ZweiSpieleProWoche => "2Woche",
        Kostenkriterium.WechselHeimAuswaerts => "Wechs",
        Kostenkriterium.UngleichHeimAuswaerts => "Ungl",
        Kostenkriterium.AbstandHeimAuswaerts => "Abst",
        Kostenkriterium.SechzigKilometerRegel => "60km",
        Kostenkriterium.GleicheHeimtermine => "GlHeim",
        Kostenkriterium.Spielverteilung => "Vert",
        _ => k.ToString()[..Math.Min(6, k.ToString().Length)],
    };

    /// <summary>Ein Lauf der Messung: HiGHS (Phase 1) oder Automodus (Phase 2 und 3), mit seinen Plänen über die Zeit.</summary>
    /// <param name="Name">Sein Name.</param>
    /// <param name="Einteilung">Seine Einteilung.</param>
    /// <param name="Kriterium">Das Kriterium des Szenarios (nach A oder herausgefordert), sonst <c>null</c>.</param>
    /// <param name="Grenzwerte">Grenzen je Kriterium als Text, oder <c>null</c>.</param>
    private sealed record Lauf(string Name, Stufeneinteilung Einteilung, Kostenkriterium? Kriterium, string? Grenzwerte)
    {
        private readonly SortedList<int, IReadOnlyList<Spiel>> plaene = [];

        public IReadOnlyList<Spiel>? Start { get; init; }

        /// <summary>Holt einen Wert, der angibt, ob der Lauf das Kriterium mit sinkender weicher Grenze herausfordert.</summary>
        public bool Herausfordern { get; init; }

        public int? SchrankeA { get; set; }

        public int? SchrankeB { get; set; }

        public bool BewiesenA { get; set; }

        public bool BewiesenB { get; set; }

        /// <summary>Holt die Zwischenpläne des Automodus je Sekunde seit dem Start des Laufs.</summary>
        public Dictionary<int, IReadOnlyList<Spiel>> Zwischen { get; } = [];

        public void Setzen(int zeit, IReadOnlyList<Spiel> plan)
        {
            lock (plaene)
            {
                plaene[zeit] = plan;
            }
        }

        /// <summary>Der letzte Plan bis zu diesem Zeitpunkt (Sekunden seit Beginn der Messung).</summary>
        public IReadOnlyList<Spiel>? Plan(int zeit)
        {
            lock (plaene)
            {
                return plaene.LastOrDefault(e => e.Key <= zeit).Value;
            }
        }
    }

    /// <summary>Die Wertung eines Plans: Stufen nach der Einteilung der Staffel und Anzahl je Kriterium.</summary>
    /// <param name="Stufen">Stufen nach der Basis.</param>
    /// <param name="Anzahl">Anzahl der Verstöße je Kriterium.</param>
    private sealed record Wertung(Stufenwert Stufen, double[] Anzahl);

    /// <summary>Gemeinsame Angaben der Messung einer Staffel.</summary>
    /// <param name="Argumente">Die Argumente.</param>
    /// <param name="Datei">Die click-TT-Datei.</param>
    /// <param name="Staffel">Die Staffel (ohne bestehenden Plan).</param>
    /// <param name="Optionen">Die Optionen.</param>
    /// <param name="Basis">Die Einteilung der Staffel.</param>
    /// <param name="Ordner">Der Ergebnisordner der Staffel.</param>
    private sealed record Kontext(Argumente Argumente, string Datei, Staffel Staffel, Berechnungsoptionen Optionen, Stufeneinteilung Basis, string Ordner);

    /// <summary>Ein Lauf von <c>andigen optimieren</c> als eigener Prozess in einem eigenen Thread.</summary>
    private sealed class Prozesslauf
    {
        private readonly Thread faden;
        private readonly string plan;
        private readonly int beginn;
        private readonly Kontext ctx;
        private bool ok;
        private string ausgabe = string.Empty;

        public Prozesslauf(Kontext ctx, string name, string plan, List<string> argumente, int beginn)
        {
            this.ctx = ctx;
            this.plan = plan;
            this.beginn = beginn;
            faden = new Thread(() => ok = Rechnen(name, argumente)) { IsBackground = true };
            faden.Start();
        }

        /// <summary>Wartet auf den Zwischenplan nach so vielen Sekunden seit dem Start des Laufs.</summary>
        public IReadOnlyList<Spiel>? Zwischenplan(int sekunden, TimeSpan hoechstens)
        {
            string pfad = OptimierenBefehl.Zwischenplanpfad(plan, sekunden);
            var uhr = Stopwatch.StartNew();
            while (!File.Exists(pfad) && uhr.Elapsed < hoechstens && faden.IsAlive)
            {
                Thread.Sleep(500);
            }

            Thread.Sleep(500);
            return File.Exists(pfad) ? BewertenBefehl.PlanLaden(ctx.Staffel, pfad) : null;
        }

        /// <summary>Die Schritte der Herausforderung aus der Ausgabe von <c>optimieren</c>, z. B. „48 → 45 (12 s) → 42 (8 s) → 39 nicht“.</summary>
        public string Schritte()
        {
            var teile = new List<string>();
            foreach (string zeile in ausgabe.Split('\n').Select(z => z.Trim()).Where(z => z.StartsWith("Herausforderung: ", StringComparison.Ordinal)))
            {
                string[] w = zeile.Split(' ');
                if (zeile.Contains(" beginnt bei ", StringComparison.Ordinal))
                {
                    teile.Add(w[4].TrimEnd(','));
                }
                else if (zeile.Contains(" nicht erreicht", StringComparison.Ordinal))
                {
                    teile.Add($"{w[3]} nicht");
                }
                else if (zeile.Contains(" erreicht (", StringComparison.Ordinal))
                {
                    teile.Add($"{w[3]} ({w[7]} s)");
                }
            }

            return teile.Count == 0 ? "-" : string.Join(" → ", teile);
        }

        /// <summary>Wartet auf das Ende und trägt Zwischenpläne und Endplan in den Lauf ein.</summary>
        public void Warten(Lauf l)
        {
            faden.Join();
            foreach (int p in OptimierenBefehl.Verlaufspunkte)
            {
                string pfad = OptimierenBefehl.Zwischenplanpfad(plan, p);
                if (File.Exists(pfad) && BewertenBefehl.PlanLaden(ctx.Staffel, pfad) is { } z)
                {
                    l.Zwischen[p] = z;
                    l.Setzen(beginn + p, z);
                }
            }

            if (ok && BewertenBefehl.PlanLaden(ctx.Staffel, plan) is { } ende)
            {
                l.Setzen(Schluss, ende);
            }
        }

        private bool Rechnen(string name, List<string> argumente)
        {
            var info = new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            foreach (string arg in argumente)
            {
                info.ArgumentList.Add(arg);
            }

            using Process prozess = Process.Start(info) ?? throw new InvalidOperationException("Der Lauf ließ sich nicht starten.");
            var fehler = new System.Text.StringBuilder();
            prozess.ErrorDataReceived += (_, e) =>
            {
                lock (fehler)
                {
                    fehler.AppendLine(e.Data);
                }
            };
            prozess.BeginErrorReadLine();
            string aus = prozess.StandardOutput.ReadToEnd();
            prozess.WaitForExit();
            ausgabe = aus;
            string log = Path.Combine(Path.GetDirectoryName(plan)!, Path.GetFileNameWithoutExtension(plan) + ".log");
            lock (fehler)
            {
                File.WriteAllText(log, aus + fehler);
            }

            bool gelungen = prozess.ExitCode == 0 && File.Exists(plan);
            Melden($"Automodus {(gelungen ? "fertig" : $"FEHLGESCHLAGEN (Exitcode {prozess.ExitCode}, siehe {log})")}: {name}");
            return gelungen;
        }
    }

    /// <summary>Die Argumente.</summary>
    private sealed class Argumente
    {
        public List<string> Eingaben { get; } = [];

        public string[] Nur { get; private set; } = [];

        public string? Optionen { get; private set; } = "programm";

        public int HighsSekunden { get; private set; } = 150;

        public int Phase2 { get; private set; } = 90;

        public int Phase3 { get; private set; } = 180;

        public double Schritt { get; private set; } = 0.05;

        public int Schrittsekunden { get; private set; } = 45;

        public Kostenkriterium[] Herausfordern { get; private set; } = StandardHerausforderung;

        public string? Ordner { get; private set; }

        public static Argumente? Lesen(IReadOnlyList<string> args)
        {
            var a = new Argumente();
            var werte = new Queue<string>(args);
            while (werte.Count > 0)
            {
                string arg = werte.Dequeue();
                if (!arg.StartsWith("--", StringComparison.Ordinal))
                {
                    a.Eingaben.Add(arg);
                }
                else if (!werte.TryDequeue(out string? wert) || !a.Setzen(arg, wert))
                {
                    return null;
                }
            }

            return a.Eingaben.Count > 0 && OptimierenBefehl.Verlaufspunkte.Contains(a.Phase2) ? a : null;
        }

        private bool Setzen(string name, string wert)
        {
            bool zahl = int.TryParse(wert, CultureInfo.InvariantCulture, out int n);
            switch (name)
            {
                case "--nur":
                    Nur = wert.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    return true;
                case "--optionen":
                    Optionen = wert;
                    return true;
                case "--highs" when zahl && n >= 20:
                    HighsSekunden = n;
                    return true;
                case "--phase2" when zahl && n >= 30:
                    Phase2 = n;
                    return true;
                case "--phase3" when zahl && n >= 30:
                    Phase3 = n;
                    return true;
                case "--schritt" when double.TryParse(wert, CultureInfo.InvariantCulture, out double x) && x is > 0 and < 1:
                    Schritt = x;
                    return true;
                case "--schrittsekunden" when zahl && n >= 5:
                    Schrittsekunden = n;
                    return true;
                case "--herausfordern":
                    Kostenkriterium[] liste = [.. wert.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(t => Enum.TryParse(t, out Kostenkriterium k) ? k : (Kostenkriterium)(-1))];
                    Herausfordern = liste;
                    return liste.All(Enum.IsDefined);
                case "--ordner":
                    Ordner = wert;
                    return true;
                default:
                    return false;
            }
        }
    }
}
