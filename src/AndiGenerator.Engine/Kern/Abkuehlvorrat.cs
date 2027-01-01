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
/// <param name="pflicht">Was ein Verstoß gegen die Pflicht unterwegs wiegt; daran misst sich die Temperatur.</param>
/// <param name="kuehl">Ob die Ketten kühl beginnen, weil es außer der Pflicht nichts Teures gibt (Wertung wie Meinl ohne Koppeln).</param>
internal sealed class Abkuehlvorrat(int[] leer, Random zufall, int pflicht, bool kuehl = false)
{
    /// <summary>So viele Pläne bleiben im Vorrat.</summary>
    private const int Groesse = 8;

    /// <summary>
    /// Die Temperaturen, zwischen denen sich entscheidet, wie gut ein Plan wird, gemessen am Gewicht der Pflicht (31.12.2026): Darüber ist
    /// noch nichts fest, darunter ändert sich fast nichts mehr. Dort bleibt eine Kette am längsten.
    /// </summary>
    private const double Heiss = 0.4;

    private const double Mitte = 0.11;

    /// <summary>Die niedrigste Temperatur am Anfang von einem guten Plan aus: Es ändern sich nur noch Wechsel, Pausen und Abstände.</summary>
    private const double Feinschliff = 6;

    /// <summary>
    /// Dieselben Temperaturen in Klassen, in denen sich nur Wechsel, Pausen und Abstände unterscheiden, in Tagen zu langer Pause (31.12.2026,
    /// gemessen an sechs Klassen): Darüber schmilzt der ganze Plan, und die Zeit dort ist verloren.
    /// </summary>
    private const double KuehlHeiss = 20;

    private const double KuehlMitte = 4;

    /// <summary>So warm wird dort ein guter Plan höchstens wieder; mehr macht ihn nur schlechter.</summary>
    private const double KuehlFeinschliff = 13;

    /// <summary>So viele Züge macht eine Kette (31.12.2026, gemessen an drei Klassen): Längere werden kaum besser als mehrere.</summary>
    private const long Zuege = 5_000_000;

    /// <summary>Die ersten Ketten sind viel kürzer, damit nach ein paar Sekunden ein brauchbarer Plan da ist.</summary>
    private const long ErsteZuege = 1_000_000;

    /// <summary>Von einem guten Plan aus geht es schneller.</summary>
    private const long ZuegeVomBesten = 2_000_000;

    /// <summary>
    /// So viel mehr wiegen Pflicht und Wünsche, wenn nur der Löser sie so gut erfüllt: Die Suche verlöre sie sonst wieder.
    /// </summary>
    private const double Streng = 2.5;

    private readonly List<Eintrag> plaene = [];
    private long selbstErreicht = long.MaxValue;
    private int begonnen;
    private int vonVornFertig;

    /// <summary>Holt den Rangwert des besten Plans.</summary>
    public long Bester => plaene.Count == 0 ? long.MaxValue : plaene[0].Wert;

    /// <summary>Holt den besten Plan, oder <c>null</c>.</summary>
    public int[]? BesterPlan => plaene.Count == 0 ? null : plaene[0].Plan;

    /// <summary>
    /// Womit die Suche einen Plan des Lösers glättet, der nur beim Teuren gut ist: so kühl, dass Koppeln und lange Serien bleiben, wie sie sind,
    /// und Pausen, Wechsel und enge Spiele sich noch ordnen.
    /// </summary>
    /// <param name="plan">Der Plan.</param>
    /// <returns>Der Plan, die Temperaturen am Anfang und in der Mitte, die Züge, die Strenge und kein Eintrag im Vorrat.</returns>
    public static (int[] Start, double Heiss, double Mitte, long Zuege, double Strenge, Eintrag? Von) Glaetten(int[] plan) => (plan, KuehlHeiss, KuehlMitte, ZuegeVomBesten, 1, null);

    /// <summary>
    /// Wählt den nächsten Anfang: zuerst je Faden ein leerer Plan, dann abwechselnd ein leerer und einer der besten, etwas erwärmt. Wer oft
    /// ohne Erfolg dran war, kommt seltener dran.
    /// </summary>
    /// <param name="faeden">So viele Fäden rechnen.</param>
    /// <returns>Der Plan, die Temperaturen am Anfang und in der Mitte, die Züge, die Strenge und der Eintrag im Vorrat (<c>null</c> = von vorn).</returns>
    public (int[] Start, double Heiss, double Mitte, long Zuege, double Strenge, Eintrag? Von) Naechster(int faeden)
    {
        begonnen++;

        // Schafft nur der Löser Pflicht und Wünsche so gut, lohnt der Anfang von vorn nach ein paar Versuchen kaum noch.
        bool nurLoeser = plaene.Count > 0 && Abkuehlkette.Vorrang(Bester) < selbstErreicht;
        double heiss = kuehl ? KuehlHeiss : Heiss * pflicht;
        double mitte = kuehl ? KuehlMitte : Mitte * pflicht;
        if (begonnen <= faeden)
        {
            return (leer, heiss, mitte, ErsteZuege, 1, null);
        }

        // Kommt der beste Plan vom Löser und ist geglättet, erreicht die Suche seine Koppeln von allein nicht mehr: Dann geht es vor allem
        // kühl von ihm aus weiter.
        bool geglaettet = plaene.Count > 0 && plaene[0].VomLoeser;
        double strenge = nurLoeser ? Streng : 1;
        if (plaene.Count == 0 || zufall.NextDouble() < (geglaettet || (nurLoeser && vonVornFertig >= 4 * faeden) ? 0.2 : 0.5))
        {
            return (leer, heiss, mitte, Zuege, strenge, null);
        }

        long vorrang = Abkuehlkette.Vorrang(Bester);
        geglaettet &= zufall.NextDouble() < 0.8;
        Eintrag von = plaene.Where(p => Abkuehlkette.Vorrang(p.Wert) == vorrang && (p.VomLoeser || !geglaettet)).Select((p, i) => (Plan: p, Rang: i + p.Versuche + zufall.NextDouble())).MinBy(p => p.Rang).Plan;
        von.Versuche++;

        // Schafft auch die Pflicht nur der Löser, geht es halb kühl, halb streng und wärmer weiter.
        if (nurLoeser && !(geglaettet && zufall.Next(2) == 0))
        {
            double streng = pflicht * Zwischen(0.08, 0.3);
            return (von.Plan, streng, streng / 3, ZuegeVomBesten, strenge, von);
        }

        // Mal kühl für den Feinschliff (in leichten Klassen das Einzige, was noch fehlt), mal warm, um aus einer Gegend herauszukommen; gleichmäßig
        // abkühlen.
        double temperatur = kuehl || geglaettet ? Zwischen(KuehlMitte, KuehlFeinschliff) : Zwischen(Feinschliff, pflicht * 0.2);
        return (von.Plan, temperatur, temperatur * Math.Pow(Abkuehlsuche.Kalt / temperatur, Abkuehlsuche.Langsam), ZuegeVomBesten, strenge, von);
    }

    /// <summary>Beginnt gleich mit den Plänen im Vorrat statt zuerst auf jedem Faden mit einem leeren.</summary>
    /// <param name="faeden">So viele Fäden rechnen.</param>
    public void MitPlaenenBeginnen(int faeden) => begonnen = faeden;

    /// <summary>Nimmt einen Plan auf, wenn er gut genug ist; ein ähnlicher schlechterer fällt weg.</summary>
    /// <param name="plan">Der Plan (wird kopiert).</param>
    /// <param name="wert">Sein Rangwert.</param>
    /// <param name="vonVorn">Ob ihn die Suche von einem leeren Plan aus fand.</param>
    /// <param name="vomLoeser">Ob er aus einem geglätteten Plan des Lösers entstand.</param>
    public void Aufnehmen(int[] plan, long wert, bool vonVorn, bool vomLoeser = false)
    {
        if (vonVorn)
        {
            vonVornFertig++;
            selbstErreicht = Math.Min(selbstErreicht, Abkuehlkette.Vorrang(wert));
        }

        List<Eintrag> aehnlich = [.. plaene.Where(p => Verschieden(p.Plan, plan) <= plan.Length / 10)];
        if (aehnlich.Exists(p => p.Wert <= wert) || (plaene.Count == Groesse && plaene[^1].Wert <= wert))
        {
            return;
        }

        plaene.RemoveAll(aehnlich.Contains);
        plaene.Add(new Eintrag((int[])plan.Clone(), wert, vomLoeser));
        plaene.Sort((a, b) => a.Wert.CompareTo(b.Wert));
        if (plaene.Count > Groesse)
        {
            plaene.RemoveAt(Groesse);
        }
    }

    private static int Verschieden(int[] a, int[] b)
    {
        int anzahl = 0;
        for (int s = 0; s < a.Length; s++)
        {
            anzahl += a[s] == b[s] ? 0 : 1;
        }

        return anzahl;
    }

    /// <summary>Eine zufällige Temperatur zwischen zwei anderen, im Verhältnis gleichmäßig.</summary>
    private double Zwischen(double kuehl, double warm) => kuehl * Math.Pow(warm / kuehl, zufall.NextDouble());

    /// <summary>Ein Plan im Vorrat.</summary>
    /// <param name="plan">Der Plan.</param>
    /// <param name="wert">Sein Rangwert.</param>
    /// <param name="vomLoeser">Ob er aus einem geglätteten Plan des Lösers entstand.</param>
    internal sealed class Eintrag(int[] plan, long wert, bool vomLoeser)
    {
        /// <summary>Holt den Plan.</summary>
        public int[] Plan { get; } = plan;

        /// <summary>Holt den Rangwert.</summary>
        public long Wert { get; } = wert;

        /// <summary>Holt einen Wert, der angibt, ob er aus einem geglätteten Plan des Lösers entstand.</summary>
        public bool VomLoeser { get; } = vomLoeser;

        /// <summary>Holt oder setzt, wie oft eine Kette von ihm aus begann.</summary>
        public int Versuche { get; set; }
    }
}
