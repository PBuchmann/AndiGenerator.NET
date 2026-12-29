// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Einstufung eines Plans für den Klassenleiter (Peter, 17.11.2026): nicht nur, was fehlt, sondern was gut ist – je
/// Gewicht ein Tacho (erfüllt in Prozent), was gut gelöst ist, ein Urteil in einem Satz und ein Fahrplan, wie das Programm
/// vorgeht (wie ein erfahrener Klassenleiter: erst das Unvermeidbare erkennen, dann die Abstände, dann Heim/Auswärts).
/// </summary>
public static class Normalurteil
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Je Gewicht ein Tacho.</summary>
    /// <param name="kriterien">Die Kriterien des Plans (aus der Qualität).</param>
    /// <param name="stufe">Das Gewicht je Kriterium.</param>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <param name="spiele">Die Zahl der Spiele.</param>
    /// <param name="harte">Spiele ohne gültigen Termin.</param>
    /// <param name="untenA">Bewiesene Untergrenze der Muss-Verstöße, oder <c>null</c>.</param>
    /// <param name="untenB">Bewiesene Untergrenze der Soll-Verstöße, oder <c>null</c>.</param>
    /// <returns>Drei Tachos: Muss, Soll, Kann.</returns>
    public static IReadOnlyList<Normaltacho> Tachos(IReadOnlyList<Qualitaetskriterium> kriterien, Func<Qualitaetskriterium, Stufe> stufe, Planbewertung bewertung, int spiele, int harte, int? untenA, int? untenB)
    {
        ArgumentNullException.ThrowIfNull(kriterien);
        ArgumentNullException.ThrowIfNull(stufe);
        ArgumentNullException.ThrowIfNull(bewertung);
        var liste = new List<Normaltacho>();
        foreach (Stufe s in new[] { Stufe.A, Stufe.B, Stufe.C })
        {
            double n = 0;
            double m = 0;
            foreach (Qualitaetskriterium q in kriterien.Where(q => q.Kriterium is Kostenkriterium k && Stufeneinteilung.HatAnzahl(k) && stufe(q) == s))
            {
                int anzahl = q.Anzahl ?? 0;
                double moeglich = Gelegenheiten(q.Kriterium!.Value, bewertung, spiele);
                if (moeglich <= 0 && anzahl == 0)
                {
                    continue;
                }

                n += anzahl;
                m += Math.Max(moeglich, anzahl);
            }

            if (s == Stufe.A && harte > 0)
            {
                n += harte;
                m += spiele;
            }

            double prozent = m <= 0 ? 100 : 100 * (1 - (n / m));
            int? unten = s switch
            {
                Stufe.A => untenA,
                Stufe.B => untenB,
                _ => null,
            };
            double? marke = unten is int grenze && m > 0 ? 100 * (1 - (grenze / m)) : null;
            int offen = (int)Math.Round(n);
            string zeile = offen == 0 ? "alles erfüllt" : string.Create(Deutsch, $"{offen} offen");
            liste.Add(new Normaltacho(Name(s), s, Math.Clamp(prozent, 0, 100), marke is double b ? Math.Clamp(b, 0, 100) : null, zeile));
        }

        return liste;
    }

    /// <summary>Was gut gelöst ist: die Kriterien ohne Verstöße, die in dieser Staffel eine Rolle spielen (die wichtigsten zuerst).</summary>
    /// <param name="kriterien">Die Kriterien des Plans (in der Reihenfolge der Einteilung).</param>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <param name="spiele">Die Zahl der Spiele.</param>
    /// <returns>Die Sätze.</returns>
    public static IReadOnlyList<string> GutGeloest(IReadOnlyList<Qualitaetskriterium> kriterien, Planbewertung bewertung, int spiele)
    {
        ArgumentNullException.ThrowIfNull(kriterien);
        return [.. kriterien
            .Where(q => q.Kriterium is Kostenkriterium k && Stufeneinteilung.HatAnzahl(k) && (q.Anzahl ?? 0) == 0 && Gelegenheiten(k, bewertung, spiele) > 0)
            .Select(q => Kriteriumserklaerung.Erfuellt(q.Kriterium!.Value))];
    }

    /// <summary>Das Urteil in wenigen Worten, z. B. „Sehr guter Plan“.</summary>
    /// <param name="tachos">Die Tachos (Muss, Soll, Kann).</param>
    /// <param name="harte">Spiele ohne gültigen Termin.</param>
    /// <param name="schwerBest">Die Muss-Kriterien sind bestmöglich (bewiesen oder 0).</param>
    /// <param name="mittelBest">Die Soll-Kriterien sind bestmöglich (bewiesen oder 0).</param>
    /// <returns>Das Urteil und ob es gut ist (grün).</returns>
    public static (string Text, bool Gut) Urteil(IReadOnlyList<Normaltacho> tachos, int harte, bool schwerBest, bool mittelBest)
    {
        ArgumentNullException.ThrowIfNull(tachos);
        double mittel = tachos[1].Prozent;
        double leicht = tachos[2].Prozent;
        return (harte, schwerBest, mittelBest) switch
        {
            (> 0, _, _) => ("Noch nicht spielbar", false),
            (_, true, true) when leicht >= 75 => ("Sehr guter Plan", true),
            (_, true, true) => ("Guter Plan – bei Muss- und Soll-Kriterien bestmöglich", true),
            (_, true, false) when mittel >= 90 => ("Guter Plan", true),
            (_, true, false) => ("Brauchbarer Plan – bei den Soll-Kriterien kann ich wahrscheinlich noch etwas verbessern", false),
            _ when tachos[0].Prozent >= 95 => ("Brauchbarer Plan – das kann ich wahrscheinlich noch verbessern", false),
            _ => ("Der Plan braucht noch Arbeit", false),
        };
    }

    /// <summary>
    /// Der Fahrplan, wie das Programm vorgeht (Peter, 23.11.2026): erst die Muss-Kriterien, dann die Soll-Kriterien, dann die
    /// Schritte der Kette im Hauptlauf. Genau ein Schritt läuft (solange gesucht wird), der danach kommt als Nächstes.
    /// </summary>
    /// <param name="lage">Verstöße und Untergrenzen des besten Plans.</param>
    /// <param name="kette">Die Schritte der Kette (leer, solange der Hauptlauf nicht läuft).</param>
    /// <param name="merken">
    /// Merkt sich, wann ein Schritt zu laufen begann und mit wie vielen Verstößen (Titel, Verstöße jetzt); gibt zurück, wie lange
    /// er schon läuft (Text) und die Verstöße zu Beginn.
    /// </param>
    /// <returns>Die Schritte in ihrer Reihenfolge.</returns>
    public static IReadOnlyList<Normalschritt> Fahrplan(Beweislage lage, IReadOnlyList<Kettenschritt> kette, Func<string, int?, (string Seit, int? Von)> merken)
    {
        ArgumentNullException.ThrowIfNull(lage);
        ArgumentNullException.ThrowIfNull(kette);
        ArgumentNullException.ThrowIfNull(merken);

        // Hat die Kette begonnen, ist die Suche über Muss und Soll hinaus – auch wenn HiGHS dort nichts beweisen konnte.
        bool weiter = lage.SucheFertig || kette.Any(k => k.Start is not null || k.Aktiv || k.Fertig);
        var entwuerfe = new List<Entwurf>
        {
            new(
                "Muss-Kriterien",
                lage.ABest || weiter,
                Stufenergebnis(lage.SummeA, lage.UntenA, lage.ABest),
                lage.ABest,
                null,
                lage.SummeA,
                Stufenerklaerung("Hallen, Koppeln, Pflichtspieltage, Sperrtermine.", lage.UntenA, lage.HighsFertig)),
            new(
                "Soll-Kriterien",
                (lage.ABest && lage.BBest) || weiter,
                Stufenergebnis(lage.SummeB, lage.UntenB, lage.BBest),
                lage.ABest && lage.BBest,
                null,
                lage.SummeB,
                Stufenerklaerung("Viele Sperrtermine einer Mannschaft, Ausweichtermine, Nachbarmannschaften – ohne Nachteil bei den Muss-Kriterien.", lage.UntenB, lage.HighsFertig)),
        };
        if (kette.Count == 0)
        {
            entwuerfe.Add(new Entwurf("Kann-Kriterien", lage.SucheFertig, "Abstände, Heim/Auswärts …", false, null, null, "Die Suche verbessert die Kann-Kriterien – ohne Nachteil bei Muss- und Soll-Kriterien."));
        }

        entwuerfe.AddRange(kette.Select((k, i) => new Entwurf(Planqualitaet.Name(k.Kriterium), k.Fertig || (k.Start == 0 && !k.Aktiv), Kettenergebnis(k), false, k.Start, k.Erreicht ?? k.Start, Ketteerklaerung(k, i))));

        int aktuell = lage.SucheFertig ? -1 : entwuerfe.FindIndex(e => !e.Erledigt);
        var liste = new List<Normalschritt>();
        for (int i = 0; i < entwuerfe.Count; i++)
        {
            Entwurf e = entwuerfe[i];
            Schrittart art = Art(e.Erledigt, i, aktuell);
            Normalschritt schritt = art switch
            {
                Schrittart.Erledigt => new(i + 1, e.Titel, art, e.Ergebnis) { Bewiesen = e.Bewiesen },
                Schrittart.Aktuell => Laufend(i + 1, e, merken),
                _ => new(i + 1, e.Titel, art, lage.SucheFertig ? "nicht mehr drangekommen" : string.Empty),
            };
            liste.Add(schritt with { Anzahl = entwuerfe.Count, Letzter = i == entwuerfe.Count - 1 });
        }

        return liste;
    }

    /// <summary>
    /// Ergänzt die Tachos um ihren Zustand (aus dem Fahrplan: fertig, in Arbeit, kommt noch) und was bewiesen ist (Peter,
    /// 23.11.2026).
    /// </summary>
    /// <param name="tachos">Die Tachos (Muss, Soll, Kann).</param>
    /// <param name="fahrplan">Der Fahrplan.</param>
    /// <param name="lage">Verstöße und Untergrenzen des besten Plans.</param>
    /// <returns>Die ergänzten Tachos.</returns>
    public static IReadOnlyList<Normaltacho> MitZustand(IReadOnlyList<Normaltacho> tachos, IReadOnlyList<Normalschritt> fahrplan, Beweislage lage)
    {
        ArgumentNullException.ThrowIfNull(tachos);
        ArgumentNullException.ThrowIfNull(fahrplan);
        ArgumentNullException.ThrowIfNull(lage);
        if (tachos.Count < 3 || fahrplan.Count < 3)
        {
            return tachos;
        }

        List<Normalschritt> kann = [.. fahrplan.Skip(2)];
        Tachozustand c = (lage.SucheFertig || kann.TrueForAll(s => s.IstErledigt), kann.Exists(s => s.IstAktuell)) switch
        {
            (true, _) => Tachozustand.Fertig,
            (_, true) => Tachozustand.InArbeit,
            _ => Tachozustand.KommtNoch,
        };
        string jetzt = kann.Find(s => s.IstAktuell) is { } laufend ? " · jetzt: " + laufend.Titel : string.Empty;
        (Beweisstand ba, string ta) = Beweis(lage.SummeA, lage.UntenA, lage.ABest, lage.HighsFertig);
        (Beweisstand bb, string tb) = Beweis(lage.SummeB, lage.UntenB, lage.ABest && lage.BBest, lage.HighsFertig);
        return
        [
            tachos[0] with { Zustand = Zustand(fahrplan[0], lage), Beweis = ba, BeweisText = ta },
            tachos[1] with { Zustand = Zustand(fahrplan[1], lage), Beweis = bb, BeweisText = tb },
            tachos[2] with { Zustand = c, Beweis = Beweisstand.NichtBeweisbar, BeweisText = "wird nicht bewiesen – keine Grenze bekannt", Unterzeile = tachos[2].Unterzeile + jetzt },
        ];
    }

    /// <summary>Wie viele Verstöße bei einem Kriterium höchstens möglich sind (grob, für die Prozente der Tachos).</summary>
    internal static double Gelegenheiten(Kostenkriterium k, Planbewertung bewertung, int spiele)
    {
        int mannschaften = Math.Max(2, bewertung.Mannschaften.Count);
        bool sichtbar = (int)k >= (int)Kostenkriterium.VereinsinterneSpieleAmAnfang || k == Kostenkriterium.HeimkoppelWennMoeglich
            || bewertung.SichtbareKostenarten.Contains((MannschaftsKostenart)(int)k);
        if (!sichtbar)
        {
            return 0;
        }

        return k switch
        {
            Kostenkriterium.Heimkoppel => bewertung.Zusatz?.Koppeln?.Sum(x => x.SollHart) ?? 0,
            Kostenkriterium.HeimkoppelWennMoeglich => bewertung.Zusatz?.Koppeln?.Sum(x => x.SollWeich) ?? 0,
            Kostenkriterium.Auswaertskoppel or Kostenkriterium.Pflichtspieltage or Kostenkriterium.VereinsinterneSpieleAmAnfang => mannschaften,
            Kostenkriterium.UngleichHeimAuswaerts or Kostenkriterium.Spieltaglaenge or Kostenkriterium.Spieltagueberlappung => 2 * mannschaften,
            Kostenkriterium.Spielverteilung => 4 * 7 * mannschaften, // zwei Wochen je Mannschaft und Runde
            Kostenkriterium.LetzterSpieltagLaenge or Kostenkriterium.LetzterSpieltagUeberlappung => 1,
            Kostenkriterium.DreiTageAbstand or Kostenkriterium.ZweiSpieleProWoche
                or Kostenkriterium.WechselHeimAuswaerts or Kostenkriterium.AbstandHeimAuswaerts or Kostenkriterium.Setzliste => 2 * spiele,
            _ => spiele,
        };
    }

    private static string Name(Stufe s) => s switch
    {
        Stufe.A => "Muss-Kriterien",
        Stufe.B => "Soll-Kriterien",
        _ => "Kann-Kriterien",
    };

    private static Schrittart Art(bool erledigt, int i, int aktuell) => (erledigt, i - aktuell) switch
    {
        (true, _) => Schrittart.Erledigt,
        (_, 0) when aktuell >= 0 => Schrittart.Aktuell,
        (_, 1) when aktuell >= 0 => Schrittart.Naechster,
        _ => Schrittart.Kommt,
    };

    private static Tachozustand Zustand(Normalschritt schritt, Beweislage lage) => (lage.SucheFertig, schritt.Art) switch
    {
        (true, _) or (_, Schrittart.Erledigt) => Tachozustand.Fertig,
        (_, Schrittart.Aktuell) => Tachozustand.InArbeit,
        _ => Tachozustand.KommtNoch,
    };

    private static (Beweisstand Stand, string Text) Beweis(int summe, int? unten, bool best, bool highsFertig)
    {
        if (best)
        {
            return (Beweisstand.Bewiesen, summe switch
            {
                0 => "BEWIESEN: besser geht es nicht",
                1 => "BEWIESEN: 1 Verstoß ist unvermeidbar",
                _ => string.Create(Deutsch, $"BEWIESEN: {summe} Verstöße sind unvermeidbar"),
            });
        }

        if (!highsFertig)
        {
            return (Beweisstand.WirdGeprueft, "HiGHS prüft, wie viele unvermeidbar sind …");
        }

        return unten is int u && u > 0
            ? (Beweisstand.NichtBewiesen, string.Create(Deutsch, $"mindestens {u} unvermeidbar – mehr ist nicht bewiesen"))
            : (Beweisstand.NichtBewiesen, "nicht bewiesen – keine Untergrenze gefunden");
    }

    private static Normalschritt Laufend(int nummer, Entwurf e, Func<string, int?, (string Seit, int? Von)> merken)
    {
        (string seit, int? gemerkt) = merken(e.Titel, e.Jetzt);
        int? von = e.Von ?? gemerkt;
        string gewinn = (von, e.Jetzt) switch
        {
            (int v, int j) when j < v => string.Create(Deutsch, $"−{v - j}"),
            _ => string.Empty,
        };
        return new Normalschritt(nummer, e.Titel, Schrittart.Aktuell, string.Empty)
        {
            Von = von?.ToString(Deutsch) ?? string.Empty,
            Jetzt = e.Jetzt?.ToString(Deutsch) ?? string.Empty,
            Gewinn = gewinn,
            Seit = seit,
            Erklaerung = e.Erklaerung,
        };
    }

    private static string Stufenergebnis(int summe, int? unten, bool best) => (summe, best, unten) switch
    {
        (0, _, _) => "alle erfüllt",
        (_, true, _) => string.Create(Deutsch, $"{Verstoesse(summe)} – unvermeidbar"),
        (_, _, int u) when u > 0 => string.Create(Deutsch, $"{Verstoesse(summe)} – mindestens {u} unvermeidbar"),
        _ => string.Create(Deutsch, $"{Verstoesse(summe)} – nicht bewiesen"),
    };

    private static string Stufenerklaerung(string was, int? unten, bool highsFertig) => (highsFertig, unten) switch
    {
        (false, _) => was + " HiGHS rechnet gleichzeitig aus, wie viele Verstöße kein Plan vermeiden kann.",
        (_, int u) when u > 0 => string.Create(Deutsch, $"{was} Mindestens {u} sind unvermeidbar (bewiesen) – die Suche versucht, darauf herunterzukommen."),
        _ => was + " HiGHS hat keine Untergrenze gefunden – die Suche versucht weniger.",
    };

    private static string Ketteerklaerung(Kettenschritt k, int i)
    {
        if (k.Start is null)
        {
            return "Beginnt, sobald die Suche die Muss- und Soll-Kriterien gefestigt hat.";
        }

        string davor = i > 0 ? " und bei den Schritten davor" : string.Empty;
        return $"In kleinen Schritten zu weniger Verstößen – ohne Nachteil bei Muss- und Soll-Kriterien{davor}. Was erreicht ist, bleibt.";
    }

    private static string Verstoesse(int n) => n == 1 ? "1 Verstoß" : string.Create(Deutsch, $"{n} Verstöße");

    private static string Kettenergebnis(Kettenschritt k) => k switch
    {
        { Start: null } => string.Empty,
        { Start: 0 } => "schon bestens (0)",
        { Erreicht: int e } => string.Create(Deutsch, $"{k.Start} → {e}{(k.NichtErreicht is null ? string.Empty : " · weniger ging nicht ohne Nachteil")}"),
        _ => string.Create(Deutsch, $"{k.Start} · weniger ging nicht ohne Nachteil"),
    };

    /// <summary>Ein Schritt, bevor feststeht, welcher gerade läuft.</summary>
    private sealed record Entwurf(string Titel, bool Erledigt, string Ergebnis, bool Bewiesen, int? Von, int? Jetzt, string Erklaerung);
}
