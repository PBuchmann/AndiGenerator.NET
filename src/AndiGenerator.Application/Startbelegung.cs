// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>
/// Eine Einteilung, mit der der Expertenmodus beginnt (Peter, 28.12.2026: „Die Planalternativen sollen nur Initialisierungen des
/// Expertenmodus sein“); danach lässt sich jedes Kriterium umstufen und jede Punktzahl ändern.
/// </summary>
/// <param name="Name">Der Name, z. B. „Bester Plan“.</param>
/// <param name="Beschreibung">Was sie bedeutet, in einem Satz.</param>
/// <param name="Einteilung">Die Einteilung: vier Stufen, bei der Wertung wie Meinl die Pflicht und dahinter seine Preise.</param>
public sealed record Startbelegung(string Name, string Beschreibung, Stufeneinteilung Einteilung)
{
    /// <summary>Die Startbelegungen einer Klasse, „Bester Plan“ zuerst.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="verband">Der gewählte Verband.</param>
    /// <param name="ohneVereinswuensche">Normal planen, auch wenn es „zusammen mit“ und „im Wechsel mit“ gibt.</param>
    /// <returns>Die Startbelegungen.</returns>
    public static IReadOnlyList<Startbelegung> Fuer(Staffel staffel, Berechnungsoptionen optionen, Verband verband, bool ohneVereinswuensche = false)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(verband);
        Wechselregel wechsel = Stufeneinteilung.FuerStaffel(staffel).Wechsel;
        if (!ohneVereinswuensche && Verbandsprofil.NachVereinswuenschen(staffel))
        {
            // „Zusammen/im Wechsel mit“ kennt nur die Wertung des Meinl-Generators.
            return [WieMeinl(Verbandsprofil.EinteilungNachVereinswuenschen() with { Wechsel = wechsel }, optionen)];
        }

        Stufeneinteilung basis = Verbandsprofil.Gewaehlt(verband, true) with { Wechsel = wechsel };
        bool mitKoppeln = Schwerpunkte.MitKoppeln(staffel, optionen);
        var liste = new List<Startbelegung>();
        foreach ((Schwerpunkt s, string name) in new[]
        {
            (Schwerpunkt.Wuensche, "Bester Plan"),
            (Schwerpunkt.Ausgewogen, Schwerpunkte.Name(Schwerpunkt.Ausgewogen)),
            (Schwerpunkt.Wechsel, Schwerpunkte.Name(Schwerpunkt.Wechsel)),
            (Schwerpunkt.WenigeDoppelbelastungen, "Wenig enge Spiele"),
        })
        {
            bool koppeln = Schwerpunkte.KoppelnZuerst(s, mitKoppeln, Verbandsprofil.WechselVorKoppeln(verband));
            liste.Add(new(name, Schwerpunkte.Beschreibung(s, basis, optionen, koppeln), InVierStufen(s, basis, koppeln)));
        }

        if (Verbandsprofil.EinteilungWieMeinl(verband) is { } meinl)
        {
            liste.Insert(1, WieMeinl(meinl with { Wechsel = wechsel }, optionen));
        }

        return liste;
    }

    /// <summary>Die Einteilung eines Schwerpunkts mit sichtbaren Punkten: Was nach den Wünschen kommt, steht in C, der Feinschliff in D.</summary>
    /// <param name="s">Der Schwerpunkt.</param>
    /// <param name="basis">Die Einteilung der Staffel.</param>
    /// <param name="koppeln">Wie bei <see cref="Schwerpunkte.Einteilung"/>.</param>
    /// <returns>Die Einteilung; die Suche rechnet damit wie mit dem Schwerpunkt.</returns>
    public static Stufeneinteilung InVierStufen(Schwerpunkt s, Stufeneinteilung basis, bool koppeln)
    {
        Stufeneinteilung e = Schwerpunkte.Einteilung(s, basis, koppeln);
        if (e.WieMeinl || e.VierStufen)
        {
            return e;
        }

        IEnumerable<(Kostenkriterium Kriterium, int Punkte, int Weitere)> guete = Schwerpunkte.Vorgaben(s, basis, koppeln).Keys
            .Select(k => (Kriterium: k, Punkte: e.Vorgabengewicht(k), Weitere: e.Wiederholungsgewicht(k)))
            .OrderByDescending(x => x.Punkte);
        return e with { Guete = new Punktliste([.. guete]) };
    }

    /// <summary>Eine gespeicherte Einteilung in drei Stufen mit sichtbaren Punkten; A und B bleiben, wie sie sind.</summary>
    /// <param name="alt">Die Einteilung.</param>
    /// <returns>Die Einteilung in vier Stufen (dieselbe, wenn sie sie schon hat oder wie Meinl zählt).</returns>
    public static Stufeneinteilung AusDreiStufen(Stufeneinteilung alt)
    {
        ArgumentNullException.ThrowIfNull(alt);
        if (alt.WieMeinl || alt.VierStufen)
        {
            return alt;
        }

        Stufeneinteilung e = alt.Vervollstaendigt();
        IEnumerable<(Kostenkriterium Kriterium, int Punkte, int Weitere)> guete = Schwerpunkte.NachDenWuenschen.Append(Kostenkriterium.ParalleleSpiele)
            .Where(k => e.StufeVon(k) == Stufe.C)
            .Select(k => (Kriterium: k, Punkte: e.Vorgabengewicht(k), Weitere: e.Wiederholungsgewicht(k)))
            .OrderByDescending(x => x.Punkte);
        return e with { Guete = new Punktliste([.. guete]), Gerecht = true };
    }

    private static Startbelegung WieMeinl(Stufeneinteilung basis, Berechnungsoptionen optionen) =>
        new("Wie Meinl", Schwerpunkte.Beschreibung(Schwerpunkt.Wuensche, basis, optionen), Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, basis));
}
