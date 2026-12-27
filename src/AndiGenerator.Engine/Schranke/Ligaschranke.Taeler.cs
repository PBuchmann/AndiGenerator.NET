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

/// <summary>Pläne mit denselben Werten in Pflicht, Wünschen und Vorgaben, die weit auseinander liegen (für die <see cref="Talsuche"/>).</summary>
public sealed partial class Ligaschranke
{
    /// <summary>
    /// Das Modell mit festgehaltener Pflicht, Wünschen und Vorgaben (so gut wie in einem gegebenen Plan). Es muss nichts mehr beweisen und
    /// sucht nur noch andere und im Feinschliff bessere Pläne. Ein Faden zur Zeit.
    /// </summary>
    internal sealed class Talmodell
    {
        private readonly Ligaschranke s;
        private readonly ISchrankenloeser loeser;
        private readonly List<(int Spalte, double Faktor)> fein;
        private readonly List<(int Spalte, double Faktor)> alles;

        private Talmodell(Ligaschranke s, ISchrankenloeser loeser, List<(int Spalte, double Faktor)> fein, List<(int Spalte, double Faktor)> alles)
        {
            this.s = s;
            this.loeser = loeser;
            this.fein = fein;
            this.alles = alles;
        }

        /// <summary>Baut das Modell.</summary>
        /// <param name="staffel">Die Staffel.</param>
        /// <param name="optionen">Die Optionen.</param>
        /// <param name="loeser">Der Löser.</param>
        /// <param name="einteilung">Die Einteilung.</param>
        /// <param name="gruppen">Die Vorgaben und der Feinschliff.</param>
        /// <param name="plan">Der Plan, dessen Werte gehalten werden.</param>
        /// <param name="aufhoeren">Bricht ab.</param>
        /// <returns>Das Modell, oder <c>null</c>, wenn es den Plan nicht kennt.</returns>
        public static Talmodell? Bauen(
            Staffel staffel,
            Berechnungsoptionen optionen,
            ISchrankenloeser loeser,
            Stufeneinteilung einteilung,
            (IReadOnlyCollection<Kostenkriterium> Vorgaben, IReadOnlyCollection<Kostenkriterium> Feinschliff) gruppen,
            IReadOnlyList<Spiel> plan,
            Func<bool> aufhoeren)
        {
            var d = new KernDefinition(RefPlan.Laden(staffel with { BestehenderSpielplan = [] }, optionen));
            if (Grund(d) is not null)
            {
                return null;
            }

            var s = new Ligaschranke(d) { aufhoeren = aufhoeren, straff = loeser.Faeden > 1 };
            Stufeneinteilung voll = einteilung.Vervollstaendigt();
            double[] x = s.Abbilden(plan, out int fremd);
            double ohne = s.ohneTermin.Sum(u => x[u.Spalte]);
            if (fremd > 0)
            {
                return null;
            }

            s.modell.Zeile(Zusammenfassen(s.ohneTermin.Select(u => (u.Spalte, 1.0))), double.NegativeInfinity, ohne);
            s.genauMoeglich = ohne < 0.5 && d.Vorgegeben.Length == 0;
            List<(int Spalte, double Faktor)> Summe(IEnumerable<Kostenkriterium> kriterien, bool naeherung, Func<Kostenkriterium, double> gewicht) =>
                Zusammenfassen(kriterien.SelectMany(k => (s.Ziel(k, naeherung) ?? []).Select(z => (z.Spalte, z.Faktor * gewicht(k)))));

            bool InC(Kostenkriterium k) => voll.StufeVon(k) == Stufe.C && (Stufeneinteilung.HatAnzahl(k) || d.WieMeinl);
            s.engeNachTagen = d.Meinl == Meinlwerte.Mindestabstand && InC(Kostenkriterium.DreiTageAbstand);
            List<(int Spalte, double Faktor)>[] gehalten =
            [
                Summe(voll.A, false, _ => 1),
                Summe(voll.B, false, _ => 1),
                Summe(gruppen.Vorgaben.Where(InC), true, k => voll.Vorgabengewicht(k)),
            ];
            List<(int Spalte, double Faktor)> fein = Summe(gruppen.Feinschliff.Where(InC), true, k => k == Kostenkriterium.DreiTageAbstand && s.engeNachTagen
                ? Meinlwertung.Preis(Kostenkriterium.LetzterSpieltagLaenge)
                : Stufeneinteilung.Feingewicht(k, d.Meinl));
            List<(int Spalte, double Faktor)> alles = Zusammenfassen(gehalten.SelectMany(z => z).Concat(fein));
            if (alles.Count == 0 || s.MitHilfsspalten(x, alles, loeser, StandardZeitJeStufe, ohneWarten: true) is not { } werte)
            {
                return null;
            }

            foreach (List<(int Spalte, double Faktor)> ziel in gehalten.Where(z => z.Count > 0))
            {
                s.modell.Zeile(ziel, double.NegativeInfinity, Math.Round(Wert(ziel, werte)));
            }

            return new Talmodell(s, loeser, fein, alles);
        }

        /// <summary>Sucht einen Plan mit denselben Werten, der von allen bekannten möglichst verschieden ist.</summary>
        /// <param name="von">Der Plan, von dem die Suche ausgeht.</param>
        /// <param name="bekannte">Die bekannten Pläne.</param>
        /// <param name="genug">Ist er von jedem in diesem Teil der Spiele verschieden, reicht es.</param>
        /// <param name="zeit">So lange höchstens.</param>
        /// <returns>Der Plan, oder <c>null</c>.</returns>
        public IReadOnlyList<Spiel>? Anderer(IReadOnlyList<Spiel> von, IReadOnlyList<IReadOnlyList<Spiel>> bekannte, double genug, TimeSpan zeit)
        {
            if (Werte(von) is not { } start)
            {
                return null;
            }

            List<int>[] ansetzungen = [.. bekannte.Select(p =>
            {
                double[] x = s.Abbilden(p, out _);
                return s.termine.Where(t => x[t.Spalte] > 0.5).Select(t => t.Spalte).ToList();
            })];
            bool erreicht = false;
            double[]? werte = Minimieren(
                s.modell,
                Zusammenfassen(ansetzungen.SelectMany(a => a).Select(c => (c, 1.0))),
                loeser,
                zeit,
                start,
                () => Volatile.Read(ref erreicht) || s.aufhoeren?.Invoke() == true,
                zwischen: w => Volatile.Write(ref erreicht, Array.TrueForAll(ansetzungen, a => a.Count(c => w[c] > 0.5) <= (1 - genug) * a.Count)),
                ohneWarten: true).Werte;
            return werte is null ? null : s.Plan(werte);
        }

        /// <summary>Der ähnlichste Plan, der die Werte hält.</summary>
        /// <param name="plan">Ein Plan, der sie nicht hält.</param>
        /// <returns>Der Plan, oder <c>null</c>.</returns>
        public IReadOnlyList<Spiel>? Reparieren(IReadOnlyList<Spiel> plan) => s.Reparieren(plan, alles, loeser) is { } werte ? s.Plan(werte) : null;

        /// <summary>Verbessert den Feinschliff bei gehaltenen Werten; stockt es, wird mit einem anderen Plan gekreuzt.</summary>
        /// <param name="plan">Der Plan.</param>
        /// <param name="anderer">Liefert einen Plan zum Kreuzen, oder <c>null</c>.</param>
        /// <param name="zeit">So lange höchstens.</param>
        /// <returns>Der bessere Plan, oder <c>null</c>.</returns>
        public IReadOnlyList<Spiel>? Verbessern(IReadOnlyList<Spiel> plan, Func<IReadOnlyList<Spiel>?> anderer, TimeSpan zeit)
        {
            if (fein.Count == 0 || (Werte(plan) ?? s.Reparieren(plan, alles, loeser)) is not { } start)
            {
                return null;
            }

            return s.Plan(s.Verbessern(fein, loeser, start, new Laufzeitregel(zeit, zeit, zeit), () => anderer() is { } p ? Werte(p) : null, null));
        }

        private double[]? Werte(IReadOnlyList<Spiel> plan)
        {
            double[] x = s.Abbilden(plan, out int fremd);
            return fremd > 0 ? null : s.MitHilfsspalten(x, alles, loeser, StandardZeitJeStufe, ohneWarten: true);
        }
    }
}
