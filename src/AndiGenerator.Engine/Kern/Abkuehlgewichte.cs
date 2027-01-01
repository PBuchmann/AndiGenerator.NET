// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Engine.Kern;

/// <summary>Was ein Verstoß in der <see cref="Abkuehlkette"/> wiegt und in welcher Reihenfolge sie zählt.</summary>
internal sealed class Abkuehlgewichte
{
    /// <summary>
    /// So viel wiegt ein Verstoß bei Pflicht, Wünschen und Vorgaben, gemessen an einem Tag zu langer Pause: Unterwegs darf die Suche sie
    /// verletzen, sonst käme sie aus vielen Plänen nicht heraus; der beste Plan wird streng nach den Stufen gewählt.
    /// </summary>
    private const int Vorrang = 20;

    /// <summary>
    /// Dasselbe Gewicht der Pflicht nach den Preisen des Meinl-Generators: Dort wiegt auch im Feinschliff manches mehr als
    /// <see cref="Vorrang"/>, und die Suche tauschte die Pflicht dagegen (gemessen an drei Klassen).
    /// </summary>
    private const int VorrangWieMeinl = 80;

    /// <summary>
    /// Dasselbe Gewicht der Pflicht, wenn eine Vorgabe vor den übrigen steht und unterwegs das Doppelte von <see cref="Vorrang"/> wiegt
    /// (28.12.2026): Mit 20 gäbe die Suche Koppeln für Serien auf, und der Plan zählte am Ende nicht (Verbandsoberliga: 4 bis 13
    /// lange Serien in vier Läufen, mit 20 waren es 7 und 17).
    /// </summary>
    private const int VorrangMitVorgaben = 60;

    /// <summary>Dasselbe für die Wünsche.</summary>
    private const int WunschMitVorgaben = 50;

    /// <summary>So viel schwerer als hier wiegen Pflicht, Wünsche und Vorgaben unterwegs (<see cref="Unterwegs"/>).</summary>
    private const int StrengerUnterwegs = 4;

    /// <summary>Was ein Verstoß gegen die Pflicht unterwegs nach den Preisen des Meinl-Generators wiegt: mehr als eine lange Serie.</summary>
    private const int PflichtWieMeinl = 1200;

    /// <summary>So viele Grenzen für den ganzen Plan zählt die Kette getrennt; weitere zählen mit der letzten zusammen.</summary>
    private const int HoechstensGrenzen = 8;

    /// <summary>Der Rang vor der Pflicht: Er zählt wie ein nicht erlaubtes Spiel.</summary>
    private const int VorDerPflicht = 4;

    // Zuerst, was billig zu zählen ist und sich bei fast jedem Zug ändert: So fällt ein schlechter Zug früh weg.
    private static readonly Kostenkriterium[] Vorn =
    [
        Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie, Kostenkriterium.Spielverteilung, Kostenkriterium.DreiTageAbstand,
        Kostenkriterium.AbstandHeimAuswaerts, Kostenkriterium.Sperrtermine, Kostenkriterium.SperrtermineViele, Kostenkriterium.ZweiSpieleProWoche,
        Kostenkriterium.UngleichHeimAuswaerts, Kostenkriterium.Pflichtspieltage,
    ];

    /// <summary>Legt die Gewichte für eine Einteilung fest.</summary>
    /// <param name="einteilung">Die Einteilung der Kriterien.</param>
    /// <param name="vorgaben">Kriterien, die nach den Wünschen und vor dem übrigen C kommen.</param>
    /// <param name="optionen">Die Optionen (was nicht berücksichtigt wird, zählt nicht).</param>
    /// <param name="zuerst">Kriterien, die vor der übrigen Pflicht kommen.</param>
    /// <param name="grenzen">Je Kriterium höchstens so viele Verstöße im ganzen Plan (beim Nachoptimieren), oder <c>null</c>.</param>
    public Abkuehlgewichte(Stufeneinteilung einteilung, IReadOnlyCollection<Kostenkriterium> vorgaben, Berechnungsoptionen optionen, IReadOnlyCollection<Kostenkriterium>? zuerst = null, IReadOnlyDictionary<Kostenkriterium, int>? grenzen = null)
    {
        Kriterien = [.. Vorn.Concat(Enum.GetValues<Kostenkriterium>().Except(Vorn))
            .Where(k => k != Kostenkriterium.VereinsinterneSpieleAmAnfang && Stufeneinteilung.HatAnzahl(k) && Stufeneinteilung.Beruecksichtigt(k, optionen)
                && !(einteilung.WieMeinl && einteilung.StufeVon(k) == Stufe.C && Meinlwertung.Preis(k, einteilung.Meinl) == 0))];
        Raenge = [.. Kriterien.Select(k => zuerst?.Contains(k) == true ? VorDerPflicht : Rang(k, einteilung, vorgaben))];
        Vorgabengewichte = [.. Kriterien.Select((k, i) => Raenge[i] == 2 ? einteilung.Vorgabengewicht(k) : 1)];
        int hoechstes = Vorgabengewichte.Max();
        int wiederholt = Array.FindIndex(Kriterien, k => einteilung.Wiederholungsgewicht(k) > 0);
        if (wiederholt >= 0 && Raenge[wiederholt] == 2)
        {
            // Eine zweite Zeile zählt nur, was über den ersten Verstoß einer Mannschaft hinausgeht.
            ZeileWiederholt = Kriterien.Length;
            Kriterien = [.. Kriterien, Kriterien[wiederholt]];
            Raenge = [.. Raenge, 2];
            Vorgabengewichte = [.. Vorgabengewichte, einteilung.Wiederholungsgewicht(Kriterien[wiederholt])];
        }

        // Steht eine Vorgabe vor den übrigen, wiegt sie unterwegs doppelt so viel wie sonst und die übrigen entsprechend weniger.
        int ohneMeinl = hoechstes > 1 ? VorrangMitVorgaben : Vorrang;
        int pflicht = einteilung.WieMeinl ? VorrangWieMeinl : ohneMeinl;
        Gewichte = [.. Kriterien.Select((k, i) => Raenge[i] switch
        {
            VorDerPflicht => 3 * pflicht,
            1 when hoechstes > 1 => WunschMitVorgaben,
            3 => einteilung.Feinpunkte(k),
            2 when hoechstes > 1 => Math.Clamp(2 * Vorrang * Vorgabengewichte[i] / hoechstes, 2 * Vorrang / 5, 2 * Vorrang),
            _ => pflicht,
        })];
        Lasten = [.. Kriterien.Select((k, i) => einteilung.Gerecht && i != ZeileWiederholt ? Gerechtigkeit.Last(k, einteilung.Meinl) : 0)];
        if (einteilung.Meinl == Meinlwerte.Mindestabstand && Array.IndexOf(Kriterien, Kostenkriterium.DreiTageAbstand) is >= 0 and int enge && Raenge[enge] == 3
            && grenzen?.ContainsKey(Kostenkriterium.DreiTageAbstand) != true)
        {
            // Je enger, desto teurer, genau wie bei Meinl (Peter, 27.12.2026: Seine Punkte wurden im Lauf manchmal wieder schlechter).
            EngeNachTagen = true;
        }

        Gerecht = einteilung.Gerecht;
        WieMeinl = einteilung.WieMeinl;
        Grenzgruppen = [.. Enumerable.Repeat(-1, Kriterien.Length)];
        Grenzen = grenzen is null ? [] : GrenzenBilden(grenzen, einteilung);
        if (Stufeneinteilung.Beruecksichtigt(Kostenkriterium.VereinsinterneSpieleAmAnfang, optionen) && optionen.VereinsinterneSpieleAmAnfang != Gewichtung.NichtBeruecksichtigen)
        {
            bool vorDerPflicht = zuerst?.Contains(Kostenkriterium.VereinsinterneSpieleAmAnfang) == true;
            RangVereinsintern = vorDerPflicht ? VorDerPflicht : Rang(Kostenkriterium.VereinsinterneSpieleAmAnfang, einteilung, vorgaben);
            GewichtVereinsintern = RangVereinsintern switch
            {
                VorDerPflicht => 3 * pflicht,
                3 => Stufeneinteilung.Verstossgewicht,
                _ => pflicht,
            };
        }
    }

    /// <summary>Holt die Kriterien, die je Mannschaft zählen, in der Reihenfolge der Rechnung.</summary>
    public Kostenkriterium[] Kriterien { get; }

    /// <summary>Holt die Stelle in <see cref="Kriterien"/>, die nur Verstöße nach dem ersten einer Mannschaft zählt (<see cref="Stufeneinteilung.Wiederholungsgewicht"/>), sonst −1.</summary>
    public int ZeileWiederholt { get; } = -1;

    /// <summary>Holt je Kriterium sein Gewicht.</summary>
    public int[] Gewichte { get; }

    /// <summary>Holt je Kriterium, wie viel ein Verstoß unter den Vorgaben zählt (<see cref="Stufeneinteilung.Vorgabengewicht"/>), sonst 1.</summary>
    public int[] Vorgabengewichte { get; }

    /// <summary>Holt je Kriterium, was ein Verstoß zur Last einer Mannschaft beiträgt (<see cref="Gerechtigkeit.Last"/>), sonst 0.</summary>
    public int[] Lasten { get; }

    /// <summary>
    /// Holt die Grenzen für den ganzen Plan: höchstens so viele Verstöße. Was darüber liegt, zählt bei der Pflicht vor ihr (beim
    /// Nachoptimieren wird sie nicht schlechter), sonst mit ihr, also vor allen Wünschen.
    /// </summary>
    public IReadOnlyList<(int Hoechstens, bool Pflicht)> Grenzen { get; }

    /// <summary>Holt je Kriterium die Nummer seiner Grenze, −1 = keine.</summary>
    public int[] Grenzgruppen { get; }

    /// <summary>Holt einen Wert, der angibt, ob zu enge Spiele nach ihren Tagen zählen (<see cref="KernPlan.DichteTage"/>) statt jedes gleich.</summary>
    public bool EngeNachTagen { get; }

    /// <summary>Holt einen Wert, der angibt, ob eine gleichmäßige Verteilung auf die Mannschaften zählt.</summary>
    public bool Gerecht { get; }

    /// <summary>Holt einen Wert, der angibt, ob nach den Preisen des Meinl-Generators gewertet wird (<see cref="Meinlwertung"/>).</summary>
    public bool WieMeinl { get; }

    /// <summary>Holt je Kriterium seinen Rang: 0 Pflicht, 1 Wünsche, 2 Vorgaben, 3 Feinschliff, 4 vor der Pflicht.</summary>
    public int[] Raenge { get; }

    /// <summary>Holt den Rang der vereinsinternen Spiele am Anfang.</summary>
    public int RangVereinsintern { get; }

    /// <summary>Holt das Gewicht der vereinsinternen Spiele am Anfang, 0 = zählt nicht.</summary>
    public int GewichtVereinsintern { get; }

    /// <summary>
    /// Was ein Verstoß unterwegs wiegt (31.12.2026): Verstöße, die kaum ein Zug behebt, wiegen mehr, billige bleiben. Der beste Plan wird
    /// weiter streng nach den Rängen gewählt.
    /// </summary>
    /// <param name="zeile">Die Zeile in <see cref="Kriterien"/>; ohne Kriterium die Pflicht.</param>
    /// <returns>Das Gewicht.</returns>
    public int Unterwegs(int zeile = -1)
    {
        if (!WieMeinl)
        {
            if (zeile < 0)
            {
                return StrengerUnterwegs * (Vorgabengewichte.Max() > 1 ? VorrangMitVorgaben : Vorrang);
            }

            return (Raenge[zeile] == 3 ? 1 : StrengerUnterwegs) * Gewichte[zeile];
        }

        if (zeile < 0)
        {
            return PflichtWieMeinl;
        }

        return Kriterien[zeile] switch
        {
            Kostenkriterium.Heimkoppel => 2000,
            Kostenkriterium.Auswaertskoppel when Raenge[zeile] == 3 => 1000,
            Kostenkriterium.WechselSerie when Raenge[zeile] == 3 => 700,
            Kostenkriterium.UngleichHeimAuswaerts when Raenge[zeile] == 3 => 400,
            _ => Raenge[zeile] == 3 ? Gewichte[zeile] : PflichtWieMeinl,
        };
    }

    private static int Rang(Kostenkriterium k, Stufeneinteilung einteilung, IReadOnlyCollection<Kostenkriterium> vorgaben) => einteilung.StufeVon(k) switch
    {
        Stufe.A => 0,
        Stufe.B => 1,
        _ => vorgaben.Contains(k) ? 2 : 3,
    };

    private List<(int Hoechstens, bool Pflicht)> GrenzenBilden(IReadOnlyDictionary<Kostenkriterium, int> grenzen, Stufeneinteilung einteilung)
    {
        var liste = new List<(int Hoechstens, bool Pflicht)>();
        int ohne = -1;
        for (int i = 0; i < Kriterien.Length; i++)
        {
            if (i == ZeileWiederholt || !grenzen.TryGetValue(Kriterien[i], out int g))
            {
                continue;
            }

            // Was gar nicht vorkommen darf, zählt zusammen.
            bool pflicht = einteilung.StufeVon(Kriterien[i]) == Stufe.A;
            if (pflicht && g == 0 && ohne >= 0)
            {
                Grenzgruppen[i] = ohne;
                continue;
            }

            if (liste.Count == HoechstensGrenzen)
            {
                liste[^1] = (liste[^1].Hoechstens + g, liste[^1].Pflicht && pflicht);
            }
            else
            {
                liste.Add((g, pflicht));
                ohne = pflicht && g == 0 ? liste.Count - 1 : ohne;
            }

            Grenzgruppen[i] = liste.Count - 1;
        }

        return liste;
    }
}
