// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Engine.Schranke;

/// <summary>
/// Nachoptimieren mit dem Löser (Peter, 29.12.2026): von einem Plan aus höchstens so viele Verstöße je Kriterium, wie der Klassenleiter
/// vorgibt. Die Abkühlsuche allein kommt in schweren Klassen kaum weiter, wenn die Pflicht schon so gut wie möglich ist.
/// </summary>
public sealed partial class Ligaschranke
{
    /// <summary>Was ein Verstoß über einer Grenze, bei den Wünschen und bei den Vorgaben wiegt; der Feinschliff zählt mit seinen Punkten (1 bis 6).</summary>
    private const double UeberGrenze = 3000;

    /// <summary>Was ein Verstoß bei den Wünschen wiegt.</summary>
    private const double JeWunsch = 300;

    /// <summary>Was ein Verstoß bei der wichtigsten Vorgabe wiegt.</summary>
    private const double JeVorgabe = 40;

    /// <summary>Senkt von einem Plan aus zuerst, was über den Grenzen liegt, dann die übrigen Ziele nach ihrem Rang; keine Pflicht wird schlechter.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="loeser">Der Löser.</param>
    /// <param name="einteilung">Die Einteilung.</param>
    /// <param name="vorgaben">Was nach den Wünschen und vor dem Feinschliff kommt.</param>
    /// <param name="plan">Der Plan.</param>
    /// <param name="grenzen">Je Kriterium höchstens so viele Verstöße.</param>
    /// <param name="regel">Wie lange gerechnet wird.</param>
    /// <param name="aufhoeren">Bricht ab.</param>
    /// <param name="melden">Bekommt jeden besseren Plan.</param>
    /// <returns><c>false</c>, wenn es kein Modell gibt oder der Plan nicht hineinpasst.</returns>
    public static bool Nachbessern(
        Staffel staffel,
        Berechnungsoptionen optionen,
        ISchrankenloeser loeser,
        Stufeneinteilung einteilung,
        IReadOnlyCollection<Kostenkriterium> vorgaben,
        IReadOnlyList<Spiel> plan,
        IReadOnlyDictionary<Kostenkriterium, int> grenzen,
        Laufzeitregel regel,
        Func<bool> aufhoeren,
        Action<IReadOnlyList<Spiel>> melden)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(einteilung);
        ArgumentNullException.ThrowIfNull(vorgaben);
        ArgumentNullException.ThrowIfNull(grenzen);
        ArgumentNullException.ThrowIfNull(melden);
        var d = new KernDefinition(RefPlan.Laden(staffel with { BestehenderSpielplan = [] }, optionen));
        if (Grund(d) is not null)
        {
            return false;
        }

        Stufeneinteilung voll = einteilung.Vervollstaendigt();
        var s = new Ligaschranke(d) { aufhoeren = aufhoeren };
        double[] x = s.Abbilden(plan, out int fremd);
        if (fremd > 0)
        {
            return false;
        }

        int ohne = (int)Math.Round(s.ohneTermin.Sum(u => x[u.Spalte]));
        s.modell.Zeile(Zusammenfassen(s.ohneTermin.Select(u => (u.Spalte, 1.0))), double.NegativeInfinity, ohne);
        s.genauMoeglich = ohne == 0 && d.Vorgegeben.Length == 0;
        int hoechstes = vorgaben.Select(voll.Vorgabengewicht).DefaultIfEmpty(1).Max();
        var ziele = new Dictionary<Kostenkriterium, List<(int Spalte, double Faktor)>>();
        var gesamt = new List<(int Spalte, double Faktor)>();
        foreach (Kostenkriterium k in voll.A.Concat(voll.B).Concat(voll.C).Distinct())
        {
            // Was das Modell nur schwer rechnet, bleibt der Abkühlsuche – außer es hat selbst eine Grenze.
            if (!Stufeneinteilung.HatAnzahl(k) || !Stufeneinteilung.Beruecksichtigt(k, optionen) || (voll.StufeVon(k) == Stufe.C && Schwer(k) && !grenzen.ContainsKey(k)) || s.Ziel(k) is not { Count: > 0 } z)
            {
                continue;
            }

            ziele[k] = Zusammenfassen(z);
            double gewicht = voll.StufeVon(k) switch
            {
                Stufe.A => 0,
                Stufe.B => JeWunsch,
                _ when vorgaben.Contains(k) => Math.Max(8, JeVorgabe * voll.Vorgabengewicht(k) / hoechstes),
                _ => voll.Feinpunkte(k),
            };
            gesamt.AddRange(ziele[k].Select(e => (e.Spalte, e.Faktor * gewicht)));
            if (grenzen.TryGetValue(k, out int g) && voll.StufeVon(k) != Stufe.A)
            {
                // Weich mit hohem Preis: Der Plan, von dem es ausgeht, liegt meist noch darüber.
                int ueber = s.modell.Zahl(0, 10_000);
                s.modell.Zeile([.. ziele[k], (ueber, -1.0)], double.NegativeInfinity, g);
                gesamt.Add((ueber, UeberGrenze));
            }
        }

        List<(int Spalte, double Faktor)> ziel = Zusammenfassen(gesamt.Where(e => e.Faktor != 0));
        List<(int Spalte, double Faktor)> pflicht = Zusammenfassen(voll.A.Where(ziele.ContainsKey).SelectMany(k => ziele[k]));
        if (ziel.Count == 0 || s.Einbetten(s.modell, plan, Zusammenfassen([.. ziel, .. pflicht]), loeser) is not { } start)
        {
            return false;
        }

        foreach (Kostenkriterium k in voll.A.Where(ziele.ContainsKey))
        {
            s.modell.Zeile(ziele[k], double.NegativeInfinity, (int)Math.Round(Wert(ziele[k], start)));
        }

        s.Verbessern(ziel, loeser, start, regel, () => null, w => melden(s.Plan(w)), null, null);
        return true;
    }
}
