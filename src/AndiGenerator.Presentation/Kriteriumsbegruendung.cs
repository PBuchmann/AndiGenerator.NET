// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Begründet je Kriterium, warum der Plan dort so viele Verstöße hat und was noch besser ginge (Peter, 23.11.2026): Bewiesen ist,
/// was HiGHS gezeigt hat (Muss als Summe, Soll je Kriterium); Kann-Kriterien lassen sich nur durch Versuche begründen.
/// </summary>
public static class Kriteriumsbegruendung
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Begründet ein Kriterium mit Verstößen.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="stufe">Sein Gewicht.</param>
    /// <param name="anzahl">Seine Verstöße im Plan (über 0).</param>
    /// <param name="lage">Was HiGHS weiß.</param>
    /// <param name="versuch">Der letzte Versuch, es zu verbessern, oder <c>null</c>.</param>
    /// <returns>Die Begründung.</returns>
    public static Begruendung Bilden(Kostenkriterium k, Stufe stufe, int anzahl, Begruendungslage lage, Nachoptimierversuch? versuch)
    {
        ArgumentNullException.ThrowIfNull(lage);
        Nachoptimierversuch? gilt = versuch is not null && anzahl <= versuch.Nachher ? versuch : null;
        return stufe switch
        {
            Stufe.A => Muss(anzahl, lage, gilt),
            Stufe.B => Soll(k, anzahl, lage, gilt),
            _ => gilt is not null
                ? Versucht(gilt)
                : new Begruendung(Begruendungsart.Offen, "Noch nicht versucht. Der Löser kennt hier keine Untergrenze – ein Versuch kann sich lohnen."),
        };
    }

    private static Begruendung Muss(int anzahl, Begruendungslage lage, Nachoptimierversuch? versuch)
    {
        if (lage.UntenA is int u && lage.SummeA <= u)
        {
            string text = lage.SummeA == anzahl
                ? string.Create(Deutsch, $"Bewiesen: Jeder mögliche Plan hat mindestens {Verstoesse(u)} gegen Muss-Kriterien – weniger geht nicht.")
                : string.Create(Deutsch, $"Bewiesen: Die Muss-Kriterien zusammen sind bestmöglich ({Verstoesse(lage.SummeA)}). Weniger hier ginge nur mit mehr Verstößen bei einem anderen Muss-Kriterium.");
            return new Begruendung(Begruendungsart.Bewiesen, text, lage.SummeA == anzahl ? u : null);
        }

        if (versuch is not null)
        {
            return Versucht(versuch);
        }

        string offen = lage.UntenA is int g && g > 0
            ? string.Create(Deutsch, $"Noch nicht ausgeschöpft: Mindestens {Verstoesse(g)} gegen Muss-Kriterien sind unvermeidbar (bewiesen), der Plan hat {lage.SummeA}.")
            : "Noch nicht ausgeschöpft: Der Löser hat keine Untergrenze bewiesen – vielleicht geht es besser.";
        return new Begruendung(Begruendungsart.Offen, offen);
    }

    private static Begruendung Soll(Kostenkriterium k, int anzahl, Begruendungslage lage, Nachoptimierversuch? versuch)
    {
        // „Muss plus dieses Kriterium“ ist mindestens S; der Plan behält seine Muss-Verstöße, also bleiben hier mindestens S − Muss.
        int? bestenfalls = lage.UntenMitMuss.TryGetValue(k, out int s) ? Math.Max(0, s - lage.SummeA) : null;
        string allein = bestenfalls is int b ? string.Create(Deutsch, $" Für sich allein ginge bestenfalls {b} (bewiesen).") : string.Empty;
        if (bestenfalls is int sicher && anzahl <= sicher)
        {
            return new Begruendung(Begruendungsart.Bewiesen, string.Create(Deutsch, $"Bewiesen: Weniger als {anzahl} hat kein möglicher Plan – auch nicht, wenn alle anderen Soll-Kriterien dafür schlechter würden."), sicher);
        }

        if (lage.Tausch.Contains(k))
        {
            return new Begruendung(Begruendungsart.Tausch, "Weniger ginge nur auf Kosten anderer Soll-Kriterien – deshalb bleibt es so." + allein, bestenfalls);
        }

        if (lage.UntenB is int ub && lage.SummeB <= ub)
        {
            return new Begruendung(Begruendungsart.Bewiesen, string.Create(Deutsch, $"Bewiesen: Die Soll-Kriterien zusammen sind bestmöglich ({Verstoesse(lage.SummeB)}). Weniger hier ginge nur mit mehr Verstößen bei einem anderen Soll-Kriterium.") + allein);
        }

        if (versuch is not null)
        {
            Begruendung v = Versucht(versuch);
            return v with { Text = v.Text + allein };
        }

        return new Begruendung(Begruendungsart.Offen, "Noch nicht ausgeschöpft – ein Versuch kann sich lohnen." + allein);
    }

    private static Begruendung Versucht(Nachoptimierversuch v)
    {
        string wann = v.BeimRechnen ? "Beim Rechnen" : "Nachoptimiert";
        string text = v.Nachher < v.Vorher
            ? string.Create(Deutsch, $"{wann}: {v.Vorher} → {v.Nachher}. Weniger ging nicht ohne Nachteil bei wichtigeren Kriterien (nicht bewiesen).")
            : string.Create(Deutsch, $"{wann} versucht: Weniger als {v.Vorher} ging nicht ohne Nachteil bei wichtigeren Kriterien (nicht bewiesen).");
        return new Begruendung(Begruendungsart.Ausgeschoepft, text);
    }

    private static string Verstoesse(int n) => n == 1 ? "1 Verstoß" : string.Create(Deutsch, $"{n} Verstöße");
}
