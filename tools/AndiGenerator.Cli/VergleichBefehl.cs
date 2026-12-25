// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Text;
using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Cli;

/// <summary>
/// <c>andigen vergleich</c> (Peter, 24.12.2026): rechnet „Wünsche der Vereine zuerst“ mit dem Profil eines Verbands je Suche
/// (<see cref="Suchversuch"/>) und Vorrang (<see cref="Vorgabenvorrang"/>) nacheinander und stellt die Pläne nebeneinander, dazu je Plan eine click-TT-Datei.
/// </summary>
internal static class VergleichBefehl
{
    private const string Hilfe = """
        Aufruf: andigen vergleich <click-TT-Dateien …> [Optionen]
          --verband KENNUNG   Profil: rttvr, bttv, battv, dttb, httv oder ttvwh (Standard dttb)
          --vorrang LISTE     Varianten mit Komma: gleich, serien, abstand (Standard gleich)
          --suche LISTE       Suche mit Komma: alt, alles oder Teile mit Pluszeichen: zuege, locker, loeser, gerecht (Standard alt,alles)
          --minuten N         Rechenzeit je Lauf höchstens (Standard 8)
          --wiederholungen N  Läufe je Variante (Standard 2)
          --ziel ORDNER       Ausgabe (Standard: Unterordner „vergleich“ neben der ersten Datei)
          --ausgabe DATEI     Bildschirmausgabe zusätzlich in diese Datei schreiben
        Alle Kerne rechnen immer an einem Plan. Ergebnis: vergleich.txt und je Lauf der Plan als click-TT-Datei (.xml).
        """;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private static readonly (string Name, Kostenkriterium Kriterium)[] Zeilen =
    [
        ("Auswärtskoppel offen", Kostenkriterium.Auswaertskoppel),
        ("Heimkoppel wenn möglich offen", Kostenkriterium.HeimkoppelWennMoeglich),
        ("Ungleich Heim/Auswärts", Kostenkriterium.UngleichHeimAuswaerts),
        ("Mindestabstand", Kostenkriterium.DreiTageAbstand),
        ("Lange Serien", Kostenkriterium.WechselSerie),
        ("Heim-/Auswärtswechsel", Kostenkriterium.WechselFenster),
        ("Lange Spielpausen (Tage)", Kostenkriterium.Spielverteilung),
        ("Abstand Hin-/Rückspiel", Kostenkriterium.AbstandHeimAuswaerts),
    ];

    /// <summary>Führt den Befehl aus.</summary>
    /// <param name="args">Die Argumente nach dem Befehl.</param>
    /// <returns>0, wenn alle Läufe gerechnet wurden.</returns>
    public static int Ausfuehren(IReadOnlyList<string> args)
    {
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

        string kennung = werte.GetValueOrDefault("--verband", "dttb");
        Verband? verband = Verband.Alle.FirstOrDefault(v => v.Kennung.Equals(kennung, StringComparison.OrdinalIgnoreCase));
        List<Vorgabenvorrang>? varianten = Varianten(werte.GetValueOrDefault("--vorrang", "gleich"));
        string[] suchen = werte.GetValueOrDefault("--suche", "alt,alles").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (verband is null || suchen.Length == 0 || !Array.TrueForAll(suchen, Suchversuch.Waehlen) || varianten is null || dateien.Count == 0 || dateien.Exists(d => !File.Exists(d)))
        {
            Console.WriteLine(Hilfe);
            return 2;
        }

        TextWriter konsole = Console.Out;
        using StreamWriter? ausgabe = werte.TryGetValue("--ausgabe", out string? pfad) ? new StreamWriter(pfad, false, Encoding.UTF8) { AutoFlush = true } : null;
        if (ausgabe is not null)
        {
            Console.SetOut(new DoppelSchreiber(konsole, ausgabe));
        }

        Suchversuch.Protokoll = zeile => Console.WriteLine($"      {zeile}");
        try
        {
            using var wach = Energiesparen.Verhindern();
            string ziel = werte.GetValueOrDefault("--ziel") ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dateien[0]))!, "vergleich");
            Directory.CreateDirectory(ziel);
            var bericht = new StringBuilder();
            foreach (string datei in dateien)
            {
                bericht.AppendLine(DateiRechnen(datei, verband, varianten, suchen, werte, ziel));
            }

            File.WriteAllText(Path.Combine(ziel, "vergleich.txt"), bericht.ToString(), Encoding.UTF8);
            Console.WriteLine($"Pläne und vergleich.txt: {ziel}");
            return 0;
        }
        finally
        {
            Console.SetOut(konsole);
        }
    }

    private static List<Vorgabenvorrang>? Varianten(string text)
    {
        var liste = new List<Vorgabenvorrang>();
        foreach (string teil in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Enum.TryParse(teil, true, out Vorgabenvorrang v) || !Enum.IsDefined(v))
            {
                return null;
            }

            liste.Add(v);
        }

        return liste.Count == 0 ? null : liste;
    }

    private static string DateiRechnen(string datei, Verband verband, List<Vorgabenvorrang> varianten, string[] suchen, Dictionary<string, string> werte, string ziel)
    {
        var dauer = TimeSpan.FromMinutes(double.Parse(werte.GetValueOrDefault("--minuten", "8"), CultureInfo.InvariantCulture));
        int wiederholungen = int.Parse(werte.GetValueOrDefault("--wiederholungen", "2"), CultureInfo.InvariantCulture);
        string basis = Directory.CreateTempSubdirectory("andigen-vergleich").FullName;
        try
        {
            Plansitzung sitzung = Oeffnen(datei, verband, basis);
            string name = Path.GetFileNameWithoutExtension(datei);
            Console.WriteLine(string.Create(Deutsch, $"{name} · {verband.Kennung.ToUpperInvariant()} · {varianten.Count * suchen.Length * wiederholungen} Läufe, je höchstens {dauer.TotalMinutes:0.#} min"));
            var spalten = new List<Spalte>();
            for (int lauf = 1; lauf <= wiederholungen; lauf++)
            {
                foreach (string suche in suchen)
                {
                    _ = Suchversuch.Waehlen(suche);
                    foreach (Vorgabenvorrang v in varianten)
                    {
                        string kopf = Ueberschrift(v, varianten.Count > 1, suche, suchen.Length > 1, lauf, wiederholungen > 1);
                        if (Rechnen(sitzung, verband, v, dauer, kopf) is not { Plan.Count: > 0, Merkmale: { } m } ergebnis)
                        {
                            Console.WriteLine($"  {kopf}: kein vollständiger Plan");
                            continue;
                        }

                        sitzung.XmlExportieren(Path.Combine(ziel, $"{name}_{v}_{suche}_{lauf}.xml"), ergebnis.Plan);
                        spalten.Add(new Spalte(kopf, m, Abstandstage(ergebnis.Plan), Referenzbewertung.Bewerten(sitzung.Staffel with { BestehenderSpielplan = ergebnis.Plan }, sitzung.Optionen)));
                    }
                }
            }

            string tabelle = Tabelle(name, spalten);
            Console.WriteLine();
            Console.WriteLine(tabelle);
            return tabelle;
        }
        finally
        {
            Directory.Delete(basis, recursive: true);
        }
    }

    private static string Ueberschrift(Vorgabenvorrang v, bool mitVorrang, string suche, bool mitSuche, int lauf, bool mitLauf)
    {
        string[] teile = [mitVorrang ? v.ToString() : string.Empty, mitSuche ? suche : string.Empty, mitLauf ? lauf.ToString(Deutsch) : string.Empty];
        string text = string.Join(' ', teile.Where(t => t.Length > 0));
        return text.Length == 0 ? "Plan" : text;
    }

    /// <summary>Öffnet die Datei wie der normale Modus mit dem Profil des Verbands (Mindestspiele, Abstände, Kriterien).</summary>
    private static Plansitzung Oeffnen(string datei, Verband verband, string basis)
    {
        Plansitzung sitzung = Plansitzung.OeffnenNurImport(datei, basis);
        if (sitzung.Staffel is { Beginn: DateOnly beginn, Ende: DateOnly ende })
        {
            Datenbearbeitung daten = sitzung.DatenBearbeiten();
            IReadOnlyList<Pflichtspielzeit> zeiten = Verbandsprofil.OhneAndereVerbaende(daten.Pflichtspielzeiten(), verband, beginn, ende);
            daten.PflichtspielzeitenSpeichern(zeiten.Union(Verbandsprofil.Mindestspielzeiten(verband, beginn, ende)));
            sitzung.DatenUebernehmen(daten);
        }

        (int tage, bool wochenende, int pause) = Verbandsprofil.Abstaende(verband);
        sitzung.AbstaendeFuerDieseSitzung(tage, wochenende, pause);
        sitzung.KostenartenWeglassenFuerDieseSitzung(Verbandsprofil.Unberuecksichtigt(verband));
        return sitzung;
    }

    private static Schwerpunktlauf? Rechnen(Plansitzung sitzung, Verband verband, Vorgabenvorrang vorrang, TimeSpan dauer, string kopf)
    {
        Stufeneinteilung einteilung = Verbandsprofil.Einteilung(verband) with { Vorrang = vorrang };
        Staffel staffel = sitzung.Staffel with { Kriterienstufen = einteilung.Text(), Kriteriengrenzen = string.Empty, BestehenderSpielplan = [] };
        using var suche = Schwerpunktsuche.Starten(staffel, sitzung.Optionen, Schwerpunktzeiten.Standard with { Rueckfrage = dauer }, [Schwerpunkt.Wuensche]);
        Schwerpunktstand stand;
        int gemeldet = -1;
        do
        {
            Thread.Sleep(1000);
            stand = suche.Stand();
            int halbe = (int)(stand.Zeit.TotalSeconds / 30);
            if (halbe != gemeldet && stand.Laeufe[0].Merkmale is { } m)
            {
                gemeldet = halbe;
                Console.WriteLine(string.Create(Deutsch, $"  {kopf,-10} {stand.Zeit.TotalSeconds,4:0} s: Pflicht {m.Pflicht} · Wünsche {m.Wuensche} · Mindestabstand {m.Anzahl.GetValueOrDefault(Kostenkriterium.DreiTageAbstand)} · Serien {m.Anzahl.GetValueOrDefault(Kostenkriterium.WechselSerie)}"));
            }
        }
        while (!stand.Fertig && !stand.Angehalten);

        suche.Beenden();
        return suche.Stand().Laeufe[0];
    }

    /// <summary>Die Abstände unter 5 Tagen zwischen zwei Spieltagen einer Mannschaft, z. B. „1 Tag: 6, 4 Tage: 2“.</summary>
    private static string Abstandstage(IReadOnlyList<Spiel> plan)
    {
        var anzahl = new SortedDictionary<int, int>();
        foreach (IGrouping<string, DateOnly> mannschaft in plan
            .Where(s => s.Zeitpunkt is not null)
            .SelectMany(s => new[] { (Name: s.Heim, Tag: DateOnly.FromDateTime(s.Zeitpunkt!.Value)), (Name: s.Gast, Tag: DateOnly.FromDateTime(s.Zeitpunkt.Value)) })
            .GroupBy(x => x.Name, x => x.Tag))
        {
            DateOnly[] tage = [.. mannschaft.Distinct().Order()];
            foreach (int abstand in tage.Zip(tage.Skip(1), (a, b) => b.DayNumber - a.DayNumber).Where(t => t < 5))
            {
                anzahl[abstand] = anzahl.GetValueOrDefault(abstand) + 1;
            }
        }

        return anzahl.Count == 0 ? "keine" : string.Join(", ", anzahl.Select(x => $"{x.Key}T:{x.Value}"));
    }

    private static string Tabelle(string name, List<Spalte> spalten)
    {
        var sb = new StringBuilder(name).AppendLine();
        void Zeile(string titel, IEnumerable<string> felder) => sb.Append(titel.PadRight(32)).AppendLine(string.Concat(felder.Select(f => f.PadLeft(16))));
        Zeile("Vorrang", spalten.Select(s => s.Kopf));
        Zeile("Pflicht verletzt", spalten.Select(s => s.M.Pflicht.ToString(Deutsch)));
        Zeile("Wünsche offen", spalten.Select(s => s.M.Wuensche.ToString(Deutsch)));
        foreach ((string titel, Kostenkriterium k) in Zeilen)
        {
            Zeile(titel, spalten.Select(s => s.M.Anzahl.GetValueOrDefault(k).ToString(Deutsch)));
        }

        Zeile("Abstände unter 5 Tagen", spalten.Select(s => s.Tage));
        Zeile("Last (ø und höchste)", spalten.Select(s => Gerechtigkeit.Lasten(s.B)).Select(l => string.Create(Deutsch, $"{l.Average():0} / {l.Max()}")));
        sb.AppendLine().AppendLine("Je Mannschaft: offene Koppeln / Mindestabstand / Serien / Pausentage");
        for (int t = 0; spalten.Count > 0 && t < spalten[0].B.Mannschaften.Count; t++)
        {
            int mannschaft = t;
            Zeile(spalten[0].B.Mannschaften[t].Name, spalten.Select(s => Lage(Gerechtigkeit.Verstoesse(s.B, mannschaft))));
        }

        return sb.ToString();
    }

    private static string Lage(IReadOnlyDictionary<Kostenkriterium, int> je)
    {
        int koppeln = je.GetValueOrDefault(Kostenkriterium.Heimkoppel) + je.GetValueOrDefault(Kostenkriterium.HeimkoppelWennMoeglich) + je.GetValueOrDefault(Kostenkriterium.Auswaertskoppel);
        return string.Create(Deutsch, $"{koppeln}/{je.GetValueOrDefault(Kostenkriterium.DreiTageAbstand)}/{je.GetValueOrDefault(Kostenkriterium.WechselSerie)}/{je.GetValueOrDefault(Kostenkriterium.Spielverteilung)}");
    }

    /// <summary>Ein Lauf in der Tabelle.</summary>
    private sealed record Spalte(string Kopf, Planmerkmale M, string Tage, Planbewertung B);
}
