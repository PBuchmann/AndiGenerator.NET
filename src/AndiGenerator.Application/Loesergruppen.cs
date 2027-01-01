// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>In welcher Reihenfolge Löser und Abkühlsuche die Kriterien angehen (normaler Modus und Expertenmodus).</summary>
internal static class Loesergruppen
{
    /// <summary>So vielmal mehr Punkte als das Übrige der Stufe C braucht ein Kriterium, damit der Löser es zuerst allein senkt.</summary>
    private const int DeutlichMehr = 10;

    /// <summary>Was der Löser nach Pflicht und Wünschen senkt, eine Gruppe nach der anderen; die letzte ist der Feinschliff.</summary>
    /// <param name="einteilung">Die Einteilung.</param>
    /// <param name="vorgaben">Die Kriterien, die nach den Wünschen und vor dem Feinschliff kommen.</param>
    /// <returns>Die Gruppen.</returns>
    public static IReadOnlyList<IReadOnlyList<Kostenkriterium>> Nach(Stufeneinteilung einteilung, IReadOnlyList<Kostenkriterium> vorgaben)
    {
        if (einteilung.WieMeinl)
        {
            // Zuerst nur, was viel kostet (Peter, 28.12.2026): Offene Auswärtskoppeln schließt die Abkühlsuche allein kaum
            // (Verbandsoberliga: 7 bis 11 bleiben offen), und in der Summe aller Kriterien kam der Löser je nach Lauf nicht so weit.
            Kostenkriterium[] alle = [.. Enum.GetValues<Kostenkriterium>().Where(k => Meinlwertung.Preis(k, einteilung.Meinl) > 0)];
            return [[.. alle.Where(k => Meinlwertung.Preis(k, einteilung.Meinl) >= Meinlwertung.Teuer)], alle];
        }

        if (einteilung.Guete is { } guete)
        {
            // Vier Stufen: zuerst, was viel mehr Punkte hat als das Übrige der Stufe C, dann alle, dann Stufe D.
            int[] punkte = [.. vorgaben.Select(k => guete.Punkte(k) ?? 1).DefaultIfEmpty(1)];
            int wenigste = punkte.Min();
            Kostenkriterium[] fein = [.. Enum.GetValues<Kostenkriterium>().Where(k => k is not (Kostenkriterium.Setzliste or Kostenkriterium.SechzigKilometerRegel)
                && Stufeneinteilung.HatAnzahl(k) && einteilung.StufeMitFeinschliff(k) == Stufe.D)];
            return punkte.Max() >= DeutlichMehr * wenigste ? [[.. vorgaben.Where(k => guete.Punkte(k) > wenigste)], vorgaben, fein] : [vorgaben, fein];
        }

        Kostenkriterium[] feinschliff = [Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie, Kostenkriterium.Spielverteilung, Kostenkriterium.AbstandHeimAuswaerts];

        // Zuerst nur, was vor den parallelen Spielen steht, dann alle Vorgaben (Peter, 28.12.2026): Auf einmal blieb der Löser je nach
        // Lauf bei 5 bis 15 langen Serien stehen.
        return einteilung.Vorrang == Vorgabenvorrang.VorParallelen && vorgaben.Contains(Kostenkriterium.ParalleleSpiele)
            ? [[.. vorgaben.Where(k => einteilung.Vorgabengewicht(k) > 1)], vorgaben, feinschliff]
            : [vorgaben, feinschliff];
    }

    /// <summary>
    /// Sind Koppeln Wünsche und stehen die wichtigsten Vorgaben allein in der ersten Gruppe, senkt der Löser beides zusammen
    /// (<see cref="Stufeneinteilung.Voran"/>). Die Suche daneben behält ihre Einteilung.
    /// </summary>
    /// <param name="einteilung">Die Einteilung.</param>
    /// <param name="gruppen">Die Gruppen nach Pflicht und Wünschen (<see cref="Nach"/>).</param>
    /// <returns>Die Einteilung und die Gruppen für den Löser; unverändert, wenn es nicht passt.</returns>
    public static (Stufeneinteilung Einteilung, IReadOnlyList<IReadOnlyList<Kostenkriterium>> Gruppen) MitWuenschen(Stufeneinteilung einteilung, IReadOnlyList<IReadOnlyList<Kostenkriterium>> gruppen)
    {
        Kostenkriterium[] wuensche = [.. einteilung.B.Where(Stufeneinteilung.HatAnzahl)];
        bool passt = !einteilung.WieMeinl && einteilung.Guete is null && einteilung.Vorrang == Vorgabenvorrang.VorParallelen
            && gruppen.Count > 2 && wuensche.Length == einteilung.B.Count && wuensche.Contains(Kostenkriterium.Auswaertskoppel);
        return passt
            ? (einteilung with { B = [], C = [.. wuensche, .. einteilung.C], Voran = wuensche }, [[.. wuensche, .. gruppen[0]], .. gruppen.Skip(1)])
            : (einteilung, gruppen);
    }

    /// <summary>Kriterien, von denen der Klassenleiter oder der Verband keinen Verstoß will: Sie kommen vor der übrigen Pflicht.</summary>
    /// <param name="grenzen">Die Grenzen je Kriterium.</param>
    /// <returns>Die Kriterien mit der Grenze 0.</returns>
    public static Kostenkriterium[] Zuerst(IReadOnlyDictionary<Kostenkriterium, int>? grenzen) =>
        [.. (grenzen ?? new Dictionary<Kostenkriterium, int>()).Where(g => g.Value == 0).Select(g => g.Key)];

    /// <summary>
    /// Stehen die Sperrtermine aller Mannschaften in der Pflicht (DTTB), gilt für sie „höchstens 0“ und sie kommen vor den übrigen
    /// Pflichten (Peter, 24.12.2026); eine eigene Grenze des Klassenleiters geht vor.
    /// </summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <returns>Die Staffel mit diesen Grenzen.</returns>
    public static Staffel MitSperrterminenZuerst(Staffel staffel)
    {
        Stufeneinteilung einteilung = Stufeneinteilung.FuerStaffel(staffel);
        IReadOnlyDictionary<Kostenkriterium, int> eigene = Kriteriengrenzen.Lesen(staffel.Kriteriengrenzen);
        IReadOnlyDictionary<Kostenkriterium, int> grenzen = MitSperrterminenZuerst(einteilung, eigene);
        return ReferenceEquals(grenzen, eigene) ? staffel : staffel with { Kriteriengrenzen = Kriteriengrenzen.Text(grenzen) };
    }

    /// <summary>Wie <see cref="MitSperrterminenZuerst(Staffel)"/>, für die Grenzen allein.</summary>
    /// <param name="einteilung">Die Einteilung.</param>
    /// <param name="eigene">Die Grenzen des Klassenleiters.</param>
    /// <returns>Die ergänzten Grenzen, oder dieselben.</returns>
    public static IReadOnlyDictionary<Kostenkriterium, int> MitSperrterminenZuerst(Stufeneinteilung einteilung, IReadOnlyDictionary<Kostenkriterium, int> eigene)
    {
        if (einteilung.StufeVon(Kostenkriterium.SperrtermineViele) != Stufe.A || einteilung.StufeVon(Kostenkriterium.Sperrtermine) != Stufe.A)
        {
            return eigene;
        }

        var grenzen = new Dictionary<Kostenkriterium, int>(eigene);
        grenzen.TryAdd(Kostenkriterium.Sperrtermine, 0);
        grenzen.TryAdd(Kostenkriterium.SperrtermineViele, 0);
        if (einteilung.WieMeinl)
        {
            // Sonst tauschte die Suche das vereinsinterne Spiel am Rundenanfang gegen „zusammen/im Wechsel mit“ (beide Pflicht).
            grenzen.TryAdd(Kostenkriterium.VereinsinterneSpieleAmAnfang, 0);
        }

        return grenzen;
    }
}
