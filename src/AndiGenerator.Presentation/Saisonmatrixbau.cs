// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Presentation;

/// <summary>
/// Baut die Saisonmatrix (Peter, 28.11.2026) aus dem Plan und den Fundstellen der Bewertung: je Mannschaft eine Zeile, je
/// Woche eine Zelle mit den Spielen, jeder Verstoß an den Spielen, die ihn verursachen.
/// </summary>
public static class Saisonmatrixbau
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private static readonly DateTime DelphiNull = new(1899, 12, 30, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>Vereinskürzel, die nicht zum Kurznamen taugen.</summary>
    private static readonly HashSet<string> Vorsilben = new(StringComparer.OrdinalIgnoreCase)
    {
        "TTC", "TTV", "TTF", "TTG", "TTSG", "TSV", "TV", "SV", "SC", "FC", "TuS", "TSG", "DJK", "SG", "SpVgg", "VfL", "VfB", "VfR", "TuRa",
        "MTV", "ESV", "PSV", "BSV", "SSV", "TG", "TB", "TTSV", "TC", "SKG", "KSV", "ASV", "FSV", "1.", "SpG", "TTA",
    };

    /// <summary>Die Kriterien, deren Verstöße an Terminen hängen, mit ihrem Zeichen.</summary>
    private static readonly IReadOnlyDictionary<Kostenkriterium, Saisonzeichen> MitTermin =
        new Dictionary<Kostenkriterium, Saisonzeichen>
        {
            [Kostenkriterium.Hallenbelegung] = Saisonzeichen.Rahmen,
            [Kostenkriterium.ParalleleSpiele] = Saisonzeichen.Rahmen,
            [Kostenkriterium.GleicheHeimtermine] = Saisonzeichen.Rahmen,
            [Kostenkriterium.Sperrtermine] = Saisonzeichen.Rahmen,
            [Kostenkriterium.SperrtermineViele] = Saisonzeichen.Rahmen,
            [Kostenkriterium.Ausweichtermine] = Saisonzeichen.Rahmen,
            [Kostenkriterium.SechzigKilometerRegel] = Saisonzeichen.Rahmen,
            [Kostenkriterium.Setzliste] = Saisonzeichen.Rahmen,
            [Kostenkriterium.UngleichHeimAuswaerts] = Saisonzeichen.Rahmen,
            [Kostenkriterium.WechselSerie] = Saisonzeichen.Rahmen,
            [Kostenkriterium.Pflichtspieltage] = Saisonzeichen.Luecke,
            [Kostenkriterium.WechselFenster] = Saisonzeichen.Unterstrich,
            [Kostenkriterium.DreiTageAbstand] = Saisonzeichen.Punkt,
            [Kostenkriterium.ZweiSpieleProWoche] = Saisonzeichen.Doppel,
            [Kostenkriterium.Spielverteilung] = Saisonzeichen.Luecke,
            [Kostenkriterium.AbstandHeimAuswaerts] = Saisonzeichen.Ecke,
        };

    /// <summary>Baut die Matrix.</summary>
    /// <param name="plan">Die Spiele des Plans.</param>
    /// <param name="mannschaften">Die Mannschaften in der Reihenfolge der Bewertung.</param>
    /// <param name="fundstellen">Wo die Verstöße liegen (<see cref="Referenzbewertung.Fundstellen"/>).</param>
    /// <param name="pausen">Je Mannschaft ihre zu langen Pausen (Delphi-Datum, aus der Bewertung), oder <c>null</c>.</param>
    /// <param name="einteilung">Die Einteilung der Kriterien (Gewicht; nicht eingeteilte erscheinen nicht).</param>
    /// <param name="anzahlen">Die Verstöße je Kriterium, wie die Bewertung sie zählt.</param>
    /// <param name="ausgeblendet">Arten, die die Matrix nicht zeigen soll.</param>
    /// <param name="vorher">Die Matrix des vorigen Plans (für das grüne Aufblitzen), oder <c>null</c>.</param>
    /// <param name="vorschlaege">Je Kriterium ein Vorschlag, es wichtiger zu machen (Pfeile), oder <c>null</c>.</param>
    /// <param name="vieleSperrtermine">Je Mannschaft, ob ihre Sperrtermine als Wunsch zählen (<see cref="Sperrterminregel"/>), oder <c>null</c>.</param>
    /// <param name="optionen">Die Optionen (nicht berücksichtigte Kriterien erscheinen nicht), oder <c>null</c> für alle.</param>
    /// <returns>Die Matrix; leer, wenn kein Spiel einen Termin hat.</returns>
    public static Saisonmatrix Bauen(
        IReadOnlyList<Spiel> plan,
        IReadOnlyList<string> mannschaften,
        IReadOnlyList<Fundstelle> fundstellen,
        IReadOnlyList<IReadOnlyList<(double Start, double Ende)>>? pausen,
        Stufeneinteilung einteilung,
        IReadOnlyDictionary<Kostenkriterium, int> anzahlen,
        IReadOnlySet<Kostenkriterium> ausgeblendet,
        Saisonmatrix? vorher,
        IReadOnlyDictionary<Kostenkriterium, Verschiebevorschlag>? vorschlaege = null,
        IReadOnlyList<bool>? vieleSperrtermine = null,
        Berechnungsoptionen? optionen = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(mannschaften);
        ArgumentNullException.ThrowIfNull(fundstellen);
        ArgumentNullException.ThrowIfNull(einteilung);
        ArgumentNullException.ThrowIfNull(anzahlen);
        ArgumentNullException.ThrowIfNull(ausgeblendet);

        // Wie die Tachos (Planqualitaet): Nicht eingeteilte Kriterien zählen in C.
        einteilung = einteilung.Vervollstaendigt();
        var eingeteilt = new HashSet<Kostenkriterium>(einteilung.A.Concat(einteilung.B).Concat(einteilung.C));
        List<Spiel> terminiert = [.. plan.Where(s => s.Zeitpunkt is not null)];
        if (terminiert.Count == 0)
        {
            return new Saisonmatrix([], [], []);
        }

        DateOnly erster = Montag(terminiert.Min(s => s.Zeitpunkt!.Value));
        DateOnly letzter = Montag(terminiert.Max(s => s.Zeitpunkt!.Value));
        List<DateOnly> wochen = [];
        for (DateOnly w = erster; w <= letzter; w = w.AddDays(7))
        {
            wochen.Add(w);
        }

        // Alle Verstöße mit Termin (Fundstellen und Pausen), nur eingeteilte Kriterien.
        List<(string Mannschaft, Saisonmarke Marke, DateOnly Von, DateOnly Bis)> alle = [];
        foreach (Fundstelle f in fundstellen)
        {
            Kostenkriterium k = Kriterium(f);
            int t = mannschaften.ToList().IndexOf(f.Mannschaft);
            if (k == Kostenkriterium.Sperrtermine && vieleSperrtermine is not null && t >= 0 && t < vieleSperrtermine.Count && vieleSperrtermine[t])
            {
                k = Kostenkriterium.SperrtermineViele;
            }

            if (eingeteilt.Contains(k) && MitTermin.TryGetValue(k, out Saisonzeichen zeichen))
            {
                alle.Add((f.Mannschaft, new Saisonmarke(k, einteilung.StufeVon(k), zeichen, f.Text), DateOnly.FromDateTime(f.Von), DateOnly.FromDateTime(f.Bis)));
            }
        }

        if (pausen is not null && eingeteilt.Contains(Kostenkriterium.Spielverteilung))
        {
            for (int t = 0; t < Math.Min(pausen.Count, mannschaften.Count); t++)
            {
                foreach ((double start, double ende) in pausen[t])
                {
                    DateOnly von = DateOnly.FromDateTime(DelphiNull.AddDays(Math.Floor(start)));
                    DateOnly bis = DateOnly.FromDateTime(DelphiNull.AddDays(Math.Floor(ende)));
                    int tage = bis.DayNumber - von.DayNumber;
                    string text = string.Create(Deutsch, $"{tage / 7} Wochen ohne Spiel ({von:dd.MM.} bis {bis:dd.MM.})");
                    alle.Add((mannschaften[t], new Saisonmarke(Kostenkriterium.Spielverteilung, einteilung.StufeVon(Kostenkriterium.Spielverteilung), Saisonzeichen.Luecke, text), von, bis));
                }
            }
        }

        Dictionary<string, string> kuerzel = Kuerzel(mannschaften);
        var zeilen = new List<Saisonzeile>();
        foreach (string m in mannschaften)
        {
            List<(Saisonmarke Marke, DateOnly Von, DateOnly Bis)> eigene = [.. alle.Where(a => a.Mannschaft == m).Select(a => (a.Marke, a.Von, a.Bis))];
            List<Spiel> spiele = [.. terminiert.Where(s => s.Heim == m || s.Gast == m).OrderBy(s => s.Zeitpunkt)];
            Saisonzeile? alt = vorher?.Zeilen.FirstOrDefault(z => z.Mannschaft == m);
            var zellen = new List<Saisonzelle>();
            foreach (DateOnly montag in wochen)
            {
                DateOnly sonntag = montag.AddDays(6);
                List<Spiel> hier = [.. spiele.Where(s => Montag(s.Zeitpunkt!.Value) == montag)];
                List<Saisonmarke> marken = [.. eigene.Where(e => Trifft(e.Marke.Zeichen, e.Von, e.Bis, montag, sonntag, hier.Count > 0)).Select(e => e.Marke)];
                HashSet<DateOnly> unterstrichen =
                [
                    .. eigene.Where(e => e.Marke.Zeichen == Saisonzeichen.Unterstrich && !ausgeblendet.Contains(e.Marke.Kriterium)).Select(e => e.Von),
                ];
                List<Saisonspiel> eintraege =
                [
                    .. hier.Select(s =>
                    {
                        bool heim = s.Heim == m;
                        string gegner = heim ? s.Gast : s.Heim;
                        return new Saisonspiel(s.Zeitpunkt!.Value, heim, gegner, kuerzel.GetValueOrDefault(gegner, gegner), unterstrichen.Contains(DateOnly.FromDateTime(s.Zeitpunkt.Value)));
                    }),
                ];
                int vorherige = alt?.Zellen.FirstOrDefault(z => z.Montag == montag)?.Verstoesse ?? 0;
                zellen.Add(new Saisonzelle(montag, eintraege, [.. marken.Where(x => !ausgeblendet.Contains(x.Kriterium))], marken.Count, alt is not null && eintraege.Count > 0 && marken.Count < vorherige));
            }

            zeilen.Add(new Saisonzeile(m, eigene.Count, zellen));
        }

        // Alle Kriterien mit Anzahl in der Reihenfolge der Einteilung (Peter, 29.11.2026: unter den Tachos alle zeigen und
        // verschiebbar machen); was an keinem Termin hängt, steht nicht in der Matrix, hat aber einen Schalter.
        List<Saisonart> arten =
        [
            .. einteilung.A.Concat(einteilung.B).Concat(einteilung.C)
                .Distinct()
                .Where(k => Stufeneinteilung.HatAnzahl(k) && (optionen is null || Stufeneinteilung.Beruecksichtigt(k, optionen)))
                .Select(k => new Saisonart(k, einteilung.StufeVon(k), Planqualitaet.Name(k), Math.Max(anzahlen.GetValueOrDefault(k), 0), MitTermin.GetValueOrDefault(k, Saisonzeichen.Rahmen), !ausgeblendet.Contains(k))
                {
                    OhneTermin = !MitTermin.ContainsKey(k),
                    Vorschlag = vorschlaege?.GetValueOrDefault(k),
                }),
        ];
        return new Saisonmatrix(wochen, zeilen, [.. arten.OrderBy(a => a.Stufe)]);
    }

    /// <summary>Der Montag der Woche eines Termins.</summary>
    /// <param name="zeitpunkt">Der Termin.</param>
    /// <returns>Der Montag.</returns>
    public static DateOnly Montag(DateTime zeitpunkt)
    {
        var tag = DateOnly.FromDateTime(zeitpunkt);
        return tag.AddDays(-(((int)tag.DayOfWeek + 6) % 7));
    }

    /// <summary>Kurznamen der Mannschaften: drei Buchstaben des ersten kennzeichnenden Worts, dazu die Mannschaftsnummer.</summary>
    /// <param name="mannschaften">Die Namen.</param>
    /// <returns>Je Name sein Kurzname (eindeutig).</returns>
    public static Dictionary<string, string> Kuerzel(IReadOnlyList<string> mannschaften)
    {
        ArgumentNullException.ThrowIfNull(mannschaften);
        for (int laenge = 3; laenge <= 8; laenge++)
        {
            var ergebnis = mannschaften.Distinct(StringComparer.Ordinal).ToDictionary(m => m, m => Kurz(m, laenge), StringComparer.Ordinal);
            if (ergebnis.Values.Distinct(StringComparer.Ordinal).Count() == ergebnis.Count)
            {
                return ergebnis;
            }
        }

        return mannschaften.Distinct(StringComparer.Ordinal).ToDictionary(m => m, m => m, StringComparer.Ordinal);
    }

    /// <summary>
    /// Das Kriterium einer Fundstelle: Die Doppel des Wechsels H/A (ersetzt, Peter, 30.11. und 01.12.2026) zählen als
    /// <see cref="Kostenkriterium.WechselFenster"/> – jedes Doppel ist ein Verstoß, streng wie im Fenster (dort außer nach vier
    /// Wochen Pause und mehr).
    /// </summary>
    private static Kostenkriterium Kriterium(Fundstelle f) => f.Art == Domain.Optionen.MannschaftsKostenart.WechselHeimAuswaerts
        ? Kostenkriterium.WechselFenster
        : (Kostenkriterium)(int)f.Art;

    private static string Kurz(string name, int laenge)
    {
        string verein = Terminplanauswertung.OhneMannschaftsnummer(name);
        string nummer = name.Length > verein.Length ? name[verein.Length..].Trim() : string.Empty;
        string[] woerter = verein.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string wort = woerter.FirstOrDefault(w => !Vorsilben.Contains(w) && w.Any(char.IsLetter)) ?? (woerter.Length > 0 ? woerter[^1] : name);
        string kurz = wort.Length <= laenge ? wort : wort[..laenge];
        return nummer.Length == 0 ? kurz : kurz + " " + nummer;
    }

    /// <summary>Ob ein Verstoß in eine Woche fällt: Lücken über alle Wochen dazwischen (ohne Spiel), sonst an seinen Spieltagen.</summary>
    private static bool Trifft(Saisonzeichen zeichen, DateOnly von, DateOnly bis, DateOnly montag, DateOnly sonntag, bool mitSpiel)
    {
        if (zeichen == Saisonzeichen.Luecke)
        {
            return von <= sonntag && bis >= montag && (!mitSpiel || (von < montag && bis > sonntag));
        }

        return (von >= montag && von <= sonntag) || (bis >= montag && bis <= sonntag);
    }
}
