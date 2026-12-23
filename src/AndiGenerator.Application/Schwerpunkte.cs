// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>Einteilung, Name und Beschreibung der <see cref="Schwerpunkt"/>e.</summary>
public static class Schwerpunkte
{
    /// <summary>
    /// Die Schwerpunkte, die für eine Staffel gerechnet werden. „Keine langen Serien“ nicht mehr (Peter, 16.12.2026: in drei Tests
    /// fiel er jedes Mal weg – der Grundplan hat kaum lange Serien –, und die Kerne fehlten den übrigen).
    /// </summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <returns>Die Schwerpunkte in der Reihenfolge des Vorrangs.</returns>
    public static IReadOnlyList<Schwerpunkt> FuerStaffel(Staffel staffel)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        return [.. Enum.GetValues<Schwerpunkt>().Where(s => s != Schwerpunkt.KeineLangenSerien)];
    }

    /// <summary>Die Einteilung eines Schwerpunkts, ausgehend von der Einteilung der Staffel.</summary>
    /// <param name="s">Der Schwerpunkt.</param>
    /// <param name="basis">Die Einteilung der Staffel.</param>
    /// <returns>Die vollständige Einteilung.</returns>
    public static Stufeneinteilung Einteilung(Schwerpunkt s, Stufeneinteilung basis)
    {
        ArgumentNullException.ThrowIfNull(basis);

        // Die Pflicht bleibt in jedem Schwerpunkt allein in A (Peter, 16.12.2026, zweiter Test): Mit dem Wechsel oder den
        // Doppelbelastungen in A tauschte die Suche Auswärtskoppeln gegen sie, und Grenzen für die Pflicht hielten die Suche ganz
        // fest (die Inseln kennen sie nicht). Was vor den Wünschen stehen soll, kommt deshalb nach B und die Wünsche an den
        // Anfang von C (dort mit einer weichen Grenze 0, siehe Vorgaben).
        // 3-Tage-Abstand und 2 Spiele pro Woche je Plan getrennt und unterschiedlich stark, der 3-Tage-Abstand immer eine Stufe
        // stärker (Peter, 18.12.2026: bisher nur gemeinsam und nur ganz auf 0):
        //   Wünsche zuerst: 3T nur wenn gratis, 2W Feinschliff · Ausgewogen: 3T wie ein Wunsch, 2W nur wenn gratis ·
        //   Wechsel: 3T mit dem Wechsel vor den Wünschen, 2W Feinschliff · Keine Spiele kurz hintereinander: 3T vor den Wünschen,
        //   2W wie ein Wunsch.
        Kostenkriterium[] wechsel = [Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie];
        Stufeneinteilung e = s switch
        {
            Schwerpunkt.WenigeDoppelbelastungen => VorDenWuenschen(basis, [Kostenkriterium.DreiTageAbstand]),
            Schwerpunkt.Ausgewogen => MitDenWuenschen(basis, [.. wechsel, Kostenkriterium.DreiTageAbstand]),
            Schwerpunkt.KeineLangenSerien => MitDenWuenschen(basis, [Kostenkriterium.WechselSerie]),
            Schwerpunkt.Wechsel => VorDenWuenschen(basis, [.. wechsel, Kostenkriterium.DreiTageAbstand]),
            _ => basis,
        };
        return e.Vervollstaendigt();
    }

    /// <summary>
    /// Die Kriterien, die ein Schwerpunkt nach seiner Stufe B und vor dem übrigen Feinschliff drückt (weiche Grenze 0): „nur wenn
    /// gratis“ bzw. – mit den Wünschen der Vereine zusammen – „wie ein Wunsch“. Nur Kriterien, die in seiner Einteilung in C stehen.
    /// </summary>
    /// <param name="s">Der Schwerpunkt.</param>
    /// <param name="basis">Die Einteilung der Staffel.</param>
    /// <param name="regel">
    /// Die Wechselregel der Klasse: Bei der strengen kommen im Schwerpunkt „Wünsche zuerst“ die langen Serien (drei Heim- oder
    /// Auswärtsspiele in Folge) vor dem übrigen Wechsel (Peter, 23.12.2026).
    /// </param>
    /// <returns>Je Kriterium die Grenze 0 (leer, wenn keine).</returns>
    public static IReadOnlyDictionary<Kostenkriterium, int> Vorgaben(Schwerpunkt s, Stufeneinteilung basis, Wechselregel regel = Wechselregel.Fenster)
    {
        ArgumentNullException.ThrowIfNull(basis);
        IEnumerable<Kostenkriterium> wuensche = basis.B;
        IEnumerable<Kostenkriterium> kriterien = s switch
        {
            Schwerpunkt.Wuensche when regel == Wechselregel.Streng => [Kostenkriterium.DreiTageAbstand, Kostenkriterium.WechselSerie],
            Schwerpunkt.Wuensche => [Kostenkriterium.DreiTageAbstand],
            Schwerpunkt.Ausgewogen => [Kostenkriterium.ZweiSpieleProWoche],
            Schwerpunkt.Wechsel => wuensche,
            Schwerpunkt.WenigeDoppelbelastungen => [.. wuensche, Kostenkriterium.ZweiSpieleProWoche],
            _ => [],
        };
        Stufeneinteilung e = Einteilung(s, basis);
        return kriterien.Where(k => e.StufeVon(k) == Stufe.C && Stufeneinteilung.HatAnzahl(k)).Distinct().ToDictionary(k => k, _ => 0);
    }

    /// <summary>Der Name für die Kachel.</summary>
    /// <param name="s">Der Schwerpunkt.</param>
    /// <returns>z. B. „Wünsche der Vereine zuerst“.</returns>
    public static string Name(Schwerpunkt s) => s switch
    {
        Schwerpunkt.Wuensche => "Wünsche der Vereine zuerst",
        Schwerpunkt.WenigeDoppelbelastungen => "Keine Spiele kurz hintereinander",
        Schwerpunkt.Ausgewogen => "Ausgewogen",
        Schwerpunkt.KeineLangenSerien => "Keine langen Serien",
        Schwerpunkt.Wechsel => "Heim und Auswärts im Wechsel",
        _ => s.ToString(),
    };

    /// <summary>
    /// Was der Schwerpunkt bedeutet, in einem Satz: mit den Wünschen und dem Abstand, die für den Verband der Staffel gelten (Peter,
    /// 22.12.2026; vorher stand überall „3-Tage-Abstand“ und eine feste Aufzählung der Wünsche).
    /// </summary>
    /// <param name="s">Der Schwerpunkt.</param>
    /// <param name="basis">Die Einteilung der Staffel.</param>
    /// <param name="optionen">Die Optionen (Mindestabstand oder Wochenende dazwischen).</param>
    /// <returns>Der Satz.</returns>
    public static string Beschreibung(Schwerpunkt s, Stufeneinteilung basis, Berechnungsoptionen optionen)
    {
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(optionen);
        string abstand = Abstandstext(optionen);
        string[] teile = [.. basis.B.Where(Stufeneinteilung.HatAnzahl).Select(k => Wunschname(k, basis, abstand)).Where(n => n.Length > 0).Distinct()];
        string wuensche = teile.Length == 0 ? "die Wünsche der Vereine" : $"die Wünsche der Vereine ({string.Join(", ", teile)})";

        // Zählt der Abstand schon als Wunsch (TTVWH), steht er in der Aufzählung und nicht noch einmal für sich.
        bool abstandIstWunsch = basis.B.Contains(Kostenkriterium.DreiTageAbstand);
        string uebrige = abstandIstWunsch ? "die übrigen Wünsche der Vereine" : "die Wünsche der Vereine";
        bool woche = basis.StufeVon(Kostenkriterium.ZweiSpieleProWoche) == Stufe.C;
        return s switch
        {
            Schwerpunkt.Wuensche => $"Erst {wuensche}{(abstandIstWunsch ? string.Empty : $", dann {abstand}, wo es nichts kostet")}, dann der Rest.",
            Schwerpunkt.WenigeDoppelbelastungen => $"Erst {abstand}, dann {uebrige}{(woche ? " und 2 Spiele pro Woche gleich viel" : string.Empty)}.",
            Schwerpunkt.Ausgewogen => $"Wünsche der Vereine{(abstandIstWunsch ? " und Heim-/Auswärtswechsel" : $", Heim-/Auswärtswechsel und {abstand}")} zählen gleich viel{(woche ? "; 2 Spiele pro Woche, wo es nichts kostet" : string.Empty)}.",
            Schwerpunkt.KeineLangenSerien => "Wie „Wünsche der Vereine zuerst“, aber keine langen Heim- oder Auswärtsserien.",
            Schwerpunkt.Wechsel => $"Erst Heim-/Auswärtswechsel und {abstand}, dann {uebrige}.",
            _ => string.Empty,
        };
    }

    /// <summary>Der Abstand zwischen zwei Spielen einer Mannschaft, wie er eingestellt ist.</summary>
    private static string Abstandstext(Berechnungsoptionen optionen) => optionen.WochenendeDazwischen
        ? "ein Wochenende zwischen zwei Spielen"
        : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Mindestabstand ({optionen.Mindestabstand} Tage)");

    /// <summary>Ein Kriterium der Stufe B als Wunsch in der Aufzählung; leer für den Wechsel, der eine eigene Zeile hat.</summary>
    private static string Wunschname(Kostenkriterium k, Stufeneinteilung basis, string abstand) => k switch
    {
        Kostenkriterium.WechselFenster or Kostenkriterium.WechselSerie => string.Empty,
        Kostenkriterium.Heimkoppel or Kostenkriterium.HeimkoppelWennMoeglich => basis.B.Contains(Kostenkriterium.Auswaertskoppel) ? "Koppeln" : "Heimkoppeln",
        Kostenkriterium.Auswaertskoppel => basis.B.Contains(Kostenkriterium.Heimkoppel) || basis.B.Contains(Kostenkriterium.HeimkoppelWennMoeglich) ? "Koppeln" : "Auswärtskoppeln",
        Kostenkriterium.Sperrtermine => "Sperrtermine",
        Kostenkriterium.SperrtermineViele => basis.B.Contains(Kostenkriterium.Sperrtermine) ? "Sperrtermine" : "Sperrtermine bei Mannschaften mit vielen",
        Kostenkriterium.ParalleleSpiele => "parallele Spiele",
        Kostenkriterium.UngleichHeimAuswaerts => "gleich viele Heim- und Auswärtsspiele",
        Kostenkriterium.DreiTageAbstand => abstand,
        _ => Planqualitaet.Name(k),
    };

    /// <summary>Die Kriterien als Wunsch neben den Wünschen der Vereine.</summary>
    private static Stufeneinteilung MitDenWuenschen(Stufeneinteilung basis, IReadOnlyList<Kostenkriterium> kriterien) =>
        basis with { B = [.. basis.B, .. kriterien.Where(k => !basis.B.Contains(k))], C = [.. basis.C.Where(k => !kriterien.Contains(k))] };

    /// <summary>Die Kriterien als Wunsch, die Wünsche der Vereine dahinter am Anfang des Feinschliffs.</summary>
    private static Stufeneinteilung VorDenWuenschen(Stufeneinteilung basis, IReadOnlyList<Kostenkriterium> kriterien) =>
        basis with { B = [.. kriterien], C = [.. basis.B.Where(k => !kriterien.Contains(k)), .. basis.C.Where(k => !kriterien.Contains(k))] };
}
