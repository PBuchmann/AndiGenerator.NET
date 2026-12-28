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
/// <c>andigen taeler</c> (Peter, 27.12.2026): vergleicht die Suche aus vielen Grundplänen (<see cref="Talsuche"/>) mit der jetzigen, bei
/// gleicher Rechenzeit – mit allen vier Plänen zur Wahl zugleich („programm“) oder mit allen Kernen für einen („allein“).
/// </summary>
internal static class TaelerBefehl
{
    private const string Hilfe = """
        Aufruf: andigen taeler <click-TT-Datei> [Optionen]
          --verband KENNUNG    Profil: rttvr, bttv, battv, dttb, httv oder ttvwh (Standard battv)
          --plan NAME          wuensche, abstand, ausgewogen oder wechsel (Standard wuensche)
          --wertung meinl      Nach der Pflicht zählen nur Meinls Preise (alle außer rttvr)
          --verfahren LISTE    Mit Komma: programm (alle vier Pläne zugleich), allein (nur dieser Plan, alle Kerne), taeler
                               (Standard alle drei)
          --minuten N          Rechenzeit je Lauf (Standard 8)
          --taeler N           So viele Täler zugleich (Standard 8)
          --kerne N            So viele Kerne (Standard alle)
          --wiederholungen N   Läufe je Verfahren (Standard 1; für die Streuung 3 oder mehr)
          --mit parallel       Parallele Spiele zählen auch mit --wertung meinl (sonst immer, wie beim „Guten Plan“ im Programm)
          --ohne LISTE         Weglassen, mit Komma: parallel (parallele Spiele zählen gar nicht), bei „taeler“ auch kreuzen, loeser
          --ziel ORDNER        Ausgabe (Standard: Unterordner „taeler“ neben der Datei)
          --ausgabe DATEI      Bildschirmausgabe zusätzlich in diese Datei schreiben
        Ergebnis: eine Tabelle (.txt) und je Lauf der Plan als click-TT-Datei (.xml), zum Beispiel für die Bewertung mit Meinl. Die Namen
        enthalten Verband, Tag und Uhrzeit, frühere Ergebnisse bleiben.
        """;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private static readonly Dictionary<string, Schwerpunkt> Plaene = new(StringComparer.OrdinalIgnoreCase)
    {
        ["wuensche"] = Schwerpunkt.Wuensche,
        ["abstand"] = Schwerpunkt.WenigeDoppelbelastungen,
        ["ausgewogen"] = Schwerpunkt.Ausgewogen,
        ["wechsel"] = Schwerpunkt.Wechsel,
    };

    private static readonly (string Name, Kostenkriterium Kriterium)[] Zeilen =
    [
        ("Parallele Spiele", Kostenkriterium.ParalleleSpiele),
        ("Heimkoppel offen", Kostenkriterium.Heimkoppel),
        ("Heimkoppel wenn möglich offen", Kostenkriterium.HeimkoppelWennMoeglich),
        ("Auswärtskoppel offen", Kostenkriterium.Auswaertskoppel),
        ("Ungleich Heim/Auswärts", Kostenkriterium.UngleichHeimAuswaerts),
        ("Mindestabstand", Kostenkriterium.DreiTageAbstand),
        ("Lange Serien", Kostenkriterium.WechselSerie),
        ("Heim-/Auswärtswechsel", Kostenkriterium.WechselFenster),
        ("Lange Spielpausen (Tage)", Kostenkriterium.Spielverteilung),
        ("Abstand Hin-/Rückspiel", Kostenkriterium.AbstandHeimAuswaerts),
        ("2 Spiele pro Woche", Kostenkriterium.ZweiSpieleProWoche),
    ];

    /// <summary>Führt den Befehl aus.</summary>
    /// <param name="args">Die Argumente nach dem Befehl.</param>
    /// <returns>0, wenn alle Läufe gerechnet wurden.</returns>
    public static int Ausfuehren(IReadOnlyList<string> args)
    {
        var werte = new Dictionary<string, string>(StringComparer.Ordinal);
        string? datei = null;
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
                datei = args[i];
                i++;
            }
        }

        string kennung = werte.GetValueOrDefault("--verband", "battv");
        Verband? verband = Verband.Alle.FirstOrDefault(v => v.Kennung.Equals(kennung, StringComparison.OrdinalIgnoreCase));
        string[] verfahren = werte.GetValueOrDefault("--verfahren", "programm,allein,taeler").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (verband is null || !File.Exists(datei) || !Plaene.TryGetValue(werte.GetValueOrDefault("--plan", "wuensche"), out Schwerpunkt schwerpunkt)
            || verfahren.Length == 0 || verfahren.Except(["programm", "allein", "taeler"], StringComparer.Ordinal).Any())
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

        string basis = Directory.CreateTempSubdirectory("andigen-taeler").FullName;
        try
        {
            using var wach = Energiesparen.Verhindern(bildschirm: true);
            Rechnen(new Lauf(VergleichBefehl.Oeffnen(datei, verband, basis), verband, schwerpunkt, werte), verfahren, datei);
            return 0;
        }
        finally
        {
            Directory.Delete(basis, recursive: true);
            Console.SetOut(konsole);
        }
    }

    private static void Rechnen(Lauf lauf, string[] verfahren, string datei)
    {
        string ziel = lauf.Werte.GetValueOrDefault("--ziel") ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(datei))!, "taeler");
        Directory.CreateDirectory(ziel);
        string name = Path.GetFileNameWithoutExtension(datei);
        int wiederholungen = lauf.Zahl("--wiederholungen", 1);
        Console.WriteLine(string.Create(Deutsch, $"{name} · {lauf.Verband.Kennung.ToUpperInvariant()} · „{Schwerpunkte.Name(lauf.Schwerpunkt)}“ · {lauf.Kerne} Kerne · {verfahren.Length * wiederholungen} Läufe zu {lauf.Dauer.TotalMinutes:0.#} min"));
        var spalten = new List<(string Kopf, Planmerkmale M, long Punkte, int Meinl)>();
        string ohne = lauf.Ohne("parallel") ? "-ohneparallel" : string.Empty;
        string stamm = $"{name}_{lauf.Verband.Kennung}{(lauf.MitParallelen ? "-mitparallel" : ohne)}_{DateTime.Now:MMdd-HHmm}";
        for (int w = 1; w <= wiederholungen; w++)
        {
            foreach (string v in verfahren)
            {
                string kopf = $"{v} {w}";
                Console.WriteLine();
                Console.WriteLine($"--- {kopf} ---");
                IReadOnlyList<Spiel> plan = v == "taeler" ? MitTaelern(lauf) : WieBisher(lauf, v == "allein");
                if (plan.Count == 0)
                {
                    Console.WriteLine("  kein Plan");
                    continue;
                }

                spalten.Add((kopf, lauf.Merkmale(plan), lauf.Punkte(plan), lauf.MeinlPunkte(plan)));
                lauf.Sitzung.XmlExportieren(Path.Combine(ziel, $"{stamm}_{v}_{w}.xml"), plan);
            }
        }

        string tabelle = Tabelle(spalten, !Stufeneinteilung.Beruecksichtigt(Kostenkriterium.ParalleleSpiele, lauf.Sitzung.Optionen), lauf.MeinlBekannt);
        Console.WriteLine();
        Console.WriteLine(tabelle);
        File.WriteAllText(Path.Combine(ziel, stamm + ".txt"), tabelle, Encoding.UTF8);
        Console.WriteLine($"Pläne und Tabelle ({stamm}…): {ziel}");
    }

    /// <summary>Die jetzige Suche: allein mit allen Kernen oder wie im Programm mit den anderen Plänen zusammen.</summary>
    private static IReadOnlyList<Spiel> WieBisher(Lauf lauf, bool allein)
    {
        Staffel staffel = lauf.Sitzung.Staffel with { Kriterienstufen = lauf.Basis.Text(), Kriteriengrenzen = string.Empty, BestehenderSpielplan = [] };
        Schwerpunktzeiten zeiten = Schwerpunktzeiten.Standard with { Rueckfrage = lauf.Dauer, Kerne = lauf.Kerne };
        using var suche = Schwerpunktsuche.Starten(staffel, lauf.Sitzung.Optionen, zeiten, allein ? [lauf.Schwerpunkt] : null, wechselVorKoppeln: Verbandsprofil.WechselVorKoppeln(lauf.Verband));
        int gemeldet = -1;
        Schwerpunktlauf? eigener;
        Schwerpunktstand stand;
        do
        {
            Thread.Sleep(500);
            stand = suche.Stand();
            eigener = stand.Laeufe.FirstOrDefault(l => l.Schwerpunkt == lauf.Schwerpunkt);
            int halbe = (int)(stand.Zeit.TotalSeconds / 30);
            if (halbe != gemeldet && eigener?.Merkmale is { } m)
            {
                gemeldet = halbe;
                Console.WriteLine($"  {Zeit(stand.Zeit)}  {Kurz(lauf, m)}{(eigener.Plan is { Count: > 0 } plan ? lauf.MeinlText(plan) : string.Empty)}");
            }
        }
        while (!stand.Fertig && !stand.Angehalten && eigener?.Zustand is not Schwerpunktzustand.Ausgereizt && stand.Zeit < lauf.Dauer);

        Console.WriteLine($"  {Zeit(stand.Zeit)}  {(eigener?.Zustand == Schwerpunktzustand.Ausgereizt ? "ausgereizt" : "Zeit um")}");
        suche.Beenden();
        return suche.Stand().Laeufe.FirstOrDefault(l => l.Schwerpunkt == lauf.Schwerpunkt)?.Plan ?? [];
    }

    private static IReadOnlyList<Spiel> MitTaelern(Lauf lauf)
    {
        bool sperrtermineZuerst = new[] { Kostenkriterium.Sperrtermine, Kostenkriterium.SperrtermineViele }.All(k => lauf.Basis.StufeVon(k) == Stufe.A);
        var auftrag = new Talauftrag(
            lauf.Einteilung,
            [.. lauf.Vorgaben.Keys],
            sperrtermineZuerst ? [Kostenkriterium.Sperrtermine, Kostenkriterium.SperrtermineViele] : null,
            lauf.Kerne,
            Math.Max(1, lauf.Zahl("--taeler", 8)),
            lauf.Dauer * 0.5,
            kerne => Cpsatbruecke.Verfuegbar ? new Cpsatbruecke(kerne) : new Highsbruecke(),
            Stufenschranke.Laufzeit)
        {
            Kreuzen = !lauf.Ohne("kreuzen"),
            LoeserHilft = !lauf.Ohne("loeser"),
        };
        Staffel staffel = lauf.Sitzung.Staffel with { Kriterienstufen = lauf.Einteilung.Text(), Kriteriengrenzen = string.Empty, BestehenderSpielplan = [] };
        using var suche = new Talsuche(staffel, lauf.Sitzung.Optionen, auftrag);
        int gemeldet = -1;
        bool grundFertig = false;
        while (suche.Zeit < lauf.Dauer && suche.Fehler is null)
        {
            Thread.Sleep(500);
            Talstand stand = suche.Stand();
            if (stand.GrundFertig && !grundFertig)
            {
                grundFertig = true;
                Console.WriteLine($"  {Zeit(stand.Zeit)}  Pflicht, Wünsche und Vorgaben fertig gerechnet; ab jetzt werden weitere Täler gesucht");
            }

            int halbe = (int)(stand.Zeit.TotalSeconds / 30);
            if (halbe != gemeldet && stand.Taeler.Count > 0)
            {
                gemeldet = halbe;
                Console.WriteLine($"  {Zeit(stand.Zeit)}  {Kurz(lauf, lauf.Merkmale(stand.Taeler[0].Plan))}{lauf.MeinlText(stand.Taeler[0].Plan)} · {stand.Taeler.Count} Täler");
            }
        }

        if (suche.Fehler is { } fehler)
        {
            Console.WriteLine("  Fehler: " + fehler);
        }

        Talstand ende = suche.Stand();
        Console.WriteLine($"  {ende.Ketten} Pläne abgekühlt · Kreuzungen {ende.Kreuzungen.Anzahl}, davon {ende.Kreuzungen.Besser} aufgenommen · CP-SAT fand {ende.NeueTaeler} Täler und verbesserte {ende.Loeserlaeufe.Anzahl}-mal, davon {ende.Loeserlaeufe.Besser} aufgenommen");
        foreach (Talplan t in ende.Taeler)
        {
            Console.WriteLine($"  Tal {t.Nummer,3} · {t.Anders,3} Spiele anders · {Kurz(lauf, lauf.Merkmale(t.Plan))} · {t.Herkunft}, seit {Zeit(t.Seit)}");
        }

        return ende.Taeler.Count == 0 ? [] : ende.Taeler[0].Plan;
    }

    private static string Zeit(TimeSpan zeit) => string.Create(Deutsch, $"{(int)zeit.TotalMinutes,2}:{zeit.Seconds:00}");

    private static string Kurz(Lauf lauf, Planmerkmale m)
    {
        int vorgaben = lauf.Vorgaben.Keys.Sum(k => m.Anzahl.GetValueOrDefault(k));
        int vorn = lauf.Einteilung.B.Sum(k => m.Anzahl.GetValueOrDefault(k));
        int koppeln = m.Anzahl.GetValueOrDefault(Kostenkriterium.Heimkoppel) + m.Anzahl.GetValueOrDefault(Kostenkriterium.Auswaertskoppel);
        return string.Create(Deutsch, $"Pflicht {m.Pflicht} · zuerst {vorn} · danach {vorgaben} · Koppeln {koppeln} · Serien {m.Anzahl.GetValueOrDefault(Kostenkriterium.WechselSerie)} · eng {m.Anzahl.GetValueOrDefault(Kostenkriterium.DreiTageAbstand)} · Wechsel {m.Anzahl.GetValueOrDefault(Kostenkriterium.WechselFenster)} · Pausen {m.Anzahl.GetValueOrDefault(Kostenkriterium.Spielverteilung)} · Hin/Rück {m.Anzahl.GetValueOrDefault(Kostenkriterium.AbstandHeimAuswaerts)}");
    }

    private static string Tabelle(List<(string Kopf, Planmerkmale M, long Punkte, int Meinl)> spalten, bool ohneParallele, bool meinlBekannt)
    {
        var sb = new StringBuilder();
        void Zeile(string titel, IEnumerable<string> felder) => sb.Append(titel.PadRight(32)).AppendLine(string.Concat(felder.Select(f => f.PadLeft(12))));
        Zeile("Verfahren", spalten.Select(s => s.Kopf));
        Zeile("Pflicht verletzt", spalten.Select(s => s.M.Pflicht.ToString(Deutsch)));
        Zeile("Wünsche offen", spalten.Select(s => s.M.Wuensche.ToString(Deutsch)));
        foreach ((string titel, Kostenkriterium k) in Zeilen)
        {
            bool zaehlt = !ohneParallele || k != Kostenkriterium.ParalleleSpiele;
            Zeile(titel, spalten.Select(s => zaehlt ? s.M.Anzahl.GetValueOrDefault(k).ToString(Deutsch) : "zählt nicht"));
        }

        Zeile("Punkte im Feinschliff", spalten.Select(s => s.Punkte.ToString("N0", Deutsch)));
        if (meinlBekannt)
        {
            Zeile("Strafpunkte wie Meinl (etwa)", spalten.Select(s => s.Meinl.ToString("N0", Deutsch)));
        }

        return sb.ToString();
    }

    /// <summary>Was alle Läufe gemeinsam haben.</summary>
    private sealed class Lauf
    {
        private readonly Stufeneinteilung? wieMeinl;

        public Lauf(Plansitzung sitzung, Verband verband, Schwerpunkt schwerpunkt, Dictionary<string, string> werte)
        {
            Sitzung = sitzung;
            Verband = verband;
            Schwerpunkt = schwerpunkt;
            Werte = werte;
            Basis = VergleichBefehl.Einteilung(sitzung, verband);
            wieMeinl = Verbandsprofil.EinteilungWieMeinl(verband);
            if (werte.GetValueOrDefault("--wertung") == "meinl")
            {
                Basis = wieMeinl ?? throw new FormatException("Die Wertung des Meinl-Generators ist für den rttvr nicht bekannt.");
            }

            if (Ohne("parallel") || MitParallelen)
            {
                sitzung.KostenartenWeglassenFuerDieseSitzung(Verbandsprofil.Unberuecksichtigt(verband, MitParallelen));
                Basis = Verbandsprofil.MitParallelen(Basis, MitParallelen);
                if (MitParallelen && !Basis.WieMeinl)
                {
                    Basis = Verbandsprofil.MitVorrang(Basis, verband);
                }
            }

            bool koppeln = Schwerpunkte.KoppelnZuerst(schwerpunkt, Schwerpunkte.MitKoppeln(sitzung.Staffel, sitzung.Optionen), Verbandsprofil.WechselVorKoppeln(verband));
            Einteilung = Schwerpunkte.Einteilung(schwerpunkt, Basis, koppeln);
            Vorgaben = Schwerpunkte.Vorgaben(schwerpunkt, Basis, koppeln);
            Dauer = TimeSpan.FromMinutes(double.Parse(werte.GetValueOrDefault("--minuten", "8"), CultureInfo.InvariantCulture));
            Kerne = Math.Max(1, Zahl("--kerne", Environment.ProcessorCount));
        }

        /// <summary>Holt einen Wert, der angibt, ob die Punkte des Meinl-Generators bekannt sind.</summary>
        public bool MeinlBekannt => wieMeinl is not null;

        public Plansitzung Sitzung { get; }

        public Verband Verband { get; }

        public Schwerpunkt Schwerpunkt { get; }

        public Dictionary<string, string> Werte { get; }

        public Stufeneinteilung Basis { get; }

        public Stufeneinteilung Einteilung { get; }

        public IReadOnlyDictionary<Kostenkriterium, int> Vorgaben { get; }

        public TimeSpan Dauer { get; }

        public int Kerne { get; }

        /// <summary>Holt einen Wert, der angibt, ob parallele Spiele auf Wunsch zählen.</summary>
        public bool MitParallelen => Werte.GetValueOrDefault("--mit") == "parallel" || (Werte.GetValueOrDefault("--wertung") != "meinl" && !Ohne("parallel") && !Verbandsprofil.NachVereinswuenschen(Sitzung.Staffel));

        public bool Ohne(string was) => Werte.GetValueOrDefault("--ohne", string.Empty).Split(',', StringSplitOptions.TrimEntries).Contains(was, StringComparer.Ordinal);

        public int Zahl(string option, int sonst) => Werte.TryGetValue(option, out string? text) ? int.Parse(text, CultureInfo.InvariantCulture) : sonst;

        /// <summary>Die Strafpunkte, die der Meinl-Generator beim Bewerten dieses Plans ungefähr nennt.</summary>
        public int MeinlPunkte(IReadOnlyList<Spiel> plan) => wieMeinl is null
            ? 0
            : Meinlwertung.Strafpunkte(Referenzbewertung.Bewerten(Sitzung.Staffel with { BestehenderSpielplan = plan, Kriterienstufen = wieMeinl.Text() }, Sitzung.Optionen), Verbandsprofil.Massstab(Verband, Sitzung.Staffel)).Punkte;

        public long Punkte(IReadOnlyList<Spiel> plan) =>
            Talsuche.Feinpunkte(Sitzung.Staffel with { Kriterienstufen = Einteilung.Text() }, Sitzung.Optionen, Einteilung, [.. Vorgaben.Keys], plan);

        public string MeinlText(IReadOnlyList<Spiel> plan) => MeinlBekannt ? string.Create(Deutsch, $" · Meinl {MeinlPunkte(plan):N0}") : string.Empty;

        public Planmerkmale Merkmale(IReadOnlyList<Spiel> plan) =>
            Planmerkmale.Aus(Referenzbewertung.Bewerten(Sitzung.Staffel with { BestehenderSpielplan = plan, Kriterienstufen = Basis.Text() }, Sitzung.Optionen), Basis);
    }
}
