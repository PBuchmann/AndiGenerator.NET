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
/// Die Ziele der Seite „Ihr Plan“ (Peter, 29.12.2026: „Optimierungsziele konkreter anzeigen“): in der Reihenfolge, in der die Suche sie
/// verfolgt – Pflicht, Wünsche der Vereine, Güte, Feinschliff –, jedes mit seiner Zahl, den Mannschaften, die es trifft, und seiner Schicht
/// in der Summenkurve.
/// </summary>
public static class Zielliste
{
    /// <summary>Der Name der ersten Gruppe.</summary>
    public const string Pflicht = "Pflicht";

    /// <summary>Der Name der zweiten Gruppe.</summary>
    public const string Wuensche = "Wünsche der Vereine";

    /// <summary>Der Name der dritten Gruppe.</summary>
    public const string Guete = "Güte";

    /// <summary>Der Name der vierten Gruppe.</summary>
    public const string Feinschliff = "Feinschliff";

    private const string GueltigeTermine = "Gültige Termine";

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private static readonly (Zielart Art, string Name, string Erklaerung)[] Arten =
    [
        (Zielart.Pflicht, Pflicht, "Muss eingehalten werden; geht vor allem anderen."),
        (Zielart.Wunsch, Wuensche, "Was die Vereine gemeldet haben oder der Verband ihnen zusichert."),
        (Zielart.Guete, Guete, "Macht den Plan für alle Mannschaften gerecht; kommt gleich nach den Wünschen."),
        (Zielart.Feinschliff, Feinschliff, "Wird nur verbessert, wenn darüber nichts schlechter wird."),
    ];

    /// <summary>Bildet Gruppen, Spalten und Kurve.</summary>
    /// <param name="lauf">Der Lauf mit Plan, Kennzahlen und Untergrenzen.</param>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="einteilung">Die Einteilung der Staffel nach dem Verband (Pflicht und Wünsche).</param>
    /// <param name="guete">Was die Suche nach den Wünschen und vor dem Feinschliff senkt.</param>
    /// <param name="vorn">Was die Suche gleich nach der Pflicht senkt; dafür gilt ihre zweite Untergrenze.</param>
    /// <param name="ausweichgrenze">So viele Ausweichtermine sind mindestens nötig.</param>
    /// <param name="gewichtet">Was die Verstöße dieses Plans wiegen.</param>
    /// <param name="wieMeinl">Ob das die geschätzten Strafpunkte des Meinl-Generators sind.</param>
    /// <param name="verlauf">Der Verlauf seit dem ersten Plan.</param>
    /// <param name="zeit">Die Rechenzeit jetzt.</param>
    /// <returns>Das Bild, oder <c>null</c> ohne Plan.</returns>
    public static Zielbild? Bilden(
        Schwerpunktlauf lauf,
        Planbewertung bewertung,
        Staffel staffel,
        Berechnungsoptionen optionen,
        Stufeneinteilung einteilung,
        IReadOnlyCollection<Kostenkriterium> guete,
        IReadOnlyCollection<Kostenkriterium> vorn,
        int ausweichgrenze,
        Planpunkte gewichtet,
        bool wieMeinl,
        Zielverlauf verlauf,
        TimeSpan zeit)
    {
        ArgumentNullException.ThrowIfNull(lauf);
        ArgumentNullException.ThrowIfNull(bewertung);
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(einteilung);
        ArgumentNullException.ThrowIfNull(gewichtet);
        ArgumentNullException.ThrowIfNull(verlauf);
        if (lauf.Merkmale is not { } merkmale || verlauf.Erster is not { } erster || verlauf.Punkte.Count == 0)
        {
            return null;
        }

        Stufenwert zaehlung = einteilung.Zaehlen(bewertung);
        bool pflichtBest = zaehlung.Harte == 0 && einteilung.A.Sum(k => merkmale.Anzahl.GetValueOrDefault(k)) <= (lauf.SchrankeA ?? 0);
        bool vornBest = pflichtBest && lauf.SchrankeB is int unten && lauf.WuenscheVorn <= unten;
        bool Bewiesen(Kostenkriterium k) =>
            (pflichtBest && einteilung.A.Contains(k))
            || (vornBest && vorn.Contains(k))
            || (k == Kostenkriterium.Ausweichtermine && merkmale.Anzahl.GetValueOrDefault(k) <= ausweichgrenze);

        Stufeneinteilung voll = einteilung.Vervollstaendigt();
        Kostenkriterium[] alle = [.. voll.A.Concat(voll.B).Concat(voll.C).Where(k => Stufeneinteilung.HatAnzahl(k)
            && (ZaehltHier(k, bewertung, staffel, optionen, lauf.Plan.Count, merkmale) || verlauf.Punkte.Any(p => p.Punkte.JeKriterium.GetValueOrDefault(k) > 0)))];
        Zielart ArtVon(Kostenkriterium k) => voll.StufeVon(k) switch
        {
            Stufe.A => Zielart.Pflicht,
            Stufe.B => Zielart.Wunsch,
            _ => guete.Contains(k) ? Zielart.Guete : Zielart.Feinschliff,
        };

        // Die kräftigen Farben bekommen die Ziele, die am Anfang offen waren; Nummer 0 der Pflicht gehört den Spielen ohne gültigen Termin.
        Dictionary<Kostenkriterium, Zielfarbe> farben = alle.GroupBy(ArtVon)
            .SelectMany(g => g.OrderBy(k => erster.Anzahl.GetValueOrDefault(k) > 0 ? 0 : 1).Select((k, i) => (Kriterium: k, Farbe: new Zielfarbe(g.Key, g.Key == Zielart.Pflicht ? i + 1 : i))))
            .ToDictionary(x => x.Kriterium, x => x.Farbe);
        string[] namen = [.. bewertung.Mannschaften.Select(m => m.Name)];
        var gruppen = new List<Zielgruppe>();
        foreach ((Zielart art, string name, string erklaerung) in Arten)
        {
            Kostenkriterium[] ks = [.. alle.Where(k => farben[k].Art == art)];
            var offene = new List<Zielzeile>();
            if (art == Zielart.Pflicht && zaehlung.OhneTermin > 0)
            {
                offene.Add(new Zielzeile(GueltigeTermine, Kriteriumserklaerung.OhneTermin, new Zielfarbe(art, 0), verlauf.ErsterOhneTermin, zaehlung.OhneTermin, false, [], []));
            }

            offene.AddRange(ks.Where(k => merkmale.Anzahl.GetValueOrDefault(k) > 0).Select(k => new Zielzeile(
                Planqualitaet.Name(k),
                $"Gezählt wird: {Kriteriumserklaerung.Gezaehlt(k)}.{Environment.NewLine}{Kriteriumserklaerung.Text(k)}",
                farben[k],
                erster.Anzahl.GetValueOrDefault(k),
                merkmale.Anzahl[k],
                Bewiesen(k),
                Zellen(Gerechtigkeit.JeMannschaft(bewertung, k), namen, art, Planqualitaet.Name(k)),
                [k])));
            List<string> erreicht = [.. ks.Where(k => merkmale.Anzahl.GetValueOrDefault(k) == 0).Select(Planqualitaet.Name)];
            if (art == Zielart.Pflicht && zaehlung.OhneTermin == 0)
            {
                erreicht.Insert(0, GueltigeTermine);
            }

            if (offene.Count + erreicht.Count > 0)
            {
                // Zusammen zeigen lassen sich nur Pflicht und Wünsche; in den anderen zählen Tage, Spiele und Wochen durcheinander.
                gruppen.Add(new Zielgruppe(name, erklaerung, art, offene, erreicht, art is Zielart.Pflicht or Zielart.Wunsch ? [.. offene.SelectMany(z => z.Kriterien)] : []));
            }
        }

        return new Zielbild(gruppen, Koepfe(namen, gewichtet, farben), Summe(verlauf, alle, farben, [.. alle.Where(k => Bewiesen(k) || (pflichtBest && lauf.Bewiesen.Contains(k)))], wieMeinl, zeit), farben);
    }

    private static IReadOnlyList<Zielzelle> Zellen(int[] anzahl, string[] namen, Zielart art, string ziel)
    {
        // Unter drei ist auch die höchste Zahl noch blass: Ein einzelner Verstoß soll nicht so dunkel sein wie zehn.
        double hoechstens = anzahl.Length == 0 ? 1 : Math.Max(3, anzahl.Max());
        return [.. anzahl.Select((n, t) => new Zielzelle(art, n, n / hoechstens, $"{namen[t]}: {ziel} {n.ToString("N0", Deutsch)}"))];
    }

    private static List<Mannschaftskopf> Koepfe(string[] namen, Planpunkte gewichtet, Dictionary<Kostenkriterium, Zielfarbe> farben)
    {
        Dictionary<string, string> kurz = Saisonmatrixbau.Kuerzel(namen);
        double[][] lasten = [.. gewichtet.JeMannschaft.Select(je => Arten.Select(a => je.Where(p => farben.TryGetValue(p.Key, out Zielfarbe f) && f.Art == a.Art).Sum(p => p.Value)).ToArray())];
        double hoechste = Math.Max(1, lasten.Select(l => l.Sum()).DefaultIfEmpty(1).Max());
        return [.. namen.Select((n, t) => new Mannschaftskopf(kurz[n], n, t < lasten.Length ? [.. lasten[t].Select(l => l / hoechste)] : []))];
    }

    private static Summenbild Summe(Zielverlauf verlauf, Kostenkriterium[] alle, Dictionary<Kostenkriterium, Zielfarbe> farben, Kostenkriterium[] bewiesen, bool wieMeinl, TimeSpan zeit)
    {
        IReadOnlyList<Summenpunkt> punkte = verlauf.Punkte;
        double ganz = Math.Max(1e-9, punkte[0].Summe);
        Summenschicht Schicht(string name, Zielfarbe farbe, Func<Summenpunkt, double> wert) => new(name, Arten.FirstOrDefault(a => a.Art == farbe.Art).Name ?? string.Empty, farbe, [.. punkte.Select(p => wert(p) / ganz)]);
        Summenschicht[] schichten =
        [
            Schicht(GueltigeTermine, new Zielfarbe(Zielart.Pflicht, 0), p => p.OhneTermin),
            .. alle.OrderBy(k => farben[k].Art).Select(k => Schicht(Planqualitaet.Name(k), farben[k], p => p.Punkte.JeKriterium.GetValueOrDefault(k))),

            // Der Zuschlag für eine ungleiche Verteilung und was der Meinl-Generator sonst noch zählt (letzter Spieltag).
            Schicht("Ungleiche Verteilung und letzter Spieltag", new Zielfarbe(Zielart.Verteilung, 0), p => Math.Max(0, p.Punkte.Summe - alle.Sum(k => p.Punkte.JeKriterium.GetValueOrDefault(k)))),
        ];
        double jetzt = punkte[^1].Summe;
        double unvermeidbar = 100 * bewiesen.Sum(k => punkte[^1].Punkte.JeKriterium.GetValueOrDefault(k)) / ganz;
        double rest = 100 * jetzt / ganz;
        string weniger = string.Create(Deutsch, $"{(rest < 5 ? Math.Floor(10 * (100 - rest)) / 10 : Math.Round(100 - rest)):0.#} % weniger");
        return new Summenbild(
            [.. punkte.Select(p => p.Zeit)],
            zeit,
            [.. schichten.Where(s => s.Werte.Any(w => w > 0))],
            wieMeinl ? "Strafpunkte wie im Meinl-Generator (geschätzt)" : "Was noch offen ist, nach Wichtigkeit gewichtet",
            wieMeinl ? string.Create(Deutsch, $"etwa {jetzt:N0}") : weniger,
            wieMeinl ? weniger : "als am Anfang")
        {
            Punkte = wieMeinl ? ganz : null,
            Fein = Feinbild.Bilden(punkte, farben, wieMeinl, zeit),
            Unvermeidbar = unvermeidbar >= 0.5 ? string.Create(Deutsch, $"{unvermeidbar:0} % unvermeidbar") : string.Empty,
        };
    }

    /// <summary>Ob ein Kriterium in dieser Staffel eine Rolle spielt; sonst stünde es als erreicht da, obwohl es nichts zu erreichen gab.</summary>
    private static bool ZaehltHier(Kostenkriterium k, Planbewertung bewertung, Staffel staffel, Berechnungsoptionen optionen, int spiele, Planmerkmale merkmale) =>
        merkmale.Anzahl.GetValueOrDefault(k) > 0
        || (Stufeneinteilung.Beruecksichtigt(k, optionen)
            && Normalurteil.Gelegenheiten(k, bewertung, spiele) > 0
            && k switch
            {
                Kostenkriterium.Auswaertskoppel => staffel.Mannschaften.Any(m => m.Auswaertskoppeln.Count > 0),
                Kostenkriterium.SperrtermineViele => bewertung.Zusatz?.VieleSperrtermine?.Any(v => v) ?? false,
                _ => true,
            });
}
