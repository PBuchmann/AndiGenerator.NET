// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Kern;

/// <summary>
/// Die besten Pläne der <see cref="Abkuehlsuche"/>, die sich deutlich unterscheiden, und die Wahl, womit die nächste Kette beginnt. Der
/// Aufrufer sperrt.
/// </summary>
/// <param name="leer">Der leere Plan.</param>
/// <param name="zufall">Die Zufallszahlen.</param>
/// <param name="wieMeinl">Ob nach den Preisen des Meinl-Generators gewertet wird.</param>
/// <param name="koppeln">Ob es Koppeln gibt.</param>
internal sealed class Abkuehlvorrat(Loesung leer, Random zufall, bool wieMeinl, bool koppeln)
{
    /// <summary>So viele Pläne bleiben im Vorrat.</summary>
    private const int Groesse = 8;

    /// <summary>
    /// So viel mehr wiegen Verstöße bei Pflicht und Wünschen von einem Plan aus, den nur der Löser findet: Er verlöre sie sonst wieder.
    /// </summary>
    private const double Streng = 5;

    /// <summary>Temperatur am Anfang von einem leeren Plan aus, in Tagen zu langer Pause.</summary>
    private const double Heiss = 7;

    /// <summary>Dasselbe, wo es Koppeln gibt (29.12.2026): Mit 7 fror die Suche dort mit doppelt so vielen Verstößen gegen die Pflicht ein.</summary>
    private const double HeissMitKoppeln = 30;

    /// <summary>Dasselbe nach der Wertung des Meinl-Generators, wo die Verstöße viel mehr wiegen.</summary>
    private const double HeissWieMeinl = 100;

    /// <summary>So warm beginnt es nach der Wertung des Meinl-Generators höchstens von einem Plan aus, den nur der Löser findet.</summary>
    private const double WarmWieMeinl = 400;

    private readonly double heiss = (wieMeinl, koppeln) switch
    {
        _ when !Abkuehlsuche.IstNeu(wieMeinl) => Heiss,
        (true, _) => HeissWieMeinl,
        (_, true) => HeissMitKoppeln,
        _ => Heiss,
    };

    private readonly List<Eintrag> plaene = [];
    private long selbstErreicht = long.MaxValue;
    private int begonnen;
    private int vonVornFertig;

    /// <summary>Holt den Rangwert des besten Plans.</summary>
    public long Bester => plaene.Count == 0 ? long.MaxValue : plaene[0].Wert;

    /// <summary>
    /// Wählt den nächsten Anfang: zuerst je Faden ein leerer Plan, dann abwechselnd ein leerer und einer der besten, etwas erwärmt. Wer oft
    /// ohne Erfolg dran war, kommt seltener dran.
    /// </summary>
    /// <param name="faeden">So viele Fäden rechnen.</param>
    /// <returns>Der Plan, seine Temperatur, die Strenge und der Eintrag im Vorrat (<c>null</c> = von vorn).</returns>
    public (Loesung Start, double Temperatur, double Strenge, Eintrag? Von) Naechster(int faeden)
    {
        begonnen++;

        // Schafft nur der Löser Pflicht und Wünsche so gut, lohnt der Anfang von vorn nach ein paar Versuchen kaum noch.
        bool nurLoeser = plaene.Count > 0 && Abkuehlkette.Vorrang(Bester) < selbstErreicht;
        if (plaene.Count == 0 || begonnen <= faeden || zufall.Next(nurLoeser && vonVornFertig >= 4 ? 5 : 2) == 0)
        {
            return (leer, heiss, 1, null);
        }

        long vorrang = Abkuehlkette.Vorrang(Bester);
        Eintrag von = plaene.Where(p => Abkuehlkette.Vorrang(p.Wert) == vorrang).Select((p, i) => (Plan: p, Rang: i + p.Versuche + zufall.NextDouble())).MinBy(p => p.Rang).Plan;
        von.Versuche++;
        double warm = 3.5 + (zufall.NextDouble() * 1.5);
        if (nurLoeser && wieMeinl && Abkuehlsuche.IstNeu(wieMeinl))
        {
            // Etwas erwärmt kommt sie von so einem Plan nicht weg; wie warm es sein muss, hängt von der Klasse ab.
            warm *= Math.Pow(WarmWieMeinl / warm, zufall.NextDouble());
        }

        return (von.Plan, warm, nurLoeser ? Streng : 1, von);
    }

    /// <summary>Nimmt einen Plan auf, wenn er gut genug ist; ein ähnlicher schlechterer fällt weg.</summary>
    /// <param name="plan">Der Plan (wird kopiert).</param>
    /// <param name="wert">Sein Rangwert.</param>
    /// <param name="vonVorn">Ob ihn die Suche von einem leeren Plan aus fand.</param>
    public void Aufnehmen(Loesung plan, long wert, bool vonVorn)
    {
        if (vonVorn)
        {
            vonVornFertig++;
            selbstErreicht = Math.Min(selbstErreicht, Abkuehlkette.Vorrang(wert));
        }

        List<Eintrag> aehnlich = [.. plaene.Where(p => Verschieden(p.Plan, plan) <= plan.Wunsch.Length / 10)];
        if (aehnlich.Exists(p => p.Wert <= wert) || (plaene.Count == Groesse && plaene[^1].Wert <= wert))
        {
            return;
        }

        plaene.RemoveAll(aehnlich.Contains);
        plaene.Add(new Eintrag(plan.Kopie(), wert));
        plaene.Sort((a, b) => a.Wert.CompareTo(b.Wert));
        if (plaene.Count > Groesse)
        {
            plaene.RemoveAt(Groesse);
        }
    }

    private static int Verschieden(Loesung a, Loesung b)
    {
        int anzahl = 0;
        for (int s = 0; s < a.Wunsch.Length; s++)
        {
            anzahl += a.Wunsch[s] == b.Wunsch[s] ? 0 : 1;
        }

        return anzahl;
    }

    /// <summary>Ein Plan im Vorrat.</summary>
    /// <param name="plan">Der Plan.</param>
    /// <param name="wert">Sein Rangwert.</param>
    internal sealed class Eintrag(Loesung plan, long wert)
    {
        /// <summary>Holt den Plan.</summary>
        public Loesung Plan { get; } = plan;

        /// <summary>Holt den Rangwert.</summary>
        public long Wert { get; } = wert;

        /// <summary>Holt oder setzt, wie oft eine Kette von ihm aus begann.</summary>
        public int Versuche { get; set; }
    }
}
