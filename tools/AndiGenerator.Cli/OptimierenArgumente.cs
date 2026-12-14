// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Domain.Optionen;

namespace AndiGenerator.Cli;

/// <summary>Argumente von <c>andigen optimieren</c>.</summary>
internal sealed class OptimierenArgumente
{
    public const string Hilfe = """
        Aufruf: andigen optimieren <click-TT-Exportdatei.xml> [Optionen]
          --sekunden N      Laufzeit in Sekunden (Standard 120)
          --durchlaeufe N   stattdessen bis N Durchläufe insgesamt; mit --kerne 1 und --startwert reproduzierbar
          --kerne N         Rechen-Threads (Standard: Prozessorkerne - 1)
          --startwert N     Startwert der Zufallsfolgen
          --optionen DATEI  Optionsdatei (.options); "auto" = Staffelordner des Originals; Standard: Standardoptionen
          --rundenplanung R beide | halbrunde | vorrunde | rueckrunde (überschreibt die Optionsdatei)
          --leer            mit leerem Plan beginnen (sonst mit dem bestehenden Spielplan der Datei)
          --intervall N     Statuszeile alle N Sekunden (Standard 10)
          --protokoll DATEI Verlauf als CSV (Sekunden;Durchläufe;Pläne/s;Kosten;Verbesserungen;Neustarts;Spezial)
          --start PLAN      Startplan (gemerkter Plan .xml oder CSV, z. B. von "schranke --plan") für die erste Insel
          --auto            Automodus (Gewichte nach der Rangfolge A/B/C lenken)
          --highs           Automodus mit HiGHS: Schranke beendet das Drängen, Plan aus HiGHS nach dem Grundlauf (schaltet --auto ein)
          --nebenher        mit --highs: HiGHS rechnet wie in der Oberfläche nebenher (Zwischenpläne sofort angeboten,
                            Teilneuplanung erst danach) statt vor dem Start
          --neuplanen       Automodus mit Teilneuplanung (HiGHS) nebenher (schaltet --auto ein)
          --ohne-varianten  mit --highs oder --nebenher: HiGHS ohne B-Varianten, ohne „A und B zusammen“ und ohne Nachbessern (zum Messen)
          --ohne-c          mit --highs oder --nebenher: HiGHS ohne Stufe C und Feinschliff (zum Messen)
          --plan DATEI      besten Plan als gemerkten Plan (Format des Originals) speichern
          --ausgabe DATEI   Bildschirmausgabe zusätzlich in diese Datei schreiben
          --stufen TEXT     Einteilung der Kriterien, z. B. "A:Hallenbelegung;B:Sperrtermine" (Standard: die der Staffel)
          --grenzen TEXT    Grenzen je Kriterium zusätzlich zu denen der Staffel, z. B. "WechselHeimAuswaerts=40" (Automodus)
          --herausfordern K weiche Grenze für Kriterium K Schritt für Schritt senken: je 5 % weniger (mindestens 1), solange der
                            Automodus sie ohne Nachteil für A und B erreicht; gelingt ein Schritt nicht, gilt wieder der
                            letzte erreichte Wert
          --vorlauf N       Herausforderung erst nach N Sekunden (Standard 15)
          --schritt X       Anteil je Schritt (Standard 0.05)
          --schrittsekunden N  so lange darf ein Schritt dauern (Standard 30)
          --schranke A:B    bekannte Untergrenzen von A und B (z. B. "1:3") statt HiGHS-Schranke; mit --start als Plan aus HiGHS
          --zwischenplaene  mit --plan: auch den besten Plan nach 30 s, 1, 1:30, 2, 3, 4, 5 … min speichern ("<Plan> 60 s.xml")
        Eine .modifications-Datei neben der XML-Datei wird automatisch berücksichtigt. Abbrechen mit Strg+C.
        """;

    public string Datei { get; private set; } = string.Empty;

    public int Sekunden { get; private set; } = 120;

    public long? Durchlaeufe { get; private set; }

    public int? Kerne { get; private set; }

    public int? Startwert { get; private set; }

    public string? Optionen { get; private set; }

    public Rundenplanung? Rundenplanung { get; private set; }

    public bool Leer { get; private set; }

    public int Intervall { get; private set; } = 10;

    public string? Protokoll { get; private set; }

    public string? Plan { get; private set; }

    public string? Start { get; private set; }

    public bool Auto { get; private set; }

    public bool OhneVarianten { get; private set; }

    /// <summary>Holt einen Wert, der angibt, ob HiGHS ohne Stufe C und Feinschliff rechnet (zum Messen).</summary>
    public bool OhneC { get; private set; }

    public bool Highs { get; private set; }

    /// <summary>Holt einen Wert, der angibt, ob HiGHS nebenher rechnet (wie in der Oberfläche).</summary>
    public bool Nebenher { get; private set; }

    public bool Neuplanen { get; private set; }

    public string? Ausgabe { get; private set; }

    /// <summary>Holt die Einteilung der Kriterien (statt der der Staffel), oder <c>null</c>.</summary>
    public string? Stufen { get; private set; }

    /// <summary>Holt die Grenzen je Kriterium zusätzlich zu denen der Staffel, oder <c>null</c>.</summary>
    public string? Grenzen { get; private set; }

    /// <summary>Holt das Kriterium, dessen weiche Grenze Schritt für Schritt sinkt, oder <c>null</c>.</summary>
    public string? Herausfordern { get; private set; }

    /// <summary>Holt die Sekunden vor der Herausforderung.</summary>
    public int Vorlauf { get; private set; } = 15;

    /// <summary>Holt den Anteil je Schritt der Herausforderung.</summary>
    public double Schritt { get; private set; } = 0.05;

    /// <summary>Holt die Sekunden, die ein Schritt der Herausforderung dauern darf.</summary>
    public int Schrittsekunden { get; private set; } = 30;

    /// <summary>Holt die bekannte Untergrenze von A (mit <see cref="SchrankeB"/>), oder <c>null</c>.</summary>
    public int? SchrankeA { get; private set; }

    /// <summary>Holt die bekannte Untergrenze von B, oder <c>null</c>.</summary>
    public int? SchrankeB { get; private set; }

    /// <summary>Holt einen Wert, der angibt, ob auch die Zwischenstände als Plan gespeichert werden (zum Messen).</summary>
    public bool Zwischenplaene { get; private set; }

    /// <summary>Liest die Argumente nach dem Befehlswort; <c>null</c> bei Fehlern (Meldung in <paramref name="fehler"/>).</summary>
    public static OptimierenArgumente? Lesen(IReadOnlyList<string> args, out string fehler)
    {
        var ergebnis = new OptimierenArgumente();
        fehler = string.Empty;
        var werte = new Queue<string>(args);
        while (werte.Count > 0)
        {
            string arg = werte.Dequeue();
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                ergebnis.Datei = arg;
                continue;
            }

            if (!ergebnis.Setzen(arg, werte, out fehler))
            {
                return null;
            }
        }

        if (ergebnis.Datei.Length == 0)
        {
            fehler = "Keine click-TT-Exportdatei angegeben.";
            return null;
        }

        return ergebnis;
    }

    private static bool Zahl(Queue<string> werte, string name, out long zahl, out string fehler)
    {
        fehler = string.Empty;
        zahl = 0;
        if (werte.Count == 0 || !long.TryParse(werte.Dequeue(), NumberStyles.Integer, CultureInfo.InvariantCulture, out zahl) || zahl < 0)
        {
            fehler = $"{name} erwartet eine nicht negative Zahl.";
            return false;
        }

        return true;
    }

    private static bool Text(Queue<string> werte, string name, out string text, out string fehler)
    {
        fehler = werte.Count == 0 ? $"{name} erwartet einen Wert." : string.Empty;
        text = werte.Count == 0 ? string.Empty : werte.Dequeue();
        return fehler.Length == 0;
    }

    private bool SchrankeLesen(string text, out string fehler)
    {
        string[] teile = text.Split(':');
        static int? Wert(string t) => int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) && w >= 0 ? w : null;
        SchrankeA = teile.Length == 2 ? Wert(teile[0]) : null;
        SchrankeB = teile.Length == 2 ? Wert(teile[1]) : null;
        fehler = SchrankeA is null && SchrankeB is null ? "--schranke erwartet z. B. \"1:3\" (A:B, \"?\" für unbekannt)." : string.Empty;
        return fehler.Length == 0;
    }

    private bool Setzen(string arg, Queue<string> werte, out string fehler)
    {
        fehler = string.Empty;
        long zahl;
        string text;
        switch (arg)
        {
            case "--hilfe":
                return false;
            case "--leer":
                Leer = true;
                return true;
            case "--auto":
                Auto = true;
                return true;
            case "--highs":
                Highs = true;
                Auto = true;
                return true;
            case "--nebenher":
                Nebenher = true;
                Highs = true;
                Auto = true;
                return true;
            case "--ohne-varianten":
                OhneVarianten = true;
                return true;
            case "--ohne-c":
                OhneC = true;
                return true;
            case "--neuplanen":
                Neuplanen = true;
                Auto = true;
                return true;
            case "--sekunden" when Zahl(werte, arg, out zahl, out fehler):
                Sekunden = (int)Math.Min(zahl, int.MaxValue);
                return true;
            case "--durchlaeufe" when Zahl(werte, arg, out zahl, out fehler):
                Durchlaeufe = zahl;
                return true;
            case "--kerne" when Zahl(werte, arg, out zahl, out fehler):
                Kerne = (int)Math.Clamp(zahl, 1, 1024);
                return true;
            case "--startwert" when Zahl(werte, arg, out zahl, out fehler):
                Startwert = (int)Math.Min(zahl, int.MaxValue);
                return true;
            case "--intervall" when Zahl(werte, arg, out zahl, out fehler):
                Intervall = (int)Math.Clamp(zahl, 1, 3600);
                return true;
            case "--optionen" when Text(werte, arg, out text, out fehler):
                Optionen = text;
                return true;
            case "--rundenplanung" when Text(werte, arg, out text, out fehler):
                Rundenplanung = Rundenwahl.Lesen(text);
                fehler = Rundenplanung is null ? $"--rundenplanung erwartet {Rundenwahl.Werte}." : string.Empty;
                return Rundenplanung is not null;
            case "--protokoll" when Text(werte, arg, out text, out fehler):
                Protokoll = text;
                return true;
            case "--start" when Text(werte, arg, out text, out fehler):
                Start = text;
                return true;
            case "--plan" when Text(werte, arg, out text, out fehler):
                Plan = text;
                return true;
            case "--ausgabe" when Text(werte, arg, out text, out fehler):
                Ausgabe = text;
                return true;
            case "--stufen" when Text(werte, arg, out text, out fehler):
                Stufen = text;
                fehler = Engine.Inseln.Stufeneinteilung.Lesen(text) is null ? "--stufen erwartet z. B. \"A:Hallenbelegung;B:Sperrtermine\"." : string.Empty;
                return fehler.Length == 0;
            case "--grenzen" when Text(werte, arg, out text, out fehler):
                Grenzen = text;
                return true;
            case "--herausfordern" when Text(werte, arg, out text, out fehler):
                Herausfordern = text;
                fehler = Enum.TryParse(text, out Engine.Inseln.Kostenkriterium k) && Enum.IsDefined(k) ? string.Empty : $"Unbekanntes Kriterium: {text}";
                return fehler.Length == 0;
            case "--schritt" when Text(werte, arg, out text, out fehler):
                Schritt = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double x) && x is > 0 and < 1 ? x : 0;
                fehler = Schritt > 0 ? string.Empty : "--schritt erwartet einen Anteil zwischen 0 und 1, z. B. 0.05.";
                return fehler.Length == 0;
            case "--vorlauf" when Zahl(werte, arg, out zahl, out fehler):
                Vorlauf = (int)Math.Clamp(zahl, 0, 3600);
                return true;
            case "--schrittsekunden" when Zahl(werte, arg, out zahl, out fehler):
                Schrittsekunden = (int)Math.Clamp(zahl, 5, 3600);
                return true;
            case "--schranke" when Text(werte, arg, out text, out fehler):
                return SchrankeLesen(text, out fehler);
            case "--zwischenplaene":
                Zwischenplaene = true;
                return true;
            default:
                if (fehler.Length == 0)
                {
                    fehler = $"Unbekannte Option: {arg}";
                }

                return false;
        }
    }
}
