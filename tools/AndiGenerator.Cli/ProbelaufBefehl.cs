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
/// <c>andigen probelauf</c> (Peter, 28.12.2026): rechnet eine Datei mehrmals wie der normale Modus und stellt die Pläne nebeneinander, dazu
/// je Lauf eine click-TT-Datei, zum Beispiel für die Bewertung mit Meinl. So zeigt sich, wie zuverlässig die Suche ist.
/// </summary>
internal static class ProbelaufBefehl
{
    private const string Hilfe = """
        Aufruf: andigen probelauf <click-TT-Datei> [Optionen]
          --verband KENNUNG    Profil: rttvr, bttv, battv, dttb, httv oder ttvwh (Standard dttb)
          --wertung meinl      Zum Vergleich wie der Meinl-Generator werten (alle außer rttvr; sonst „Guter Plan“)
          --minuten N          Rechenzeit je Lauf (Standard 8)
          --kerne N            So viele Kerne (Standard alle)
          --wiederholungen N   So viele Läufe (Standard 1; für die Streuung 3 oder mehr)
          --vergleich verfahren  Jeden Lauf zweimal: mit der Suche von vor dem 29.12.2026 („alt“) und mit der jetzigen („neu“)
          --mit parallel       Parallele Spiele zählen auch mit --wertung meinl (beim „Guten Plan“ immer)
          --ohne parallel      Parallele Spiele zählen gar nicht
          --ziel ORDNER        Ausgabe (Standard: Unterordner „probelauf“ neben der Datei)
          --ausgabe DATEI      Bildschirmausgabe zusätzlich in diese Datei schreiben
        Ergebnis: eine Tabelle (.txt) und je Lauf der Plan als click-TT-Datei (.xml). Die Namen enthalten Verband, Tag und Uhrzeit, frühere
        Ergebnisse bleiben.
        """;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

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

        string kennung = werte.GetValueOrDefault("--verband", "dttb");
        Verband? verband = Verband.Alle.FirstOrDefault(v => v.Kennung.Equals(kennung, StringComparison.OrdinalIgnoreCase));
        if (verband is null || !File.Exists(datei))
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

        string basis = Directory.CreateTempSubdirectory("andigen-probelauf").FullName;
        try
        {
            using var wach = Energiesparen.Verhindern(bildschirm: true);
            Rechnen(new Lauf(Oeffnen(datei, verband, basis), verband, werte), datei);
            return 0;
        }
        finally
        {
            Directory.Delete(basis, recursive: true);
            Console.SetOut(konsole);
        }
    }

    /// <summary>Öffnet die Datei wie der normale Modus mit dem Profil des Verbands (Mindestspiele, Abstände, Kriterien).</summary>
    /// <param name="datei">Die click-TT-Datei.</param>
    /// <param name="verband">Der Verband.</param>
    /// <param name="basis">Ordner für die Arbeitsdateien.</param>
    /// <returns>Die Sitzung.</returns>
    private static Plansitzung Oeffnen(string datei, Verband verband, string basis)
    {
        Plansitzung sitzung = Plansitzung.OeffnenNurImport(datei, basis);
        verband = Verbandsprofil.Wirksam(verband, Verbandsprofil.NachVereinswuenschen(sitzung.Staffel));
        if (sitzung.Staffel is { Beginn: DateOnly beginn, Ende: DateOnly ende })
        {
            Datenbearbeitung daten = sitzung.DatenBearbeiten();
            if (daten.MindestspieleAnwenden(verband, beginn, ende))
            {
                sitzung.DatenUebernehmen(daten);
            }
        }

        (int tage, bool wochenende, int pause) = Verbandsprofil.Abstaende(verband);
        sitzung.AbstaendeFuerDieseSitzung(tage, wochenende, pause);
        sitzung.KostenartenWeglassenFuerDieseSitzung(Verbandsprofil.NachVereinswuenschen(sitzung.Staffel) ? Verbandsprofil.OhneBeiVereinswuenschen() : Verbandsprofil.Unberuecksichtigt(verband));
        return sitzung;
    }

    private static void Rechnen(Lauf lauf, string datei)
    {
        string ziel = lauf.Werte.GetValueOrDefault("--ziel") ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(datei))!, "probelauf");
        Directory.CreateDirectory(ziel);
        string name = Path.GetFileNameWithoutExtension(datei);
        int wiederholungen = lauf.Zahl("--wiederholungen", 1);
        Console.WriteLine(string.Create(Deutsch, $"{name} · {lauf.Verband.Kennung.ToUpperInvariant()} · {(lauf.Basis.WieMeinl ? "Wertung wie Meinl" : "Guter Plan")} · {lauf.Kerne} Kerne · {wiederholungen} Läufe zu {lauf.Dauer.TotalMinutes:0.#} min"));
        var spalten = new List<(string Kopf, Planmerkmale M, long Punkte, int Meinl)>();
        string ohne = lauf.Ohne("parallel") ? "-ohneparallel" : string.Empty;
        string stamm = $"{name}_{lauf.Verband.Kennung}{(lauf.MitParallelen ? "-mitparallel" : ohne)}_{DateTime.Now:MMdd-HHmm}";
        bool vergleich = lauf.Werte.GetValueOrDefault("--vergleich") == "verfahren";
        foreach ((int w, bool alt) in Enumerable.Range(1, wiederholungen).SelectMany(w => vergleich ? [(w, true), (w, false)] : new[] { (w, false) }))
        {
            string kopf = $"Lauf {w}";
            if (vergleich)
            {
                Abkuehlsuche.Verfahren = alt ? Suchverfahren.Alt : Suchverfahren.Neu;
                kopf = $"{(alt ? "alt" : "neu")} {w}";
            }

            Console.WriteLine();
            Console.WriteLine($"--- {kopf} ---");
            IReadOnlyList<Spiel> plan = Suchen(lauf);
            if (plan.Count == 0)
            {
                Console.WriteLine("  kein Plan");
                continue;
            }

            spalten.Add((kopf, lauf.Merkmale(plan), lauf.Punkte(plan), lauf.MeinlPunkte(plan)));
            lauf.Sitzung.XmlExportieren(Path.Combine(ziel, $"{stamm}_{kopf.Replace("Lauf ", string.Empty, StringComparison.Ordinal).Replace(' ', '-')}.xml"), plan);
        }

        string tabelle = Tabelle(spalten, !Stufeneinteilung.Beruecksichtigt(Kostenkriterium.ParalleleSpiele, lauf.Sitzung.Optionen), lauf.MeinlBekannt);
        Console.WriteLine();
        Console.WriteLine(tabelle);
        File.WriteAllText(Path.Combine(ziel, stamm + ".txt"), tabelle, Encoding.UTF8);
        Console.WriteLine($"Pläne und Tabelle ({stamm}…): {ziel}");
    }

    /// <summary>Ein Lauf der Suche des normalen Modus.</summary>
    private static IReadOnlyList<Spiel> Suchen(Lauf lauf)
    {
        Staffel staffel = lauf.Sitzung.Staffel with { Kriterienstufen = lauf.Basis.Text(), Kriteriengrenzen = string.Empty, BestehenderSpielplan = [] };
        Schwerpunktzeiten zeiten = Schwerpunktzeiten.Standard with { Rueckfrage = lauf.Dauer, Kerne = lauf.Kerne };
        using var suche = Schwerpunktsuche.Starten(staffel, lauf.Sitzung.Optionen, zeiten);
        int gemeldet = -1;
        Schwerpunktstand stand;
        do
        {
            Thread.Sleep(500);
            stand = suche.Stand();
            Schwerpunktlauf eigener = stand.Lauf;
            int halbe = (int)(stand.Zeit.TotalSeconds / 30);
            if (halbe != gemeldet && eigener.Merkmale is { } m)
            {
                gemeldet = halbe;
                Console.WriteLine($"  {Zeit(stand.Zeit)}  {Kurz(lauf, m)}{(eigener.Plan is { Count: > 0 } plan ? lauf.MeinlText(plan) : string.Empty)}");
            }
        }
        while (!stand.Fertig && !stand.Angehalten && stand.Zeit < lauf.Dauer);

        Console.WriteLine($"  {Zeit(stand.Zeit)}  {(stand.Lauf.Zustand == Schwerpunktzustand.Ausgereizt ? "ausgereizt" : "Zeit um")}");
        suche.Beenden();
        return suche.Stand().Lauf.Plan;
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
        Zeile("Lauf", spalten.Select(s => s.Kopf));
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

        public Lauf(Plansitzung sitzung, Verband verband, Dictionary<string, string> werte)
        {
            Sitzung = sitzung;
            Verband = verband;
            Werte = werte;
            Basis = Verbandsprofil.NachVereinswuenschen(sitzung.Staffel) ? Verbandsprofil.EinteilungNachVereinswuenschen() : Verbandsprofil.Einteilung(verband);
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

            bool koppeln = Schwerpunkte.MitKoppeln(sitzung.Staffel, sitzung.Optionen);
            Einteilung = Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, Basis, koppeln);
            Vorgaben = Schwerpunkte.Vorgaben(Schwerpunkt.Wuensche, Basis, koppeln);
            Dauer = TimeSpan.FromMinutes(double.Parse(werte.GetValueOrDefault("--minuten", "8"), CultureInfo.InvariantCulture));
            Kerne = Math.Max(1, Zahl("--kerne", Environment.ProcessorCount));
        }

        /// <summary>Holt einen Wert, der angibt, ob die Punkte des Meinl-Generators bekannt sind.</summary>
        public bool MeinlBekannt => wieMeinl is not null;

        public Plansitzung Sitzung { get; }

        public Verband Verband { get; }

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
            Abkuehlsuche.Feinpunkte(Sitzung.Staffel with { Kriterienstufen = Einteilung.Text() }, Sitzung.Optionen, Einteilung, [.. Vorgaben.Keys], plan);

        public string MeinlText(IReadOnlyList<Spiel> plan) => MeinlBekannt ? string.Create(Deutsch, $" · Meinl {MeinlPunkte(plan):N0}") : string.Empty;

        public Planmerkmale Merkmale(IReadOnlyList<Spiel> plan) =>
            Planmerkmale.Aus(Referenzbewertung.Bewerten(Sitzung.Staffel with { BestehenderSpielplan = plan, Kriterienstufen = Basis.Text() }, Sitzung.Optionen), Basis);
    }
}
