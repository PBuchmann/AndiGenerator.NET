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
/// verfolgt – Pflicht, Wünsche der Vereine, Güte, Feinschliff –, jedes mit seiner Zahl, seinem Verlauf und dem, was bewiesen ist.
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

    private const string WenigerGehtNicht = "weniger geht nicht (bewiesen)";

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Bildet die Gruppen.</summary>
    /// <param name="lauf">Der Lauf mit Plan, Kennzahlen und Untergrenzen.</param>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="einteilung">Die Einteilung der Staffel nach dem Verband (Pflicht und Wünsche).</param>
    /// <param name="guete">Was die Suche nach den Wünschen und vor dem Feinschliff senkt.</param>
    /// <param name="vorn">Was die Suche gleich nach der Pflicht senkt; dafür gilt ihre zweite Untergrenze.</param>
    /// <param name="ausweichgrenze">So viele Ausweichtermine sind mindestens nötig.</param>
    /// <param name="verlauf">Der Verlauf seit dem ersten Plan.</param>
    /// <param name="zeit">Die Rechenzeit jetzt.</param>
    /// <param name="laeuft">Ob noch gerechnet wird.</param>
    /// <returns>Die Gruppen mit mindestens einem Ziel.</returns>
    public static IReadOnlyList<Zielgruppe> Bilden(
        Schwerpunktlauf lauf,
        Planbewertung bewertung,
        Staffel staffel,
        Berechnungsoptionen optionen,
        Stufeneinteilung einteilung,
        IReadOnlyCollection<Kostenkriterium> guete,
        IReadOnlyCollection<Kostenkriterium> vorn,
        int ausweichgrenze,
        Zielverlauf verlauf,
        TimeSpan zeit,
        bool laeuft)
    {
        ArgumentNullException.ThrowIfNull(lauf);
        ArgumentNullException.ThrowIfNull(bewertung);
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(einteilung);
        ArgumentNullException.ThrowIfNull(verlauf);
        if (lauf.Merkmale is not { } merkmale)
        {
            return [];
        }

        Stufenwert zaehlung = einteilung.Zaehlen(bewertung);
        int harte = zaehlung.OhneTermin;
        bool pflichtBest = zaehlung.Harte == 0 && einteilung.A.Sum(k => merkmale.Anzahl.GetValueOrDefault(k)) <= (lauf.SchrankeA ?? 0);
        bool vornBest = pflichtBest && lauf.SchrankeB is int unten && lauf.WuenscheVorn <= unten;
        bool Bewiesen(Kostenkriterium k) =>
            (pflichtBest && einteilung.A.Contains(k))
            || (vornBest && vorn.Contains(k))
            || (k == Kostenkriterium.Ausweichtermine && merkmale.Anzahl.GetValueOrDefault(k) <= ausweichgrenze);

        Kostenkriterium[] alle = [.. Reihenfolge(einteilung.Vervollstaendigt()).Where(k => Stufeneinteilung.HatAnzahl(k) && ZaehltHier(k, bewertung, staffel, optionen, lauf.Plan.Count, merkmale))];
        string Gruppe(Kostenkriterium k) => einteilung.StufeVon(k) switch
        {
            Stufe.A => Pflicht,
            Stufe.B => Wuensche,
            _ => guete.Contains(k) ? Guete : Feinschliff,
        };

        var gruppen = new List<Zielgruppe>();
        foreach ((string name, string erklaerung) in new[]
        {
            (Pflicht, "Muss eingehalten werden; geht vor allem anderen."),
            (Wuensche, "Was die Vereine gemeldet haben oder der Verband ihnen zusichert."),
            (Guete, "Macht den Plan für alle Mannschaften gerecht; kommt gleich nach den Wünschen."),
            (Feinschliff, "Wird nur verbessert, wenn darüber nichts schlechter wird."),
        })
        {
            Kostenkriterium[] ks = [.. alle.Where(k => Gruppe(k) == name)];
            var offene = new List<Zielzeile>();
            if (name == Pflicht && harte > 0)
            {
                offene.Add(new Zielzeile("Gültige Termine", "Spiel ohne gültigen Termin", Kriteriumserklaerung.OhneTermin, harte, [.. verlauf.OhneTermin], zeit, Stand([.. verlauf.OhneTermin], zeit, laeuft, false), false, []));
            }

            offene.AddRange(ks.Where(k => merkmale.Anzahl.GetValueOrDefault(k) > 0).Select(k =>
            {
                IReadOnlyList<Zielpunkt> punkte = verlauf.Punkte(k);
                bool bewiesen = Bewiesen(k);
                return new Zielzeile(Planqualitaet.Name(k), Kriteriumserklaerung.Gezaehlt(k), Kriteriumserklaerung.Text(k), merkmale.Anzahl[k], punkte, zeit, Stand(punkte, zeit, laeuft, bewiesen), bewiesen, [k]);
            }));
            List<string> erreicht = [.. ks.Where(k => merkmale.Anzahl.GetValueOrDefault(k) == 0).Select(Planqualitaet.Name)];
            if (name == Pflicht && harte == 0)
            {
                erreicht.Insert(0, "Gültige Termine");
            }

            if (offene.Count + erreicht.Count > 0)
            {
                // Zusammen zeigen lassen sich nur Pflicht und Wünsche; in den anderen zählen Tage, Spiele und Wochen durcheinander.
                gruppen.Add(new Zielgruppe(name, erklaerung, offene, erreicht, name is Pflicht or Wuensche ? [.. offene.SelectMany(z => z.Kriterien)] : []));
            }
        }

        return gruppen;
    }

    /// <summary>Der Weg vom ersten Plan bis hierher und ob sich noch etwas tut.</summary>
    /// <param name="verlauf">Der Verlauf.</param>
    /// <param name="zeit">Die Rechenzeit jetzt.</param>
    /// <param name="laeuft">Ob noch gerechnet wird.</param>
    /// <param name="bewiesen">Ob es nachweislich nicht besser geht.</param>
    /// <returns>Der Text.</returns>
    internal static string Stand(IReadOnlyList<Zielpunkt> verlauf, TimeSpan zeit, bool laeuft, bool bewiesen)
    {
        if (bewiesen)
        {
            return WenigerGehtNicht;
        }

        if (verlauf.Count == 0)
        {
            return string.Empty;
        }

        if (verlauf.Count == 1)
        {
            return "wie im ersten Plan";
        }

        // Steigt ein Ziel, ist dafür ein wichtigeres gesunken; das soll nicht wie eine Verbesserung aussehen.
        string weg = string.Create(Deutsch, $"anfangs {verlauf[0].Wert:N0}");
        string richtung = verlauf[^1].Wert < verlauf[^2].Wert ? "besser" : "schlechter";
        return laeuft ? $"{weg}, zuletzt {richtung} vor\u00A0{Planfazit.Dauer(zeit - verlauf[^1].Zeit).Replace(' ', '\u00A0')}" : weg;
    }

    private static IEnumerable<Kostenkriterium> Reihenfolge(Stufeneinteilung e) => e.A.Concat(e.B).Concat(e.C);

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
