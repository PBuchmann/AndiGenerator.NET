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

namespace AndiGenerator.Cli;

/// <summary>
/// <c>andigen szenarien</c> – Versuch (Peter, 08.11.2026): Überblick, welche B-Kriterien man zusätzlich nach A nehmen kann. Je
/// Szenario zwei Schritte mit HiGHS: erst Stufe A beweisen und einen Plan suchen (die Einteilung selbst, dann je B-Kriterium
/// A + Kriterium), dann auf dem festgehaltenen A die übrigen B-Kriterien beweisen und optimieren. Alle Szenarien rechnen
/// gleichzeitig, ohne Varianten und ohne Stufe C; am Ende steht der Vergleich.
/// </summary>
internal static class SzenarienBefehl
{
    public const string Hilfe = """
        Aufruf: andigen szenarien <click-TT-Exportdatei.xml> [Optionen]
          --optionen WAS     "programm" (Standard): Optionen aus dem Staffelordner von AndiGenerator.NET wie im Programm;
                             "auto": Staffelordner des Originals; sonst eine Optionsdatei (.options)
          --stufen TEXT      Einteilung, z. B. "A:Hallenbelegung;B:Sperrtermine" (Standard: die der Staffel wie im Programm)
        Je Szenario zwei Schritte mit HiGHS: erst Stufe A beweisen und einen Plan suchen (die Einteilung, dann je B-Kriterium
        A + Kriterium), dann auf dem festgehaltenen A die übrigen B-Kriterien beweisen und optimieren. Alle Szenarien rechnen
        gleichzeitig, ohne Varianten und ohne Stufe C. Zeitgrenze je Schritt wie im Programm: mindestens 20 s, weiter solange
        HiGHS vorankommt, höchstens 3 min.
        Eine .modifications-Datei neben der XML-Datei wird berücksichtigt (wie im Programm).
        """;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private static readonly Lock Ausgabe = new();

    public static int Ausfuehren(IReadOnlyList<string> args)
    {
        string? datei = null;
        string optionenAngabe = "programm";
        Stufeneinteilung? stufen = null;
        var werte = new Queue<string>(args);
        while (werte.Count > 0)
        {
            string arg = werte.Dequeue();
            if (arg == "--optionen" && werte.Count > 0)
            {
                optionenAngabe = werte.Dequeue();
            }
            else if (arg == "--stufen" && werte.Count > 0 && Stufeneinteilung.Lesen(werte.Peek()) is Stufeneinteilung e)
            {
                stufen = e;
                werte.Dequeue();
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal) || datei is not null)
            {
                Console.WriteLine(Hilfe);
                return 1;
            }
            else
            {
                datei = arg;
            }
        }

        if (datei is null)
        {
            Console.WriteLine(Hilfe);
            return 1;
        }

        if (!HighsLoeser.Verfuegbar)
        {
            Console.Error.WriteLine("HiGHS ist auf diesem Rechner nicht verfügbar.");
            return 2;
        }

        Staffel staffel = OptimierenBefehl.StaffelLaden(datei, leer: false);
        (Berechnungsoptionen optionen, string herkunft) = OptimierenBefehl.OptionenLaden(optionenAngabe, staffel);
        Stufeneinteilung basis = (stufen ?? Stufeneinteilung.AusText(staffel.Kriterienstufen)).Vervollstaendigt();
        Console.WriteLine($"Staffel:      {staffel.Name} ({staffel.Mannschaften.Count} Mannschaften, {staffel.VorgegebeneSpiele.Count} Vorgabespiele)");
        Console.WriteLine($"Optionen:     {herkunft}");
        Console.WriteLine($"Einteilung:   A: {string.Join(", ", basis.A)}");
        Console.WriteLine($"              B: {string.Join(", ", basis.B)}");
        Console.WriteLine();

        var szenarien = new List<(string Name, Stufeneinteilung Einteilung)> { ("A", basis) };
        szenarien.AddRange(basis.B.Select(k => ($"A + {k}", basis.Einstufen(k, Stufe.A).Vervollstaendigt())));
        Console.WriteLine($"{szenarien.Count} Szenarien rechnen gleichzeitig …");

        var uhr = Stopwatch.StartNew();
        var ergebnisse = new (Schrankenbericht Bericht, double Sekunden)[szenarien.Count];
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = szenarien.Count };
        Parallel.For(0, szenarien.Count, parallel, i =>
        {
            var eigene = Stopwatch.StartNew();
            Schrankenbericht bericht = Ligaschranke.Berechnen(staffel, optionen, new SchrankeBefehl.Highsschranke(), Ligaschranke.StandardZeitJeStufe, szenarien[i].Einteilung, laufzeit: SchrankeBefehl.Laufzeit, mitVarianten: false, mitStufeC: false);
            ergebnisse[i] = (bericht, eigene.Elapsed.TotalSeconds);
            lock (Ausgabe)
            {
                Console.WriteLine(string.Create(Deutsch, $"{uhr.Elapsed.TotalSeconds,6:F0} s  fertig: {szenarien[i].Name}"));
            }
        });

        Console.WriteLine();
        Console.WriteLine("Szenario                        Stufe A (A')        übrige B             Zeit");
        for (int i = 0; i < szenarien.Count; i++)
        {
            Schrankenbericht b = ergebnisse[i].Bericht;
            Console.WriteLine(string.Create(Deutsch, $"{szenarien[i].Name,-31} {Grenze(b.SummeA),-19} {Grenze(b.SummeB),-19} {ergebnisse[i].Sekunden,5:F0} s"));
        }

        // Je Szenario die echten Verstöße seines Plans je Kriterium (Bewertung wie im Programm), zum Vergleich in der Reihenfolge der
        // Einteilung, dazu die Summe aller A- und B-Kriterien.
        Kostenkriterium[] kriterien = [.. basis.A, .. basis.B];
        Console.WriteLine();
        Console.WriteLine("Verstöße im Plan des Szenarios (A und B der Einteilung):");
        Console.WriteLine($"{"Szenario",-31} {string.Join(" ", kriterien.Select(k => Kurz(k).PadLeft(6)))}  {"A+B",5}");
        for (int i = 0; i < szenarien.Count; i++)
        {
            Schrankenbericht b = ergebnisse[i].Bericht;
            if (b.Plan.Count == 0)
            {
                Console.WriteLine($"{szenarien[i].Name,-31} kein Plan");
                continue;
            }

            Planbewertung bewertung = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = b.Plan }, optionen);
            (double[] anzahl, _) = Stufeneinteilung.Anzahlen(bewertung);
            int[] je = [.. kriterien.Select(k => (int)Math.Round(anzahl[(int)k]))];
            int harte = basis.Zaehlen(bewertung).Harte;
            Console.WriteLine(string.Create(Deutsch, $"{szenarien[i].Name,-31} {string.Join(" ", je.Select(z => z.ToString(Deutsch).PadLeft(6)))}  {je.Sum(),5}{(harte > 0 ? $"  (harte Fehler {harte})" : string.Empty)}"));
        }

        Console.WriteLine();
        Console.WriteLine("Spalten: " + string.Join(", ", kriterien.Select(k => $"{Kurz(k)} = {k}")));
        foreach ((string name, (Schrankenbericht b, _)) in szenarien.Select(s => s.Name).Zip(ergebnisse))
        {
            foreach (string hinweis in b.Hinweise.Where(h => !h.StartsWith("Feinschliff", StringComparison.Ordinal) && !h.StartsWith("Startplan", StringComparison.Ordinal)))
            {
                Console.WriteLine($"Hinweis {name}: {hinweis}");
            }
        }

        Console.WriteLine(string.Create(Deutsch, $"Dauer insgesamt: {uhr.Elapsed.TotalSeconds:F0} s"));
        return 0;
    }

    /// <summary>„7 bewiesen“, „11 bis 18“ (Grenze bis bester Plan) oder „-“.</summary>
    private static string Grenze(Schrankenstufe? s) => s switch
    {
        null => "-",
        { Bewiesen: true } => $"{s.Schranke} bewiesen",
        { Gefunden: int g } => $"{s.Schranke} bis {g}",
        _ => $"≥ {s.Schranke}, kein Plan",
    };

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
        Kostenkriterium.Ausweichtermine => "Ausw",
        _ => k.ToString()[..Math.Min(6, k.ToString().Length)],
    };
}
