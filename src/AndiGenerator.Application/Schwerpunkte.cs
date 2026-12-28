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
    /// Die Koppeln, die vor allem Übrigen stehen. Heimkoppeln „wenn möglich“ nicht (Peter, 28.12.2026): Sie kommen nach ihnen mit langen
    /// Serien, engen und parallelen Spielen. Alle zu erfüllen kostete in der Verbandsoberliga 10 bis 13 lange Serien statt 3 bis 5.
    /// </summary>
    private static readonly Kostenkriterium[] Koppelkriterien = [Kostenkriterium.Heimkoppel, Kostenkriterium.Auswaertskoppel];

    private static readonly Kostenkriterium[] Wechselkriterien = [Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie];

    /// <summary>Was in „Wünsche der Vereine zuerst“ gleich gewichtet nach den Wünschen und vor dem Feinschliff kommt (soweit es dort kein Wunsch ist).</summary>
    private static readonly Kostenkriterium[] NachDenWuenschen = [Kostenkriterium.DreiTageAbstand, Kostenkriterium.UngleichHeimAuswaerts, Kostenkriterium.WechselSerie];

    /// <summary>
    /// Holt den Plan, den das Programm rechnet (Peter, 28.12.2026: „Pläne zur Wahl brauchen wir nicht mehr“). Die übrigen Schwerpunkte
    /// nahmen ihm die Kerne; sie gibt es nur noch zum Vergleichen (<see cref="ZumVergleichen"/>).
    /// </summary>
    public static IReadOnlyList<Schwerpunkt> ImProgramm { get; } = [Schwerpunkt.Wuensche];

    /// <summary>
    /// Holt die Schwerpunkte für <c>andigen schwerpunkte</c>. „Keine langen Serien“ nicht (Peter, 16.12.2026: in drei Tests fiel er
    /// jedes Mal weg – der Grundplan hat kaum lange Serien –, und die Kerne fehlten den übrigen).
    /// </summary>
    public static IReadOnlyList<Schwerpunkt> ZumVergleichen { get; } = [.. Enum.GetValues<Schwerpunkt>().Where(s => s != Schwerpunkt.KeineLangenSerien)];

    /// <summary>Die Einteilung eines Schwerpunkts, ausgehend von der Einteilung der Staffel.</summary>
    /// <param name="s">Der Schwerpunkt.</param>
    /// <param name="basis">Die Einteilung der Staffel.</param>
    /// <param name="koppeln">
    /// Ob es in der Klasse Koppeln gibt, die zählen (<see cref="MitKoppeln"/>): Dann stehen sie vor dem Heim-/Auswärtswechsel
    /// (Peter, 24.12.2026: „Koppel ist für mich IMMER wichtiger als Heim/Auswärts Wechsel“); Ausnahme siehe <see cref="KoppelnZuerst"/>.
    /// </param>
    /// <returns>Die vollständige Einteilung.</returns>
    public static Stufeneinteilung Einteilung(Schwerpunkt s, Stufeneinteilung basis, bool koppeln = false)
    {
        ArgumentNullException.ThrowIfNull(basis);
        if (basis.WieMeinl)
        {
            // Nach der Pflicht zählt alles zusammen, jedes Kriterium mit seinem Preis (Meinlwertung).
            return Nur(basis, []).Vervollstaendigt() with { Gerecht = true };
        }

        // Die Pflicht bleibt in jedem Schwerpunkt allein in A (Peter, 16.12.2026, zweiter Test): Mit dem Wechsel oder den
        // Doppelbelastungen in A tauschte die Suche Auswärtskoppeln gegen sie, und Grenzen für die Pflicht hielten die Suche ganz
        // fest (die Inseln kennen sie nicht). Was vor den Wünschen stehen soll, kommt deshalb nach B und die Wünsche an den
        // Anfang von C (dort mit einer weichen Grenze 0, siehe Vorgaben).
        // 3-Tage-Abstand und 2 Spiele pro Woche je Plan getrennt und unterschiedlich stark, der 3-Tage-Abstand immer eine Stufe
        // stärker (Peter, 18.12.2026: bisher nur gemeinsam und nur ganz auf 0):
        //   Wünsche zuerst: 3T mit gleich vielen Heim- und Auswärtsspielen und Serien nach den Wünschen, 2W Feinschliff ·
        //   Ausgewogen: 3T wie ein Wunsch, 2W nur wenn gratis · Wechsel: 3T mit dem Wechsel vor den Wünschen, 2W Feinschliff ·
        //   Keine Spiele kurz hintereinander: 3T vor den Wünschen, 2W wie ein Wunsch, ebenso lange Serien (Peter, 27.12.2026: sonst
        //   opferte nur dieser Plan sie; in der 4. Kreisklasse waren es 20, in der Verbandsliga Süd-West 15 bis 17).
        //   Dort gleichauf mit den Koppeln: Halbes Gewicht für die Serien oder doppeltes für die Koppeln gab in Proben keine besseren Pläne.
        // Gibt es Koppeln, stehen sie bei „Ausgewogen“ und „Wechsel“ in B, der Wechsel folgt als Vorgabe.
        Kostenkriterium[] offeneKoppeln = [.. Koppelkriterien.Where(k => koppeln && !basis.A.Contains(k))];

        // Spiele zur selben Zeit wie eine Nachbarmannschaft kommen erst nach den Koppeln, mit Mindestabstand und Serien (Peter, 25.12.2026):
        // Es sind oft viel mehr, und eine Koppel zählte nicht mehr als eines davon.
        // Stehen Serien und enge Spiele immer davor, gilt das auch ohne Koppeln (Peter, 28.12.2026).
        Kostenkriterium[] nachDenKoppeln = ParalleleDahinter(basis, koppeln) ? [Kostenkriterium.ParalleleSpiele, Kostenkriterium.HeimkoppelWennMoeglich] : [];
        if (basis.Vorrang == Vorgabenvorrang.VorParallelen)
        {
            // Einer je Mannschaft kostet wenig, jeder weitere viel (Peter, 28.12.2026): Ganz ohne sie blieben in der Verbandsoberliga
            // 7 bis 10 lange Serien statt 3 bis 4 stehen.
            nachDenKoppeln = [.. nachDenKoppeln, Kostenkriterium.Ausweichtermine];
        }

        // Gleich viele Heim- und Auswärtsspiele bleiben neben den Koppeln, wo sie ein Wunsch sind (Peter, 24.12.2026): Dahinter kosteten
        // zwei erfüllte Koppeln mehr 10 ungleiche Heimspielzahlen.
        Kostenkriterium[] gleichViele = [.. basis.B.Where(k => k == Kostenkriterium.UngleichHeimAuswaerts)];
        Stufeneinteilung e = s switch
        {
            Schwerpunkt.Wuensche => Nur(basis, [.. basis.B.Union(offeneKoppeln).Except([Kostenkriterium.DreiTageAbstand, Kostenkriterium.WechselSerie, .. nachDenKoppeln])]),
            Schwerpunkt.WenigeDoppelbelastungen => Nur(basis, [Kostenkriterium.DreiTageAbstand]),
            Schwerpunkt.Ausgewogen or Schwerpunkt.Wechsel when offeneKoppeln.Length > 0 => Nur(basis, [.. offeneKoppeln, .. gleichViele]),
            Schwerpunkt.Ausgewogen => Nur(basis, [.. basis.B.Union(Wechselkriterien).Union([Kostenkriterium.DreiTageAbstand])]),
            Schwerpunkt.KeineLangenSerien => Nur(basis, [.. basis.B.Union([Kostenkriterium.WechselSerie])]),
            Schwerpunkt.Wechsel => Nur(basis, [.. Wechselkriterien, Kostenkriterium.DreiTageAbstand]),
            _ => basis,
        };
        return e.Vervollstaendigt() with { Gerecht = true };
    }

    /// <summary>
    /// Die Kriterien, die ein Schwerpunkt nach seiner Stufe B und vor dem übrigen Feinschliff drückt (weiche Grenze 0): „nur wenn
    /// gratis“ bzw. – mit den Wünschen der Vereine zusammen – „wie ein Wunsch“. Nur Kriterien, die in seiner Einteilung in C stehen.
    /// </summary>
    /// <param name="s">Der Schwerpunkt.</param>
    /// <param name="basis">Die Einteilung der Staffel.</param>
    /// <param name="koppeln">Wie bei <see cref="Einteilung"/>.</param>
    /// <returns>Je Kriterium die Grenze 0 (leer, wenn keine).</returns>
    public static IReadOnlyDictionary<Kostenkriterium, int> Vorgaben(Schwerpunkt s, Stufeneinteilung basis, bool koppeln = false)
    {
        ArgumentNullException.ThrowIfNull(basis);
        if (basis.WieMeinl)
        {
            return new Dictionary<Kostenkriterium, int>();
        }

        IEnumerable<Kostenkriterium> wuensche = basis.B;
        IEnumerable<Kostenkriterium> kriterien = s switch
        {
            Schwerpunkt.Wuensche when ParalleleDahinter(basis, koppeln) => [.. NachDenWuenschen, Kostenkriterium.HeimkoppelWennMoeglich, .. wuensche.Where(k => k == Kostenkriterium.ParalleleSpiele || (k == Kostenkriterium.Ausweichtermine && basis.Vorrang == Vorgabenvorrang.VorParallelen))],
            Schwerpunkt.Wuensche => NachDenWuenschen,
            Schwerpunkt.Ausgewogen when koppeln => [.. wuensche, .. Wechselkriterien, Kostenkriterium.DreiTageAbstand, Kostenkriterium.HeimkoppelWennMoeglich],
            Schwerpunkt.Ausgewogen => [Kostenkriterium.ZweiSpieleProWoche],
            Schwerpunkt.Wechsel when koppeln => [.. Wechselkriterien, Kostenkriterium.DreiTageAbstand, Kostenkriterium.HeimkoppelWennMoeglich],
            Schwerpunkt.Wechsel => wuensche,
            Schwerpunkt.WenigeDoppelbelastungen when koppeln => [.. wuensche.Where(k => k != Kostenkriterium.ParalleleSpiele), .. Koppelkriterien, Kostenkriterium.HeimkoppelWennMoeglich, Kostenkriterium.WechselSerie, Kostenkriterium.ZweiSpieleProWoche],
            Schwerpunkt.WenigeDoppelbelastungen => [.. wuensche, Kostenkriterium.WechselSerie, Kostenkriterium.ZweiSpieleProWoche],
            _ => [],
        };
        Stufeneinteilung e = Einteilung(s, basis, koppeln);
        return kriterien.Where(k => e.StufeVon(k) == Stufe.C && Stufeneinteilung.HatAnzahl(k)).Distinct().ToDictionary(k => k, _ => 0);
    }

    /// <summary>Ob es in der Klasse Koppeln gibt, die nach den Optionen zählen.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <returns><c>true</c>, wenn eine Mannschaft Koppeltermine oder Auswärtskoppeln hat und sie berücksichtigt werden.</returns>
    public static bool MitKoppeln(Staffel staffel, Berechnungsoptionen optionen)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        return (Stufeneinteilung.Beruecksichtigt(Kostenkriterium.Auswaertskoppel, optionen) && staffel.Mannschaften.Any(m => m.Auswaertskoppeln.Count > 0))
            || (Stufeneinteilung.Beruecksichtigt(Kostenkriterium.Heimkoppel, optionen) && staffel.Mannschaften.Any(m => m.Heimspieltermine.Any(h => h.Koppelung != Terminkoppelung.Keine)));
    }

    /// <summary>Ob die Koppeln in einem Schwerpunkt vor dem Heim-/Auswärtswechsel stehen (Angabe für <see cref="Einteilung"/>, <see cref="Vorgaben"/> und <see cref="Beschreibung"/>).</summary>
    /// <param name="s">Der Schwerpunkt.</param>
    /// <param name="koppeln">Ob es in der Klasse Koppeln gibt, die zählen (<see cref="MitKoppeln"/>).</param>
    /// <param name="wechselVorKoppeln">Ob „Heim und Auswärts im Wechsel“ davon ausgenommen ist (<see cref="Verbandsprofil.WechselVorKoppeln"/>).</param>
    /// <returns><c>true</c>, wenn die Koppeln vorgehen.</returns>
    public static bool KoppelnZuerst(Schwerpunkt s, bool koppeln, bool wechselVorKoppeln) =>
        koppeln && !(wechselVorKoppeln && s == Schwerpunkt.Wechsel);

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
    /// <param name="optionen">Die Optionen (Mindestabstand oder ein Spiel je Woche).</param>
    /// <param name="koppeln">Wie bei <see cref="Einteilung"/>.</param>
    /// <returns>Der Satz.</returns>
    public static string Beschreibung(Schwerpunkt s, Stufeneinteilung basis, Berechnungsoptionen optionen, bool koppeln = false)
    {
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(optionen);
        if (basis.WieMeinl)
        {
            return "Erst die Pflicht, dann zählt jeder Verstoß so viel wie im Meinl-Generator.";
        }

        string abstand = Abstandstext(optionen);
        string[] teile = [.. Einteilung(Schwerpunkt.Wuensche, basis, koppeln).B.Where(Stufeneinteilung.HatAnzahl).Select(k => Wunschname(k, basis, abstand)).Where(n => n.Length > 0).Distinct()];
        string wuensche = teile.Length == 0 ? "die Wünsche der Vereine" : $"die Wünsche der Vereine ({string.Join(", ", teile)})";

        // Zählt der Abstand schon als Wunsch (TTVWH), steht er in der Aufzählung und nicht noch einmal für sich.
        bool abstandIstWunsch = basis.B.Contains(Kostenkriterium.DreiTageAbstand);
        string uebrige = abstandIstWunsch ? "die übrigen Wünsche der Vereine" : "die Wünsche der Vereine";
        string gleichViele = basis.B.Contains(Kostenkriterium.UngleichHeimAuswaerts) ? string.Empty : ", gleich viele Heim- und Auswärtsspiele";
        string parallele = ParalleleDahinter(basis, koppeln) && basis.B.Contains(Kostenkriterium.ParalleleSpiele) ? ", wenige parallele Spiele" : string.Empty;
        string ausweich = basis.Vorrang == Vorgabenvorrang.VorParallelen && basis.B.Contains(Kostenkriterium.Ausweichtermine) ? ", möglichst höchstens ein Ausweichtermin je Mannschaft" : string.Empty;
        string vorn = gleichViele.Length == 0 ? "Erst die Koppeln und gleich viele Heim- und Auswärtsspiele" : "Erst die Koppeln";
        bool woche = basis.StufeVon(Kostenkriterium.ZweiSpieleProWoche) == Stufe.C;
        return s switch
        {
            Schwerpunkt.Wuensche => $"Erst {wuensche}, dann {abstand}{gleichViele}{parallele}{(koppeln ? ", Heimkoppeln „wenn möglich“" : string.Empty)}{ausweich} und keine langen Serien, dann der Rest.",
            Schwerpunkt.Ausgewogen when koppeln => $"{vorn}, dann zählen die übrigen Wünsche der Vereine, Heim-/Auswärtswechsel und {abstand} gleich viel.",
            Schwerpunkt.Wechsel when koppeln => $"{vorn}, dann Heim-/Auswärtswechsel und {abstand}, dann die übrigen Wünsche der Vereine.",
            Schwerpunkt.WenigeDoppelbelastungen => $"Erst {abstand}, dann zählen {uebrige}{(woche ? ", lange Serien und 2 Spiele pro Woche" : " und lange Serien")} gleich viel.",
            Schwerpunkt.Ausgewogen => $"Wünsche der Vereine{(abstandIstWunsch ? " und Heim-/Auswärtswechsel" : $", Heim-/Auswärtswechsel und {abstand}")} zählen gleich viel{(woche ? "; 2 Spiele pro Woche, wo es nichts kostet" : string.Empty)}.",
            Schwerpunkt.KeineLangenSerien => "Wie „Wünsche der Vereine zuerst“, aber keine langen Heim- oder Auswärtsserien.",
            Schwerpunkt.Wechsel => $"Erst Heim-/Auswärtswechsel und {abstand}, dann {uebrige}.",
            _ => string.Empty,
        };
    }

    /// <summary>
    /// Was einem Schwerpunkt nach der Pflicht am wichtigsten ist, in Worten (Peter, 26.12.2026: für den Kopf der Pläne zur Wahl), z. B.
    /// „Koppeln und Sperrtermine“. Dafür gilt die Untergrenze des Laufs (<see cref="Schwerpunktlauf.SchrankeB"/>).
    /// </summary>
    /// <param name="vorn">Die Kriterien der Stufe B seiner Einteilung (<see cref="Einteilung"/>).</param>
    /// <returns>Der Text; leer, wenn keines eine Anzahl hat.</returns>
    public static string Hauptziel(IEnumerable<Kostenkriterium> vorn)
    {
        string[] namen = [.. vorn.Where(Stufeneinteilung.HatAnzahl).Select(k => k switch
        {
            _ when Koppelkriterien.Contains(k) => "Koppeln",
            Kostenkriterium.HeimkoppelWennMoeglich => "Koppeln",
            _ when Wechselkriterien.Contains(k) => "Heim-/Auswärtswechsel",
            Kostenkriterium.Sperrtermine or Kostenkriterium.SperrtermineViele => "Sperrtermine",
            Kostenkriterium.UngleichHeimAuswaerts => "gleich viele Heimspiele",
            _ => Planqualitaet.Name(k),
        }).Distinct()];
        return namen.Length < 2 ? string.Concat(namen) : string.Join(", ", namen[..^1]) + " und " + namen[^1];
    }

    /// <summary>Der Abstand zwischen zwei Spielen einer Mannschaft, wie er eingestellt ist.</summary>
    private static string Abstandstext(Berechnungsoptionen optionen) => optionen.WochenendeDazwischen
        ? "höchstens ein Spiel je Woche"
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

    /// <summary>Ob parallele Spiele hinter langen Serien und engen Spielen stehen statt unter den Wünschen.</summary>
    private static bool ParalleleDahinter(Stufeneinteilung basis, bool koppeln) => koppeln || basis.Vorrang == Vorgabenvorrang.VorParallelen;

    /// <summary>Genau diese Kriterien in B, die übrigen Wünsche der Vereine dahinter am Anfang des Feinschliffs.</summary>
    private static Stufeneinteilung Nur(Stufeneinteilung basis, Kostenkriterium[] kriterien) =>
        basis with { B = kriterien, C = [.. basis.B.Concat(basis.C).Except(kriterien)] };
}
