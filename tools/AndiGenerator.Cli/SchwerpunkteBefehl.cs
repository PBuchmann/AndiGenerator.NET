// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Text;
using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Cli;

/// <summary>
/// <c>andigen schwerpunkte</c> (Peter, 16.12.2026): rechnet wie der künftige normale Modus je Staffel die Pläne zur Wahl
/// (<see cref="Schwerpunktsuche"/>) und schreibt, welche Schwerpunkte bleiben, welche wann wegfallen und mit welchen Kennzahlen.
/// </summary>
internal static class SchwerpunkteBefehl
{
    public const string Hilfe = """
        Aufruf: andigen schwerpunkte <click-TT-Dateien oder Ordner …> [Optionen]
          --minuten N         Rechenzeit bis zur Rückfrage (Standard 10, wie der normale Modus)
          --wiederholungen N  Läufe je Staffel (Standard 2)
          --kerne N           so tun, als hätte der Rechner nur N Kerne (die Schwerpunkte teilen sie sich)
          --ziel ORDNER       Ausgabe (Standard: Unterordner „schwerpunkte“ neben der ersten Datei)
          --ausgabe DATEI     Bildschirmausgabe zusätzlich in diese Datei schreiben
        Je Staffel erst der Grundplan (Einteilung der Staffel, alle Kerne), dann von ihm aus alle Schwerpunkte gleichzeitig
        (die Pflicht bleibt überall allein in A): Wünsche der Vereine zuerst, wenige Doppelbelastungen, ausgewogen,
        keine langen Serien (nur Wechsel im Fenster), Heim und Auswärts im Wechsel. Ein Schwerpunkt endet, wenn ein anderer Plan
        eine Minute lang alles erreicht (frühestens 2 Minuten nach dem Grundplan) oder wenn er 2 Minuten nicht besser wurde. Kennzahlen nach
        der voreingestellten Einteilung: Pflicht, Wünsche, Wechsel (mit langen Serien), Doppelbelastungen (3 Tage + 2/Woche).
        Ergebnis: schwerpunkte.csv (je Lauf und Schwerpunkt eine Zeile), zusammenfassung.txt und je Plan eine CSV.
        """;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Führt den Befehl aus.</summary>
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
        using StreamWriter? ausgabe = werte.TryGetValue("--ausgabe", out string? pfad) ? new StreamWriter(pfad, false, Encoding.UTF8) { AutoFlush = true } : null;
        if (ausgabe is not null)
        {
            Console.SetOut(new DoppelSchreiber(konsole, ausgabe));
        }

        try
        {
            using var wach = Energiesparen.Verhindern();
            return Rechnen(dateien, werte);
        }
        finally
        {
            Console.SetOut(konsole);
        }
    }

    private static int Rechnen(List<string> dateien, Dictionary<string, string> werte)
    {
        int minuten = int.Parse(werte.GetValueOrDefault("--minuten", "10"), CultureInfo.InvariantCulture);
        int wiederholungen = int.Parse(werte.GetValueOrDefault("--wiederholungen", "2"), CultureInfo.InvariantCulture);
        int? kerne = werte.TryGetValue("--kerne", out string? k) ? int.Parse(k, CultureInfo.InvariantCulture) : null;
        string ziel = werte.GetValueOrDefault("--ziel") ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dateien[0]))!, "schwerpunkte");
        Directory.CreateDirectory(ziel);
        var staffeln = dateien
            .Select(d => (Name: Path.GetFileNameWithoutExtension(d), Staffel: OptimierenBefehl.StaffelLaden(d, leer: true) with { Kriterienstufen = string.Empty }))
            .ToList();
        Console.WriteLine(string.Create(Deutsch, $"{staffeln.Count * wiederholungen} Läufe, je höchstens {minuten} min (oft früher fertig). Ausgabe: {ziel}"));

        string csv = Path.Combine(ziel, "schwerpunkte.csv");
        File.WriteAllText(csv, Zeile.Kopf + Environment.NewLine, Encoding.UTF8);
        var zeilen = new List<Zeile>();
        int nummer = 0;
        for (int w = 1; w <= wiederholungen; w++)
        {
            foreach ((string name, Staffel staffel) in staffeln)
            {
                nummer++;
                Console.WriteLine();
                Console.WriteLine($"[{nummer}/{staffeln.Count * wiederholungen}] {DateTime.Now:HH:mm} {name} · Lauf {w} · {string.Join(", ", Schwerpunkte.ZumVergleichen.Select(Schwerpunkte.Name))}");
                foreach (Zeile z in Staffelrechnen(name, staffel, w, TimeSpan.FromMinutes(minuten), ziel, kerne))
                {
                    zeilen.Add(z);
                    File.AppendAllText(csv, z.Text() + Environment.NewLine, Encoding.UTF8);
                }
            }
        }

        string zusammenfassung = Zusammenfassen(zeilen);
        File.WriteAllText(Path.Combine(ziel, "zusammenfassung.txt"), zusammenfassung, Encoding.UTF8);
        Console.WriteLine();
        Console.WriteLine(zusammenfassung);
        return 0;
    }

    private static List<Zeile> Staffelrechnen(string name, Staffel staffel, int lauf, TimeSpan dauer, string ziel, int? kerne)
    {
        var ende = new Dictionary<Schwerpunkt, (TimeSpan Zeit, Schwerpunktzustand Zustand)>();
        var zeiten = Schwerpunktzeiten.Standard with { Rueckfrage = dauer, Kerne = kerne };
        Schwerpunktstand st;
        using (var suche = Schwerpunktsuche.Starten(staffel, Berechnungsoptionen.Standard, zeiten, Schwerpunkte.ZumVergleichen))
        {
            int gemeldet = -1;
            while (true)
            {
                Thread.Sleep(2000);
                st = suche.Stand();
                foreach (Schwerpunktlauf l in st.Laeufe.Where(l => l.Zustand is Schwerpunktzustand.Ueberholt or Schwerpunktzustand.Ausgereizt && !ende.ContainsKey(l.Schwerpunkt)))
                {
                    ende[l.Schwerpunkt] = (st.Zeit, l.Zustand);
                    string wie = l.WieBei is { } b ? $" (wie „{Schwerpunkte.Name(b)}“)" : string.Empty;
                    Console.WriteLine(string.Create(Deutsch, $"  {st.Zeit.TotalSeconds:0}s {Schwerpunkte.Name(l.Schwerpunkt)}: {l.Zustand}{wie} – {Kurz(l.Merkmale)}"));
                }

                int minute = (int)st.Zeit.TotalMinutes;
                if (minute != gemeldet)
                {
                    gemeldet = minute;
                    Console.WriteLine(string.Create(Deutsch, $"  {minute} min: {string.Join(" | ", st.Laeufe.Where(l => l.Zustand is Schwerpunktzustand.Rechnet).Select(l => $"{Schwerpunkte.Name(l.Schwerpunkt)} {Kurz(l.Merkmale)}"))}"));
                }

                if (st.Angehalten || st.Fertig)
                {
                    break;
                }
            }

            suche.Beenden();
            st = suche.Stand();
        }

        Console.WriteLine(string.Create(Deutsch, $"  Ende nach {st.Zeit.TotalMinutes:0.0} min ({(st.Fertig ? "alle fertig" : "Rückfrage")}); zur Wahl: {string.Join(", ", st.Auswahl.Where(a => a.Bleibt).Select(a => Schwerpunkte.Name(a.Schwerpunkt)))}"));
        var zeilen = new List<Zeile>();
        foreach (Schwerpunktlauf l in st.Laeufe)
        {
            Planwahl? wahl = st.Auswahl.FirstOrDefault(a => a.Schwerpunkt == l.Schwerpunkt);
            bool bleibt = wahl?.Bleibt == true;
            Schwerpunkt? wie = wahl?.WieBei;
            (TimeSpan zeit, Schwerpunktzustand zustand) = ende.TryGetValue(l.Schwerpunkt, out var x) ? x : (st.Zeit, l.Zustand);
            Planmerkmale? m = l.Merkmale;
            IReadOnlyDictionary<Kostenkriterium, int> je = m?.Anzahl ?? new Dictionary<Kostenkriterium, int>();
            if (l.Plan.Count > 0)
            {
                PlanSchreiben(Path.Combine(ziel, $"{name}_{l.Schwerpunkt}_{lauf}.csv"), l.Plan);
            }

            Console.WriteLine($"  {(bleibt ? "✓" : " ")} {Schwerpunkte.Name(l.Schwerpunkt),-30} {Kurz(m)}{(wie is { } w ? $" · wie „{Schwerpunkte.Name(w)}“" : string.Empty)}");
            zeilen.Add(new Zeile(
                name,
                lauf,
                l.Schwerpunkt,
                bleibt,
                wie,
                zustand,
                zeit,
                m?.Pflicht ?? -1,
                m?.Wuensche ?? -1,
                m?.Wechsel ?? -1,
                je.GetValueOrDefault(Kostenkriterium.WechselSerie),
                m?.Doppelbelastungen ?? -1,
                je.GetValueOrDefault(Kostenkriterium.UngleichHeimAuswaerts),
                je.GetValueOrDefault(Kostenkriterium.ParalleleSpiele),
                je.GetValueOrDefault(Kostenkriterium.Auswaertskoppel)));
        }

        return zeilen;
    }

    private static string Kurz(Planmerkmale? m) =>
        m is null ? "noch kein Plan" : string.Create(Deutsch, $"P {m.Pflicht} · W {m.Wuensche} · H/A {m.Wechsel} · 3T {m.Anzahl.GetValueOrDefault(Kostenkriterium.DreiTageAbstand)} · 2W {m.Anzahl.GetValueOrDefault(Kostenkriterium.ZweiSpieleProWoche)}");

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

    private static string Zusammenfassen(List<Zeile> zeilen)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Je Staffel und Schwerpunkt: Mittel [bester … schlechtester Lauf], „zur Wahl“: wie oft er am Ende angeboten wurde.");
        foreach (IGrouping<string, Zeile> staffel in zeilen.GroupBy(z => z.Staffel))
        {
            sb.AppendLine();
            sb.AppendLine(staffel.Key);
            sb.AppendLine(Deutsch, $"  {"Schwerpunkt",-30} {"zur Wahl",-9} {"Pflicht",-13} {"Wünsche",-15} {"H/A-Wechsel",-16} {"Serien",-13} {"Doppelbel.",-13} {"Ungleich",-13} {"Ende (min)",-12}");
            foreach (IGrouping<Schwerpunkt, Zeile> s in staffel.GroupBy(z => z.Schwerpunkt))
            {
                string Spalte(Func<Zeile, int> f, int breite) =>
                    string.Create(Deutsch, $"{s.Average(f):0.0} [{s.Min(f)}…{s.Max(f)}]").PadRight(breite);
                sb.AppendLine(Deutsch, $"  {Schwerpunkte.Name(s.Key),-30} {$"{s.Count(z => z.Bleibt)}/{s.Count()}",-9} {Spalte(z => z.Pflicht, 13)} {Spalte(z => z.Wuensche, 15)} {Spalte(z => z.Wechsel, 16)} {Spalte(z => z.Serien, 13)} {Spalte(z => z.Doppel, 13)} {Spalte(z => z.Ungleich, 13)} {s.Average(z => z.Ende.TotalMinutes):0.0}");
            }
        }

        return sb.ToString();
    }

    /// <summary>Ein Schwerpunkt eines Laufs.</summary>
    private sealed record Zeile(string Staffel, int Lauf, Schwerpunkt Schwerpunkt, bool Bleibt, Schwerpunkt? WieBei, Schwerpunktzustand Zustand, TimeSpan Ende, int Pflicht, int Wuensche, int Wechsel, int Serien, int Doppel, int Ungleich, int Parallele, int Auswaertskoppel)
    {
        public const string Kopf = "Staffel;Lauf;Schwerpunkt;ZurWahl;WieBei;Zustand;EndeMin;Pflicht;Wünsche;Wechsel;Serien;Doppelbelastungen;Ungleich;Parallele;Auswärtskoppel";

        public string Text() => string.Join(
            ';',
            Staffel,
            Lauf,
            Schwerpunkt,
            Bleibt ? "ja" : "nein",
            WieBei?.ToString() ?? string.Empty,
            Zustand,
            Ende.TotalMinutes.ToString("0.0", CultureInfo.InvariantCulture),
            Pflicht,
            Wuensche,
            Wechsel,
            Serien,
            Doppel,
            Ungleich,
            Parallele,
            Auswaertskoppel);
    }
}
