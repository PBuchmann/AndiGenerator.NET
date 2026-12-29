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
/// Stellt zusammen, wen ein Kriterium trifft und wann (Peter, 26.12.2026: „beim Klicken auf jede einzelne Zahl möglichst das Kriterium
/// möglichst gut visualisiert bekommen“): je Mannschaft ihre Verstöße als Balken und als Tage, bei Koppeln alle Wünsche, die
/// erfüllten grün, alles übrige in der Farbe seines Ziels auf der Seite „Ihr Plan“. Für Pflicht und Wünsche insgesamt steht je Mannschaft, woraus sich die Zahl zusammensetzt.
/// </summary>
internal static class Verstossaufstellung
{
    /// <summary>Die Balken haben in allen Plänen denselben Maßstab, sonst ließen sie sich nicht vergleichen.</summary>
    private const double BalkenJeVerstoss = 8;

    private const double HoechsterBalken = 160;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Die betroffenen Mannschaften, die mit den meisten Verstößen zuerst.</summary>
    /// <param name="s">Die Sitzung.</param>
    /// <param name="plan">Der Plan.</param>
    /// <param name="bewertung">Seine Bewertung.</param>
    /// <param name="kriterien">Das Kriterium, oder mehrere für eine Summe.</param>
    /// <param name="farbe">Die Farbe eines Ziels.</param>
    /// <returns>Die Zeilen.</returns>
    public static IReadOnlyList<Verstosszeile> Bilden(Plansitzung s, IReadOnlyList<Spiel> plan, Planbewertung bewertung, IReadOnlyList<Kostenkriterium> kriterien, Func<Kostenkriterium, Zielfarbe> farbe)
    {
        IReadOnlyList<Fundstelle> fundstellen = s.Fundstellen(plan);
        var zeilen = new List<Verstosszeile>();
        for (int t = 0; t < bewertung.Mannschaften.Count; t++)
        {
            string name = bewertung.Mannschaften[t].Name;
            bool viele = bewertung.Zusatz?.VieleSperrtermine is { } v && v[t];
            IReadOnlyDictionary<Kostenkriterium, int> gezaehlt = Gerechtigkeit.Verstoesse(bewertung, t);
            var teile = kriterien.Select(k => (Kriterium: k, Funde: Funde(fundstellen, name, k, viele)))
                .Select(x => (x.Kriterium, x.Funde, Anzahl: Gerechtigkeit.Last(x.Kriterium) > 0 ? gezaehlt.GetValueOrDefault(x.Kriterium) : x.Funde.Count))
                .ToList();
            int anzahl = teile.Sum(x => x.Anzahl);
            List<Verstossmarke> marken = kriterien.Count == 1
                ? Marken(s.Staffel, plan, name, kriterien[0], teile[0].Funde, farbe(kriterien[0]))
                : [.. teile.Where(x => x.Anzahl > 0).Select(x => new Verstossmarke(string.Create(Deutsch, $"{Planqualitaet.Name(x.Kriterium)} {x.Anzahl}"), Kriteriumserklaerung.Text(x.Kriterium), false, farbe(x.Kriterium)))];
            if (anzahl > 0 || marken.Count > 0)
            {
                double jeVerstoss = Math.Min(BalkenJeVerstoss, HoechsterBalken / Math.Max(1, anzahl));
                zeilen.Add(new Verstosszeile(name, anzahl, [.. teile.Where(x => x.Anzahl > 0).Select(x => new Balkenstueck(farbe(x.Kriterium), x.Anzahl * jeVerstoss))], marken));
            }
        }

        return [.. zeilen.OrderByDescending(z => z.Anzahl)];
    }

    /// <summary>Die Fundstellen einer Mannschaft zu einem Kriterium; Sperrtermine nur in der Stufe, in der sie bei ihr zählen.</summary>
    /// <param name="alle">Alle Fundstellen des Plans.</param>
    /// <param name="mannschaft">Die Mannschaft.</param>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="viele">Ob sie viele Sperrtermine hat.</param>
    /// <returns>Die Fundstellen nach dem Datum.</returns>
    internal static List<Fundstelle> Funde(IReadOnlyList<Fundstelle> alle, string mannschaft, Kostenkriterium k, bool viele)
    {
        if ((k == Kostenkriterium.Sperrtermine && viele) || (k == Kostenkriterium.SperrtermineViele && !viele))
        {
            return [];
        }

        MannschaftsKostenart art = k == Kostenkriterium.SperrtermineViele ? MannschaftsKostenart.Sperrtermine : (MannschaftsKostenart)(int)k;
        return [.. alle.Where(f => f.Mannschaft == mannschaft && f.Art == art).OrderBy(f => f.Von)];
    }

    private static List<Verstossmarke> Marken(Staffel staffel, IReadOnlyList<Spiel> plan, string name, Kostenkriterium k, List<Fundstelle> funde, Zielfarbe farbe)
    {
        Mannschaft? m = staffel.Mannschaften.FirstOrDefault(x => x.Name == name);
        return (k, m) switch
        {
            (Kostenkriterium.Heimkoppel, not null) => Heimkoppeln(plan, m, unbedingt: true, farbe),
            (Kostenkriterium.HeimkoppelWennMoeglich, not null) => Heimkoppeln(plan, m, unbedingt: false, farbe),
            (Kostenkriterium.Auswaertskoppel, not null) => Auswaertskoppeln(plan, m, farbe),
            _ =>
            [
                .. funde.GroupBy(f => DateOnly.FromDateTime(f.Von))
                    .Select(g => new Verstossmarke(Tag(g.Key), string.Join(Environment.NewLine, g.Select(f => f.Text).Distinct()), false, farbe)),
            ],
        };
    }

    private static List<Verstossmarke> Heimkoppeln(IReadOnlyList<Spiel> plan, Mannschaft m, bool unbedingt, Zielfarbe farbe)
    {
        ILookup<DateOnly, Spiel> heim = plan.Where(x => x.Heim == m.Name && x.Zeitpunkt is not null).ToLookup(x => DateOnly.FromDateTime(x.Zeitpunkt!.Value));
        var marken = new List<Verstossmarke>();
        foreach (DateOnly tag in m.Heimspieltermine
            .Where(h => h.Koppelung == Terminkoppelung.Koppeltermin && h.Prioritaet == (unbedingt ? Koppelprioritaet.Hart : Koppelprioritaet.Weich))
            .Select(h => DateOnly.FromDateTime(h.Zeitpunkt))
            .Distinct()
            .Order())
        {
            Spiel[] spiele = [.. heim[tag]];
            string text = spiele.Length switch
            {
                0 => "Koppel gewünscht, an diesem Tag kein Heimspiel",
                1 => $"Koppel gewünscht, nur ein Heimspiel: gegen {spiele[0].Gast}",
                _ => "Koppel erfüllt: gegen " + string.Join(" und ", spiele.Select(x => x.Gast)),
            };
            marken.Add(new Verstossmarke(Tag(tag), text, spiele.Length > 1, farbe));
        }

        return marken;
    }

    private static List<Verstossmarke> Auswaertskoppeln(IReadOnlyList<Spiel> plan, Mannschaft m, Zielfarbe farbe)
    {
        var marken = new List<Verstossmarke>();
        DateTime? Bei(string gastgeber) => plan.FirstOrDefault(x => x.Gast == m.Name && x.Heim == gastgeber)?.Zeitpunkt;
        foreach (Auswaertskoppel k in m.Auswaertskoppeln)
        {
            (DateTime? a, DateTime? b) = (Bei(k.MannschaftA), Bei(k.MannschaftB));
            int? tage = a is { } x && b is { } y ? Math.Abs(DateOnly.FromDateTime(x).DayNumber - DateOnly.FromDateTime(y).DayNumber) : null;
            bool erfuellt = (tage, k.Art) switch
            {
                (0, not Auswaertskoppelart.AnVerschiedenenTagen) => true,
                (1, not Auswaertskoppelart.AmSelbenTag) => true,
                _ => false,
            };
            string wann = $"bei {k.MannschaftA} am {Zeit(a)}, bei {k.MannschaftB} am {Zeit(b)}";
            marken.Add(new Verstossmarke($"{k.MannschaftA} + {k.MannschaftB}", (erfuellt ? "Koppel erfüllt: " : "Nicht zusammengelegt: ") + wann, erfuellt, farbe));
        }

        return marken;
    }

    private static string Zeit(DateTime? zeitpunkt) => zeitpunkt is { } z ? z.ToString("ddd dd.MM.yyyy HH:mm", Deutsch) : "(kein Termin)";

    private static string Tag(DateOnly tag) => tag.ToString("ddd dd.MM.", Deutsch);
}
