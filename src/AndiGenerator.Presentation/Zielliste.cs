// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Ziele der Seite „Ihr Plan“ (Peter, 29.12.2026: „Optimierungsziele konkreter anzeigen“): in der Reihenfolge, in der die Suche sie
/// verfolgt – Pflicht, Wünsche der Vereine, Güte, Feinschliff –, jedes mit seiner Zahl, den Mannschaften, die es trifft, und seiner Schicht
/// in der Kurve.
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

    /// <summary>In dieser Reihenfolge bekommen die Ziele einer Gruppe ihre Farbe; so behält jedes in allen Klassen und Läufen dieselbe.</summary>
    private static readonly Kostenkriterium[] Farbfolge =
    [
        Kostenkriterium.Auswaertskoppel,
        Kostenkriterium.ParalleleSpiele,
        Kostenkriterium.HeimkoppelWennMoeglich,
        Kostenkriterium.WechselSerie,
        Kostenkriterium.DreiTageAbstand,
        Kostenkriterium.WechselFenster,
        Kostenkriterium.ZweiSpieleProWoche,
        Kostenkriterium.Spielverteilung,
        Kostenkriterium.AbstandHeimAuswaerts,

        // Pflicht
        Kostenkriterium.Hallenbelegung,
        Kostenkriterium.Pflichtspieltage,
        Kostenkriterium.Sperrtermine,
        Kostenkriterium.Heimkoppel,
    ];

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private static readonly (Zielart Art, string Name, string Erklaerung)[] Arten =
    [
        (Zielart.Pflicht, Pflicht, "Muss eingehalten werden; geht vor allem anderen."),
        (Zielart.Wunsch, Wuensche, "Was die Vereine gemeldet haben oder der Verband ihnen zusichert."),
        (Zielart.Guete, Guete, "Macht den Plan für alle Mannschaften gerecht; kommt gleich nach den Wünschen."),
        (Zielart.Feinschliff, Feinschliff, "Wird nur verbessert, wenn darüber nichts schlechter wird."),
    ];

    /// <summary>Bei welchen Kriterien bewiesen ist, dass es nicht besser geht.</summary>
    /// <param name="lauf">Der Lauf mit Kennzahlen und Untergrenzen.</param>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <param name="einteilung">Die Einteilung der Staffel nach dem Verband.</param>
    /// <param name="vorn">Was die Suche gleich nach der Pflicht senkt; dafür gilt ihre zweite Untergrenze.</param>
    /// <param name="ausweichgrenze">So viele Ausweichtermine sind mindestens nötig.</param>
    /// <returns>Die Kriterien und wie oft sie in diesem Plan vorkommen.</returns>
    public static IReadOnlyDictionary<Kostenkriterium, int> Bewiesen(Schwerpunktlauf lauf, Planbewertung bewertung, Stufeneinteilung einteilung, IReadOnlyCollection<Kostenkriterium> vorn, int ausweichgrenze)
    {
        ArgumentNullException.ThrowIfNull(lauf);
        ArgumentNullException.ThrowIfNull(einteilung);
        ArgumentNullException.ThrowIfNull(vorn);
        if (lauf.Merkmale is not { } merkmale)
        {
            return new Dictionary<Kostenkriterium, int>();
        }

        bool pflichtBest = einteilung.Zaehlen(bewertung).Harte == 0 && lauf.SchrankeA is int muss && einteilung.A.Sum(k => merkmale.Anzahl.GetValueOrDefault(k)) <= muss;
        bool vornBest = pflichtBest && lauf.SchrankeB is int unten && lauf.WuenscheVorn <= unten;
        return Enum.GetValues<Kostenkriterium>()
            .Where(k => (pflichtBest && (einteilung.A.Contains(k) || lauf.Bewiesen.Contains(k)))
                || (vornBest && vorn.Contains(k))
                || (k == Kostenkriterium.Ausweichtermine && merkmale.Anzahl.GetValueOrDefault(k) > 0 && merkmale.Anzahl[k] <= ausweichgrenze))
            .ToDictionary(k => k, k => merkmale.Anzahl.GetValueOrDefault(k));
    }

    /// <summary>Bildet Gruppen, Spalten und Kurve.</summary>
    /// <param name="lauf">Der Lauf mit Plan, Kennzahlen und Untergrenzen.</param>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="einteilung">Die Einteilung der Staffel nach dem Verband (Pflicht und Wünsche).</param>
    /// <param name="guete">Was die Suche nach den Wünschen und vor dem Feinschliff senkt.</param>
    /// <param name="gewichtet">Was die Verstöße dieses Plans je Mannschaft wiegen.</param>
    /// <param name="bewiesen">Bei welchen Kriterien bewiesen ist, dass es nicht besser geht (<see cref="Bewiesen"/>).</param>
    /// <param name="verlauf">Der Verlauf des Laufs seit dem ersten Plan; der gezeigte Plan kann aus einem früheren sein.</param>
    /// <param name="zeit">Die Rechenzeit jetzt.</param>
    /// <returns>Das Bild, oder <c>null</c> ohne Plan.</returns>
    public static Zielbild? Bilden(
        Schwerpunktlauf lauf,
        Planbewertung bewertung,
        Staffel staffel,
        Berechnungsoptionen optionen,
        Stufeneinteilung einteilung,
        IReadOnlyCollection<Kostenkriterium> guete,
        Planpunkte gewichtet,
        IReadOnlyDictionary<Kostenkriterium, int> bewiesen,
        Zielverlauf verlauf,
        TimeSpan zeit)
    {
        ArgumentNullException.ThrowIfNull(lauf);
        ArgumentNullException.ThrowIfNull(bewertung);
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(einteilung);
        ArgumentNullException.ThrowIfNull(gewichtet);
        ArgumentNullException.ThrowIfNull(bewiesen);
        ArgumentNullException.ThrowIfNull(verlauf);
        if (lauf.Merkmale is not { } merkmale || verlauf.Erster is not { } erster || verlauf.Punkte.Count == 0)
        {
            return null;
        }

        Stufenwert zaehlung = einteilung.Zaehlen(bewertung);
        IReadOnlyList<Gruppengrenze> jeGruppe = verlauf.Grenzen.Count == 0 ? [] : verlauf.Grenzen[^1].JeGruppe;
        IReadOnlyDictionary<Kostenkriterium, double> grenzen = Zielgrenzen.Verteilen(jeGruppe, bewiesen, merkmale.Anzahl);
        int? Grenze(Kostenkriterium k) => Kurvenbau.Ganz(grenzen.GetValueOrDefault(k)) is > 0 and int g ? g : null;

        Stufeneinteilung voll = einteilung.Vervollstaendigt();

        // In der Reihenfolge ihrer Wichtigkeit: Koppeln vor parallelen Spielen, auch wenn das Profil beide als Wunsch führt.
        Kostenkriterium[] alle =
        [
            .. voll.A.Concat(voll.B).Concat(voll.C)
                .Where(k => Stufeneinteilung.HatAnzahl(k)
                    && (ZaehltHier(k, bewertung, staffel, optionen, lauf.Plan.Count, merkmale) || verlauf.Punkte.Any(p => p.Punkte.JeKriterium.GetValueOrDefault(k) > 0)))
                .OrderByDescending(Gewicht),
        ];
        double Gewicht(Kostenkriterium k) => verlauf.Punkte.Where(p => p.Anzahl.GetValueOrDefault(k) > 0)
            .Select(p => p.Punkte.JeKriterium.GetValueOrDefault(k) / p.Anzahl[k]).FirstOrDefault();
        Zielart ArtVon(Kostenkriterium k) => voll.StufeVon(k) switch
        {
            Stufe.A => Zielart.Pflicht,
            Stufe.B => Zielart.Wunsch,
            _ => guete.Contains(k) ? Zielart.Guete : Zielart.Feinschliff,
        };

        // Feste Farben haben die häufigen Ziele, dann kommen die, die am Anfang offen waren; Nummer 0 der Pflicht gehört den Spielen ohne gültigen Termin.
        Dictionary<Kostenkriterium, Zielfarbe> farben = alle.GroupBy(ArtVon)
            .SelectMany(g => g.OrderBy(k => Array.IndexOf(Farbfolge, k) is >= 0 and int i ? i : Farbfolge.Length).ThenBy(k => erster.Anzahl.GetValueOrDefault(k) > 0 ? 0 : 1).Select((k, i) => (Kriterium: k, Farbe: new Zielfarbe(g.Key, g.Key == Zielart.Pflicht ? i + 1 : i))))
            .ToDictionary(x => x.Kriterium, x => x.Farbe);
        string[] namen = [.. bewertung.Mannschaften.Select(m => m.Name)];
        var gruppen = new List<Zielgruppe>();

        // Pflicht und Wünsche sind je zusammen bewiesen, das Übrige je Gruppe von Kriterien.
        string Zusammen(Kostenkriterium k)
        {
            IReadOnlyList<Kostenkriterium> partner = Zielgrenzen.Partner(jeGruppe, k, merkmale.Anzahl);
            if (partner.Count == 0 && farben[k].Art is Zielart.Pflicht or Zielart.Wunsch && bewiesen.ContainsKey(k))
            {
                partner = [.. alle.Where(a => a != k && farben[a].Art == farben[k].Art && bewiesen.ContainsKey(a) && merkmale.Anzahl.GetValueOrDefault(a) > 0)];
            }

            return string.Join(", ", partner.Select(Planqualitaet.Name));
        }

        foreach ((Zielart art, string name, string erklaerung) in Arten)
        {
            Kostenkriterium[] ks = [.. alle.Where(k => farben[k].Art == art)];
            var offene = new List<Zielzeile>();
            if (art == Zielart.Pflicht && zaehlung.OhneTermin > 0)
            {
                offene.Add(new Zielzeile(GueltigeTermine, Kriteriumserklaerung.OhneTermin, new Zielfarbe(art, 0), verlauf.ErsterOhneTermin, zaehlung.OhneTermin, null, string.Empty, [], []));
            }

            offene.AddRange(ks.Where(k => merkmale.Anzahl.GetValueOrDefault(k) > 0).Select(k => new Zielzeile(
                Planqualitaet.Name(k),
                $"Gezählt wird: {Kriteriumserklaerung.Gezaehlt(k)}.{Environment.NewLine}{Kriteriumserklaerung.Text(k)}",
                farben[k],
                erster.Anzahl.GetValueOrDefault(k),
                merkmale.Anzahl[k],
                Grenze(k),
                Zusammen(k),
                Zellen(Gerechtigkeit.JeMannschaft(bewertung, k), namen, farben[k], Planqualitaet.Name(k)),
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

        static string Gruppe(Zielfarbe farbe) => Arten.FirstOrDefault(a => a.Art == farbe.Art).Name ?? string.Empty;

        // Die Verteilung ist der Zuschlag für Ungleiches und was der Meinl-Generator sonst noch zählt (letzter Spieltag).
        Kurvenbild kurve = Kurvenbau.Bilden(
            verlauf,
            [.. alle.Select(k => (k, Gruppe(farben[k]), farben[k]))],
            (GueltigeTermine, Pflicht, new Zielfarbe(Zielart.Pflicht, 0)),
            ("Ungleiche Verteilung und letzter Spieltag", new Zielfarbe(Zielart.Verteilung, 0)),
            zeit);
        return new Zielbild(gruppen, Koepfe(namen, gewichtet, farben), kurve, farben, alle);
    }

    private static IReadOnlyList<Zielzelle> Zellen(int[] anzahl, string[] namen, Zielfarbe farbe, string ziel)
    {
        // Unter drei ist auch die höchste Zahl noch blass: Ein einzelner Verstoß soll nicht so dunkel sein wie zehn.
        double hoechstens = anzahl.Length == 0 ? 1 : Math.Max(3, anzahl.Max());
        return [.. anzahl.Select((n, t) => new Zielzelle(farbe, n, n / hoechstens, $"{namen[t]}: {ziel} {n.ToString("N0", Deutsch)}"))];
    }

    private static List<Mannschaftskopf> Koepfe(string[] namen, Planpunkte gewichtet, Dictionary<Kostenkriterium, Zielfarbe> farben)
    {
        Dictionary<string, string> kurz = Saisonmatrixbau.Kuerzel(namen);
        double[][] lasten = [.. gewichtet.JeMannschaft.Select(je => Arten.Select(a => je.Where(p => farben.TryGetValue(p.Key, out Zielfarbe f) && f.Art == a.Art).Sum(p => p.Value)).ToArray())];
        double hoechste = Math.Max(1, lasten.Select(l => l.Sum()).DefaultIfEmpty(1).Max());
        return [.. namen.Select((n, t) => new Mannschaftskopf(kurz[n], n, t < lasten.Length ? [.. lasten[t].Select(l => l / hoechste)] : []))];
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
