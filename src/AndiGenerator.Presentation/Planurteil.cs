// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Presentation;

/// <summary>
/// Wie gut ein Plan der Seite „Ihr Plan“ ist (Peter, 25.12.2026: „Wir brauchen eine Standanzeige, die etwas aussagt, die zumindest
/// aussagt, ob der Plan gut ist“): ein Urteil und je Stufe, was offen ist und ob es besser ginge. Pflicht und Wünsche misst es an der
/// Untergrenze; für das Übrige gibt es keine, dort zählt, ob es je Mannschaft im Schnitt auffällig viel ist. Die Prozente der Tachos
/// (<see cref="Normalurteil"/>) taugen dafür nicht: Sie stuften schlechtere Pläne höher ein.
/// </summary>
/// <param name="Text">Das Urteil, z. B. „Sehr guter Plan“.</param>
/// <param name="Gut">Ob der Plan gut ist (grün).</param>
/// <param name="Gruende">Je Stufe eine Zeile.</param>
public sealed record Planurteil(string Text, bool Gut, IReadOnlyList<string> Gruende)
{
    /// <summary>Höchstens so viel im Schnitt je Mannschaft ist unauffällig (der Heim-/Auswärtswechsel zählt nach der Zahl der Spiele).</summary>
    private static readonly (Kostenkriterium Kriterium, double Hoechstens)[] Unauffaellig =
    [
        (Kostenkriterium.WechselSerie, 0.2),
        (Kostenkriterium.UngleichHeimAuswaerts, 0.2),
        (Kostenkriterium.DreiTageAbstand, 1),
        (Kostenkriterium.ZweiSpieleProWoche, 1),
        (Kostenkriterium.AbstandHeimAuswaerts, 0.5),
        (Kostenkriterium.Spielverteilung, 14),
    ];

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Holt einen Wert, der angibt, ob alle Spiele gültige Termine haben.</summary>
    public bool Spielbar { get; init; } = true;

    /// <summary>Holt die Antwort auf „Geht es theoretisch noch besser?“ (Peter, 26.12.2026).</summary>
    public string Besser { get; init; } = string.Empty;

    /// <summary>Holt, was über den Plan zu sagen ist: was bewiesen nicht besser geht und was auffällt.</summary>
    public string Satz { get; init; } = string.Empty;

    /// <summary>Beurteilt den Plan eines Laufs.</summary>
    /// <param name="lauf">Der Lauf mit seinen Untergrenzen.</param>
    /// <param name="bewertung">Die Bewertung seines Plans.</param>
    /// <param name="einteilung">Die Einteilung der Staffel (der Maßstab, nicht die des Schwerpunkts).</param>
    /// <param name="untenPflicht">
    /// Bewiesene Untergrenze der Pflicht nach dieser Einteilung (aus dem Grundplan, sie gilt für alle Pläne; die eigene eines Schwerpunkts
    /// zählt auch, was er zur Pflicht macht), oder <c>null</c>.
    /// </param>
    /// <param name="ausweichgrenze">So viele Ausweichtermine sind mindestens nötig (<see cref="Ausweichgrenze"/>).</param>
    /// <param name="vorn">Die Kriterien, die der Lauf nach der Pflicht zuerst senkt (Stufe B seiner Einteilung); für sie gilt seine Untergrenze.</param>
    /// <returns>Das Urteil.</returns>
    public static Planurteil Bilden(Schwerpunktlauf lauf, Planbewertung bewertung, Stufeneinteilung einteilung, int? untenPflicht, int ausweichgrenze, IReadOnlyList<Kostenkriterium> vorn)
    {
        ArgumentNullException.ThrowIfNull(lauf);
        ArgumentNullException.ThrowIfNull(bewertung);
        ArgumentNullException.ThrowIfNull(einteilung);
        ArgumentNullException.ThrowIfNull(vorn);
        double[] anzahl = Stufeneinteilung.Anzahlen(bewertung).Anzahl;
        int Summe(IEnumerable<Kostenkriterium> ks) => (int)Math.Round(ks.Where(Stufeneinteilung.HatAnzahl).Sum(k => anzahl[(int)k]));
        int harte = einteilung.Zaehlen(bewertung).Harte;
        int pflicht = Summe(einteilung.A);
        int wuensche = Summe(einteilung.B);
        bool pflichtBest = harte == 0 && (pflicht == 0 || pflicht <= untenPflicht);

        // Die Untergrenze des Lösers für die Wünsche gilt nur für den Plan, der sie zuerst erfüllt, und beide nur, wenn die Pflicht stimmt.
        // Zählt der Lauf vorn auch anderes mit, sagt sie über die Wünsche allein nichts.
        bool ausLoeser = lauf.Schwerpunkt == Schwerpunkt.Wuensche && lauf.SchrankeB is not null && vorn.Where(Stufeneinteilung.HatAnzahl).All(einteilung.B.Contains);
        int geprueft = ausLoeser ? lauf.SchrankeB!.Value : 0;
        int unten = pflichtBest ? Math.Max(ausweichgrenze, geprueft) : 0;
        bool wuenscheBest = pflichtBest && wuensche <= unten;

        int spiele = Math.Max(1, lauf.Plan.Count);
        Kostenkriterium[] oft = Auffaellig(anzahl, einteilung, bewertung.Mannschaften.Count, spiele);
        string auffaellig = string.Join(", ", oft.Select(k => string.Create(Deutsch, $"{Name(k)} {anzahl[(int)k] / Math.Max(1, bewertung.Mannschaften.Count):0.#} je Mannschaft")));
        (string text, bool gut) = (harte, pflichtBest, wuenscheBest) switch
        {
            (> 0, _, _) => ("Noch nicht spielbar", false),
            (_, true, true) when auffaellig.Length == 0 => ("Sehr guter Plan", true),
            (_, true, true) => ("Guter Plan", true),
            (_, true, false) when wuensche - unten <= 0.1 * spiele => ("Guter Plan", true),
            _ when pflicht - (untenPflicht ?? 0) <= 0.05 * spiele => ("Brauchbarer Plan", false),
            _ => ("Noch kein guter Plan", false),
        };
        var gruende = new List<string>();
        if (harte > 0)
        {
            gruende.Add(harte == 1 ? "1 Spiel hat noch keinen gültigen Termin" : string.Create(Deutsch, $"{harte} Spiele haben noch keinen gültigen Termin"));
        }

        gruende.Add("Pflicht: " + Zeile(pflicht, pflichtBest, untenPflicht ?? 0, "ganz erfüllt", "verletzt"));
        gruende.Add("Wünsche: " + Zeile(wuensche, wuenscheBest, unten, "alle erfüllt", "offen"));
        gruende.Add(auffaellig.Length == 0 ? "Übriges: unauffällig" : "Auffällig: " + auffaellig);
        return new Planurteil(text, gut, gruende)
        {
            Spielbar = harte == 0,
            Besser = Aussicht(lauf, harte, pflichtBest, wuenscheBest && auffaellig.Length == 0, vorn, anzahl),
            Satz = Fazit(lauf, harte, pflicht, pflichtBest, vorn, anzahl) + (oft.Length == 0 ? string.Empty : $" Auffällig oft: {string.Join(", ", oft.Select(Kurz))}."),
        };
    }

    /// <summary>
    /// Ob es theoretisch noch besser ginge. Bewiesen ist nur die Pflicht und das, was der Lauf danach zuerst senkt; für alles Übrige gibt
    /// es keine Untergrenze, dort bleibt es bei „vielleicht“.
    /// </summary>
    private static string Aussicht(Schwerpunktlauf lauf, int harte, bool pflichtBest, bool allesBest, IReadOnlyList<Kostenkriterium> vorn, double[] anzahl)
    {
        // Nur was in diesem Plan vorkommt; ist gar nichts offen, alles (dann ist genau das erreicht).
        Kostenkriterium[] offen = [.. vorn.Where(k => anzahl[(int)k] > 0)];
        string ziel = Schwerpunkte.Hauptziel(offen.Length > 0 ? offen : vorn);
        return (harte, pflichtBest, allesBest, lauf.SchrankeB) switch
        {
            (> 0, _, _, _) => "Ja, es fehlen noch gültige Termine.",
            (_, _, true, _) => "Nein, kaum noch.",
            (_, false, _, _) => "Vielleicht, auch bei der Pflicht.",
            _ when Bewiesen(lauf, anzahl) is { Length: > 0 } bewiesen => $"{bewiesen}: nein, das ist bewiesen. Beim Übrigen vielleicht.",
            _ when lauf.Bewiesen.Count > 0 => "Vielleicht, aber nur noch beim Feinschliff.",
            (_, _, _, int unten) when ziel.Length > 0 && lauf.WuenscheVorn <= unten => $"{ziel}: nein, das ist bewiesen. Beim Übrigen vielleicht.",
            (_, _, _, > 0) when ziel.Length > 0 => string.Create(Deutsch, $"Vielleicht. {ziel}: {lauf.WuenscheVorn} offen, sicher nötig sind {lauf.SchrankeB}."),
            _ => "Vielleicht, das ist nicht bewiesen.",
        };
    }

    /// <summary>Was der Plan erreicht und was bewiesen nicht besser geht.</summary>
    private static string Fazit(Schwerpunktlauf lauf, int harte, int pflicht, bool pflichtBest, IReadOnlyList<Kostenkriterium> vorn, double[] anzahl)
    {
        if (harte > 0)
        {
            return harte == 1 ? "1 Spiel hat noch keinen gültigen Termin." : string.Create(Deutsch, $"{harte} Spiele haben noch keinen gültigen Termin.");
        }

        Kostenkriterium[] offen = [.. vorn.Where(k => anzahl[(int)k] > 0)];
        bool vornBest = pflichtBest && offen.Length > 0 && lauf.SchrankeB is int unten && lauf.WuenscheVorn <= unten;
        string bewiesen = Bewiesen(lauf, anzahl);
        if (bewiesen.Length == 0 && vornBest)
        {
            bewiesen = Schwerpunkte.Hauptziel(offen);
        }

        return (pflicht, pflichtBest, bewiesen.Length > 0) switch
        {
            (_, false, _) => "Auch bei der Pflicht geht es vielleicht noch besser.",
            (0, _, true) => $"Die Pflicht ist ganz erfüllt. Bewiesen so gut, wie es geht: {bewiesen}.",
            (_, _, true) => $"Bewiesen so gut, wie es geht: Pflicht, {bewiesen}.",
            (0, _, _) => "Die Pflicht ist ganz erfüllt.",
            _ => "Die Pflicht ist bewiesen so gut, wie es geht.",
        };
    }

    /// <summary>Wobei es zusammen bewiesen nicht besser geht (nur was im Plan offen ist), z. B. „Koppeln und lange Serien“; leer ohne Beweis.</summary>
    private static string Bewiesen(Schwerpunktlauf lauf, double[] anzahl)
    {
        string[] namen = [.. lauf.Bewiesen.Where(k => anzahl[(int)k] > 0).Order().Select(k => k switch
        {
            Kostenkriterium.Auswaertskoppel => "Koppeln",
            Kostenkriterium.WechselSerie => "lange Serien",
            _ => Planqualitaet.Name(k),
        })];
        return namen.Length < 2 ? string.Concat(namen) : string.Join(", ", namen[..^1]) + " und " + namen[^1];
    }

    /// <summary>Was unter den Kriterien der Stufe C im Schnitt je Mannschaft auffällig oft vorkommt, oder leer.</summary>
    private static Kostenkriterium[] Auffaellig(double[] anzahl, Stufeneinteilung einteilung, int mannschaften, int spiele)
    {
        double jeMannschaft = 2.0 * spiele / Math.Max(1, mannschaften);
        return
        [
            .. Unauffaellig
                .Prepend((Kriterium: Kostenkriterium.WechselFenster, Hoechstens: jeMannschaft / 6))
                .Where(u => einteilung.C.Contains(u.Kriterium) && anzahl[(int)u.Kriterium] / Math.Max(1, mannschaften) > u.Hoechstens)
                .Select(u => u.Kriterium),
        ];
    }

    private static string Kurz(Kostenkriterium k) => k switch
    {
        Kostenkriterium.WechselFenster => "zweimal zu Hause oder auswärts hintereinander",
        Kostenkriterium.WechselSerie => "lange Serien",
        Kostenkriterium.Spielverteilung => "lange Pausen",
        Kostenkriterium.AbstandHeimAuswaerts => "Hin- und Rückspiel zu nah beieinander",
        Kostenkriterium.DreiTageAbstand or Kostenkriterium.ZweiSpieleProWoche => "zu enge Spiele",
        _ => Planqualitaet.Name(k),
    };

    private static string Name(Kostenkriterium k) => k switch
    {
        Kostenkriterium.Spielverteilung => "Tage zu lange Pausen",
        Kostenkriterium.AbstandHeimAuswaerts => "Hin- und Rückspiel zu nah",
        _ => Planqualitaet.Name(k),
    };

    private static string Zeile(int offen, bool best, int unten, string erfuellt, string wort) => (offen, best) switch
    {
        (0, _) => erfuellt,
        (_, true) => string.Create(Deutsch, $"{offen} {wort}, weniger geht nicht"),
        _ when unten > 0 => string.Create(Deutsch, $"{offen} {wort}, mindestens {unten} {(unten == 1 ? "ist" : "sind")} nötig"),
        _ => string.Create(Deutsch, $"{offen} {wort}, vielleicht geht es besser"),
    };
}
