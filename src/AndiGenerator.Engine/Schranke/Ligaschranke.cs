// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Globalization;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Turniere;
using Nachbarspiel = AndiGenerator.Engine.Kern.Nachbarspiel;

namespace AndiGenerator.Engine.Schranke;

/// <summary>
/// Untere Schranke für die Stufe A (MIGRATIONSPLAN O7, Schritt 1; nicht im Original): Ein ganzzahliges Modell, in dem jedes
/// Spiel einen Wunschtermin seiner Heimmannschaft bekommt, wird nacheinander nach den Kriterien der Stufe A (Rangfolge E14)
/// minimiert. Das Modell ist eine <b>Lockerung</b> des echten Problems: Es lässt alles zu, was ein gültiger Plan darf (und etwas
/// mehr, z. B. Zweitzeiten von Koppelterminen ohne Partner), und zählt von jedem Verstoß höchstens so viel, wie die
/// Kostenfunktion sicher zählt (z. B. bei parallelen Spielen nur die direkten Fälle, nicht die weitergereichten). Darum hat
/// jeder gültige Plan mindestens die berechnete Zahl an Verstößen – ist sie 0, sagt die Schranke nichts.
/// </summary>
public sealed partial class Ligaschranke
{
    /// <summary>Zeitgrenze je Stufe der Kette in Oberfläche und Kommandozeile (auf den Referenzstaffeln reichen 0,1–10 s).</summary>
    public static readonly TimeSpan StandardZeitJeStufe = TimeSpan.FromSeconds(20);

    /// <summary>Ab so vielen logischen Prozessoren rechnet die Summe B früh mit (sie braucht einen Kern mehr).</summary>
    private const int FruehAb = 8;

    /// <summary>Ab so vielen Prozessoren rechnen die Grenzen der Ziele für sich allein neben den übrigen, sonst vorher.</summary>
    private const int ZweiGrenzlaeufeAb = 8;

    /// <summary>Höchstens so oft geht ein besserer Plan mitten in einem Schritt hinaus.</summary>
    private static readonly TimeSpan Meldeabstand = TimeSpan.FromSeconds(2);

    /// <summary>Höchste Zeit für die Vorprüfung, ob die Pflicht ohne Verstoß möglich ist.</summary>
    private static readonly TimeSpan NullprobeZeit = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Kriterien, deren Zeilen erst nach Stufe A ins Modell kommen, wenn sie in B stehen (sie würden Stufe A für HiGHS
    /// verlangsamen, obwohl sie dort nicht zählen): der Mindestabstand (Wunsch bei DTTB und TTVWH, 22.12.2026). In der Verbandsliga
    /// Süd-West stand der erste gute Plan mit ihm erst nach über anderthalb Minuten statt nach einer halben.
    /// </summary>
    private static readonly Kostenkriterium[] SpaeteKriterien = [Kostenkriterium.DreiTageAbstand];

    private static readonly double Hallenfenster = DelphiDatum.EncodeTime(1, 29);
    private static readonly double Parallelfenster = DelphiDatum.EncodeTime(3, 59);

    private readonly KernDefinition d;

    /// <summary>Ob zu enge Spiele nach ihren Tagen zählen (<see cref="Meinlwertung.DichterAbstand"/>) statt jedes gleich.</summary>
    private readonly bool engeNachTagen;
    private readonly Ganzzahlmodell modell = new();

    /// <summary>Spalte, Spiel und Wunschtermin je Termin-Entscheidung („Spiel s am Wunschtermin w“).</summary>
    private readonly List<(int Spalte, int Spiel, int Wunsch)> termine = [];

    /// <summary>Termin-Entscheidungen (Index in <see cref="termine"/>) je Mannschaft, als Heim- oder Gastmannschaft.</summary>
    private readonly List<int>[] jeMannschaft;

    /// <summary>Termin-Entscheidungen je Wunschtermin.</summary>
    private readonly Dictionary<int, List<int>> jeWunsch = [];

    /// <summary>
    /// Spalte „ohne Termin“ mit dem Spiel, für das sie steht: je Spiel, bei einer Halbrunde je Paarung (die Richtung ist
    /// dort frei, es findet nur eines der beiden Spiele statt).
    /// </summary>
    private readonly List<(int Spalte, int Spiel)> ohneTermin = [];

    private readonly List<string> hinweise = [];

    /// <summary>Gekoppelte Paare je Mannschaft (siehe <see cref="KoppelPaare"/>).</summary>
    private readonly Dictionary<int, List<(int Spalte, int Tag1, int Tag2)>> koppelPaare = [];

    /// <summary>Die Spalten der gekoppelten Paare aus zwei Heimspielen (die übrigen sind Auswärtskoppel).</summary>
    private readonly HashSet<int> heimPaare = [];

    /// <summary>Feste Spiele außerhalb der geplanten Runde (nur Rückrunde: die Vorrunde aus dem bestehenden Plan).</summary>
    private readonly FesterTermin[] feste;

    /// <summary>Die Ziele des Wechsels im Fenster und der langen Serien (einmal je Modell gebaut, sie teilen die Wochenspalten).</summary>
    private (List<(int Spalte, double Faktor)> Fenster, List<(int Spalte, double Faktor)> Serie)? strengeZiele;

    /// <summary>Lange Serien nach der Zählung des Meinl-Generators beim „Besten Plan“ (<see cref="KernDefinition.SerieWieMeinl"/>).</summary>
    private List<(int Spalte, double Faktor)>? serieWieMeinl;

    /// <summary>Bricht die Rechnung ab (auch mitten in einem Lauf von HiGHS), oder <c>null</c>.</summary>
    private Func<bool>? aufhoeren;

    /// <summary>
    /// Die genauen Formen (Spieltage, Abstand Heim/Auswärts, Setzliste) zählen nur Spiele mit Termin: Für eine Schranke gelten sie
    /// erst, wenn die Spiele ohne Termin (A1) auf 0 festgehalten sind.
    /// </summary>
    private bool genauMoeglich = true;

    /// <summary>Liefert den besten Plan der Generierung als Startlösung (vor jeder Stufe neu gefragt), oder <c>null</c>.</summary>
    private Func<IReadOnlyList<Spiel>?>? startplan;

    /// <summary>Zeitgrenze nach Fortschritt für die Schritte von A und B (statt der festen je Stufe), oder <c>null</c>.</summary>
    private Laufzeitregel? laufzeit;

    /// <summary>Schnelle Schranke (einfacher Modus, <see cref="Schnell"/>): nur die Kette A → B, danach die Proben in C.</summary>
    private bool schnell;

    /// <summary>Mit den Varianten (B-Varianten und „A und B zusammen“); ohne sie rechnet die Kette nur A1, die Summen und die Kriterien einzeln.</summary>
    private bool mitVarianten = true;

    /// <summary>
    /// Versuch: Gedächtnis über Rechnungen und Einteilungen hinweg (<see cref="Schrankenvorrat"/>) und die Szenarien „A + Kriterium“;
    /// <c>null</c> = wie bisher.
    /// </summary>
    private Schrankenvorrat? vorrat;

    /// <summary>Gruppen von Kriterien der Stufe C, die ein Löser mit mehreren Fäden nach A und B der Reihe nach senkt, oder <c>null</c>.</summary>
    private IReadOnlyList<IReadOnlyList<Kostenkriterium>>? gruppenDanach;
    private IReadOnlyCollection<Kostenkriterium>? zuerst;
    private IReadOnlyDictionary<Kostenkriterium, int>? hoechstzahlen;

    /// <summary>Ab wann die Gruppen nach der ersten beginnen, oder <c>null</c> für sofort.</summary>
    private Func<bool>? feinschliffBeginnt;

    /// <summary>Was frühere Läufe bewiesen haben, oder <c>null</c>.</summary>
    private Grenzgedaechtnis? gedaechtnis;

    /// <summary>Ob der Plan der Generierung bei der ersten Gruppe die bewiesene Grenze erreicht, oder <c>null</c>.</summary>
    private Func<bool>? amZiel;

    /// <summary>Für CP-SAT: der strenge Wechsel in der straffen Form (<see cref="StrafferWechsel"/>).</summary>
    private bool straff;

    /// <summary>Mit Stufe C und Feinschliff nach der Kette; ohne sie endet die Rechnung nach der Summe B.</summary>
    private bool mitStufeC = true;

    private Ligaschranke(KernDefinition d)
    {
        this.d = d;
        engeNachTagen = d.Meinl == Meinlwerte.Mindestabstand;
        feste = d.Rundenplanung == Rundenplanung.NurRueckrunde
            ? d.Bestehend.Where(f => f.Datum != 0.0 && !d.IstInZuPlanenderRunde(f.Datum)).ToArray()
            : [];
        jeMannschaft = Enumerable.Range(0, d.N).Select(_ => new List<int>()).ToArray();
        Grundmodell();
    }

    /// <summary>Holt, ob es „zusammen mit“ oder „im Wechsel mit“ gibt.</summary>
    private bool HatVereinswuensche => Array.Exists([.. d.ZusammenTage, .. d.WechselTage, .. d.ZusammenTeams, .. d.WechselTeams], w => w.Length > 0);

    /// <summary>
    /// Berechnet die untere Schranke für eine Staffel: A1, die Summe der Stufe A, die der Stufe B, je Kriterium der Wert allein und
    /// – bei bewiesener Kette – die Stufe C mit dem Feinschliff; dazu den besten Plan des Modells.
    /// </summary>
    /// <param name="staffel">Die Staffel (ein bestehender Plan wird ignoriert).</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="loeser">Der Löser (HiGHS).</param>
    /// <param name="zeitJeStufe">
    /// Zeitgrenze je Stufe der Kette A → B (ist eine Stufe bewiesen, geht es sofort weiter) und der Werte „allein“.
    /// </param>
    /// <param name="einteilung">
    /// Rangfolge der Kriterien (Stufe A in dieser Reihenfolge); <c>null</c> = <see cref="Stufeneinteilung.Standard"/>. Kriterien
    /// der Stufe A, die das Modell nicht kennt, werden übersprungen (die Schranke der übrigen bleibt gültig).
    /// </param>
    /// <param name="fortschritt">Meldet, woran gerade gerechnet wird, mit dem bisher besten Plan; oder <c>null</c>.</param>
    /// <param name="zeitStufeC">
    /// Zeitgrenze für die Stufe C und den Feinschliff (sie nutzen sie meist ganz aus); <c>null</c> = <paramref name="zeitJeStufe"/>.
    /// </param>
    /// <param name="aufhoeren">Bricht die Rechnung ab (auch mitten in einem Lauf von HiGHS), oder <c>null</c>.</param>
    /// <param name="startplan">
    /// Liefert den besten Plan der Generierung (vor jeder Stufe neu gefragt), oder <c>null</c>. Hält er die festgehaltenen Stufen
    /// ein, beginnt HiGHS mit ihm: Das Ergebnis ist dann nie schlechter, und erreicht er die Schranke, ist die Stufe sofort
    /// bewiesen.
    /// </param>
    /// <param name="laufzeit">
    /// Zeitgrenze nach Fortschritt für die Schritte von A und B (A1, die Kriterien einzeln, die Summen, die B-Varianten, A und B
    /// zusammen): mindestens, solange es vorangeht, höchstens; <c>null</c> = fest <paramref name="zeitJeStufe"/>. Stufe C und
    /// Feinschliff bleiben bei ihrer festen Zeit.
    /// </param>
    /// <param name="mitVarianten">Mit den Varianten (B-Varianten und „A und B zusammen“); ohne sie nur A1, die Summen und die Kriterien einzeln.</param>
    /// <param name="vorrat">
    /// Versuch: Gedächtnis für diese Staffel (<see cref="Schrankenvorrat"/>) – bekannte Rechnungen werden übernommen statt neu
    /// gerechnet, und neben Stufe A rechnen die Szenarien „A + Kriterium“ (<see cref="Schrankenbericht.Szenarien"/>); <c>null</c> = wie
    /// bisher.
    /// </param>
    /// <param name="mitStufeC">Mit Stufe C und Feinschliff; <c>false</c> = Ende nach der Summe B (Vergleich der Szenarien).</param>
    /// <param name="danach">
    /// Nur mit einem Löser mit mehreren Fäden: Gruppen von Kriterien der Stufe C, die er nach A und B der Reihe nach senkt (die
    /// früheren festgehalten), z. B. den Wechsel bei festen Wünschen; <c>null</c> = Ende nach der Summe B.
    /// </param>
    /// <param name="zuerst">Kriterien der Pflicht, die vor den übrigen so niedrig wie möglich sein sollen, oder <c>null</c>.</param>
    /// <param name="feinschliffBeginnt">
    /// Erst wenn das <c>true</c> liefert, beginnt die letzte von mehreren Gruppen (<paramref name="danach"/>); <c>null</c> = sofort.
    /// </param>
    /// <param name="gedaechtnis">Merkt sich über mehrere Läufe, was bewiesen ist, oder <c>null</c>.</param>
    /// <param name="amZiel">
    /// Ob der Plan der Generierung bei der ersten Gruppe die zuletzt gemeldete Grenze (<see cref="Grenzart.Vorn"/>) erreicht; dann muss der
    /// Löser ihn nicht selbst noch finden. Oder <c>null</c>.
    /// </param>
    /// <param name="hoechstens">
    /// Je Kriterium höchstens so viele Verstöße (beim Nachoptimieren), nach der Pflicht und vor allem anderen; nur mit <paramref name="danach"/>.
    /// Oder <c>null</c>.
    /// </param>
    /// <returns>Der Bericht.</returns>
    public static Schrankenbericht Berechnen(Staffel staffel, Berechnungsoptionen optionen, ISchrankenloeser loeser, TimeSpan zeitJeStufe, Stufeneinteilung? einteilung = null, Action<Schrankenfortschritt>? fortschritt = null, TimeSpan? zeitStufeC = null, Func<bool>? aufhoeren = null, Func<IReadOnlyList<Spiel>?>? startplan = null, Laufzeitregel? laufzeit = null, bool mitVarianten = true, Schrankenvorrat? vorrat = null, bool mitStufeC = true, IReadOnlyList<IReadOnlyList<Kostenkriterium>>? danach = null, IReadOnlyCollection<Kostenkriterium>? zuerst = null, Func<bool>? feinschliffBeginnt = null, Grenzgedaechtnis? gedaechtnis = null, Func<bool>? amZiel = null, IReadOnlyDictionary<Kostenkriterium, int>? hoechstens = null)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(loeser);

        // Nur Rückrunde: Die Vorrunde des bestehenden Plans bleibt fest und bestimmt die Richtung der Rückspiele.
        RefPlan plan = RefPlan.Laden(optionen.Rundenplanung == Rundenplanung.NurRueckrunde ? staffel : staffel with { BestehenderSpielplan = [] }, optionen);
        var d = new KernDefinition(plan);
        if (Grund(d) is { } grund)
        {
            return new Schrankenbericht(0, 0, [], [grund], []);
        }

        return new Ligaschranke(d) { aufhoeren = aufhoeren, startplan = startplan, laufzeit = laufzeit, mitVarianten = mitVarianten, vorrat = vorrat, mitStufeC = mitStufeC, gruppenDanach = danach, zuerst = zuerst, feinschliffBeginnt = feinschliffBeginnt, gedaechtnis = gedaechtnis, amZiel = amZiel, hoechstzahlen = hoechstens, straff = loeser.Faeden > 1 }.Rechnen(loeser, zeitJeStufe, zeitStufeC ?? zeitJeStufe, (einteilung ?? Stufeneinteilung.Standard).Vervollstaendigt(), fortschritt ?? (_ => { }));
    }

    /// <summary>
    /// Die schnelle Schranke des einfachen Modus: nur die Kette A1 → Summe A → Summe B – die Kriterien einzeln und die
    /// B-Varianten rechnet sie mit (ohne sie fand HiGHS in der Verbandsoberliga B 10 bis 18 statt 8), gibt aber nur den Plan
    /// der Summe heraus; ohne „A und B zusammen“ und ohne Stufe C. Danach bei festgehaltenem A und B je Kriterium der Stufe C,
    /// das das Modell kennt, eine Probe: wie weit es sich allein senken lässt (gleichzeitig auf Kopien, je
    /// <paramref name="zeitJeProbe"/>; 0 = keine).
    /// </summary>
    /// <param name="staffel">Die Staffel (bei „nur Rückrunde“ mit der Vorrunde als bestehendem Plan).</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="loeser">Der Löser (HiGHS).</param>
    /// <param name="einteilung">Die Einteilung.</param>
    /// <param name="zeitJeProbe">Zeitgrenze je Probe.</param>
    /// <param name="fortschritt">Meldet die Schritte und Zwischenpläne (wie <see cref="Berechnen"/>), oder <c>null</c>.</param>
    /// <param name="aufhoeren">Bricht ab (auch mitten in einem Lauf von HiGHS), oder <c>null</c>.</param>
    /// <param name="startplan">Liefert den besten Plan der Suche als Startlösung, oder <c>null</c>.</param>
    /// <param name="laufzeit">Zeitgrenze nach Fortschritt für die Kette, oder <c>null</c> (fest 20 s je Schritt).</param>
    /// <returns>Der Bericht mit den <see cref="Schrankenbericht.Proben"/>.</returns>
    public static Schrankenbericht Schnell(Staffel staffel, Berechnungsoptionen optionen, ISchrankenloeser loeser, Stufeneinteilung einteilung, TimeSpan zeitJeProbe, Action<Schrankenfortschritt>? fortschritt = null, Func<bool>? aufhoeren = null, Func<IReadOnlyList<Spiel>?>? startplan = null, Laufzeitregel? laufzeit = null)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(loeser);
        ArgumentNullException.ThrowIfNull(einteilung);
        RefPlan plan = RefPlan.Laden(optionen.Rundenplanung == Rundenplanung.NurRueckrunde ? staffel : staffel with { BestehenderSpielplan = [] }, optionen);
        var d = new KernDefinition(plan);
        if (Grund(d) is { } grund)
        {
            return new Schrankenbericht(0, 0, [], [grund], []);
        }

        return new Ligaschranke(d) { aufhoeren = aufhoeren, startplan = startplan, laufzeit = laufzeit, schnell = true }.Rechnen(loeser, StandardZeitJeStufe, zeitJeProbe, einteilung.Vervollstaendigt(), fortschritt ?? (_ => { }));
    }

    /// <summary>
    /// Die Kriterien mit einer Anzahl von Verstößen, die das Modell für diese Staffel nicht kennt – sie fehlen in den Grenzen und
    /// Varianten aus HiGHS, und der Automodus kann sie nicht nach A oder B schieben. <c>null</c>, wenn es für die Staffel kein
    /// Modell gibt (dann fehlt HiGHS ganz, und die Einteilung ist frei).
    /// </summary>
    /// <param name="staffel">Die Staffel (bei „nur Rückrunde“ mit der Vorrunde als bestehendem Plan).</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <returns>Die unbekannten Kriterien (meist leer), oder <c>null</c>.</returns>
    public static IReadOnlyList<Kostenkriterium>? Unbekannt(Staffel staffel, Berechnungsoptionen optionen)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        RefPlan plan = RefPlan.Laden(optionen.Rundenplanung == Rundenplanung.NurRueckrunde ? staffel : staffel with { BestehenderSpielplan = [] }, optionen);
        var d = new KernDefinition(plan);
        return Grund(d) is null ? new Ligaschranke(d).Unbekannt() : null;
    }

    /// <summary>Wie <c>KernPlan.GueltigesAuswaertsKoppelDatum</c> für eine Art (ohne Prüfung der Gegner).</summary>
    private static bool KoppelDatumPasst(AuswaertsKoppelTyp art, double datum1, double datum2)
    {
        int abstand = Math.Abs(DelphiDatum.Trunc(datum1) - DelphiDatum.Trunc(datum2));
        return art switch
        {
            AuswaertsKoppelTyp.Keiner => false,
            AuswaertsKoppelTyp.GleicherTag => abstand == 0 && Math.Abs(datum1 - datum2) >= DelphiDatum.MinGameDistance,
            AuswaertsKoppelTyp.AndererTag => abstand == 1,
            _ => abstand <= 1 && Math.Abs(datum1 - datum2) >= DelphiDatum.MinGameDistance,
        };
    }

    /// <summary>Minimiert die Zielfunktion im Modell (mit den dort festgehaltenen Stufen).</summary>
    private static (int Schranke, int? Gefunden, double[]? Werte, bool Unloesbar) Minimieren(Ganzzahlmodell m, List<(int Spalte, double Faktor)> ziel, ISchrankenloeser loeser, TimeSpan zeit, double[]? start = null, Func<bool>? aufhoeren = null, Laufzeitregel? regel = null, Action<double[]>? zwischen = null, bool ohneWarten = false, Action<int>? grenze = null, Grenzgedaechtnis? gedaechtnis = null)
    {
        static int Ganz(double schranke) => double.IsFinite(schranke) ? Math.Max(0, (int)Math.Ceiling(schranke - 1e-6)) : 0;
        if (ziel.Count == 0)
        {
            return (0, 0, null, false);
        }

        // Was ein früherer Lauf für genau diese Aufgabe bewiesen hat, gilt gleich; ist der Startplan schon so gut, gibt es nichts zu rechnen.
        string schluessel = gedaechtnis is null ? string.Empty : m.Fingerabdruck(ziel);
        Grenzeintrag? bekannt = gedaechtnis?.Holen(schluessel);
        if (bekannt is not null)
        {
            grenze?.Invoke(bekannt.Wert);
            if (start is not null && start.Length == m.Spalten && Wert(ziel, start) <= bekannt.Wert + 0.5)
            {
                return (bekannt.Wert, bekannt.Wert, start, false);
            }
        }

        for (int c = 0; c < m.Spalten; c++)
        {
            m.Preis(c, 0);
        }

        foreach ((int c, double f) in ziel)
        {
            m.Preis(c, f);
        }

        // Höchstens so viele Rechnungen gleichzeitig, wie der Rechner trägt (Rechnerausstattung); abgebrochen beim Warten: nichts bewiesen.
        // Die vielen kurzen Rechnungen des Feinschliffs (ohneWarten) stellen sich nicht an: Hinter den langen der anderen Pläne warteten sie
        // bis zu 45 s, und „Wünsche zuerst“ blieb stehen (Peter, 23.12.2026). Je Plan läuft davon immer nur eine.
        if (!ohneWarten && !Highsauslastung.PlatzNehmen(aufhoeren))
        {
            return (0, null, null, false);
        }

        Highsauslastung.Beginnt(loeser.Faeden);
        var uhr = Stopwatch.StartNew();
        Schrankenloesung l;
        try
        {
            l = loeser.Loesen(m, zeit, start, aufhoeren, regel, zwischen, grenze is null ? null : schranke => grenze(Ganz(schranke)), bekannt?.Wert);
            if (l.Unloesbar && bekannt is not null)
            {
                // Dann stimmte die gemerkte Grenze nicht; ohne sie noch einmal.
                gedaechtnis!.Vergessen(schluessel);
                bekannt = null;
                l = loeser.Loesen(m, zeit, start, aufhoeren, regel, zwischen, grenze is null ? null : schranke => grenze(Ganz(schranke)));
            }
        }
        finally
        {
            Highsauslastung.Endet(loeser.Faeden);
            if (!ohneWarten)
            {
                Highsauslastung.Freigeben();
            }
        }

        int? gefunden = l.Werte is null ? null : (int)Math.Round(l.Wert);
        int bewiesen = Math.Max(Ganz(l.Schranke), bekannt?.Wert ?? 0);
        if (!l.Unloesbar)
        {
            gedaechtnis?.Merken(schluessel, bewiesen, gefunden, uhr.Elapsed);
        }

        return (bewiesen, gefunden, l.Werte, l.Unloesbar);
    }

    /// <summary>Die Laufzeitregel für Stufe A: mindestens 60 s, Ende erst nach 30 s ohne Fortschritt (höchstens wie die Regel).</summary>
    private static Laufzeitregel Geduldig(Laufzeitregel regel) => regel with
    {
        Mindestens = regel.Mindestens < TimeSpan.FromSeconds(60) ? TimeSpan.FromSeconds(60) : regel.Mindestens,
        Stillstand = regel.Stillstand < TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30) : regel.Stillstand,
    };

    /// <summary>Kriterien, deren genaue Form das Modell für HiGHS schwer macht (Stufe B rechnet erst ohne sie).</summary>
    private static bool Schwer(Kostenkriterium k) => k is Kostenkriterium.AbstandHeimAuswaerts or Kostenkriterium.Setzliste;

    /// <summary>
    /// Kriterien, ohne die Stufe B zuerst rechnet: die schweren und der Mindestabstand (22.12.2026). Mit ihm im Modell fand HiGHS von
    /// Anfang an kaum gute Pläne (Verbandsliga Süd-West: 26 offene Wünsche, möglich sind 13).
    /// </summary>
    private static bool SchwerInB(Kostenkriterium k) => Schwer(k) || k == Kostenkriterium.DreiTageAbstand;

    /// <summary>Die Kalenderwoche eines Tages (Montag bis Sonntag; Delphi-Tag 0 ist ein Samstag).</summary>
    private static int Woche(int tag) => (tag + 5) / 7;

    /// <summary>Ob ein Kriterium dieser Stufe erst nach Stufe A ins Modell kommt (siehe <see cref="SpaeteKriterien"/>).</summary>
    private static bool Spaet(string stufe, Kostenkriterium k) => stufe[0] == 'B' && SpaeteKriterien.Contains(k);

    /// <summary>Der Name eines Kriteriums in Bericht und Varianten.</summary>
    private static string Name(Kostenkriterium k) => k switch
    {
        Kostenkriterium.VereinsinterneSpieleAmAnfang => "Vereinsinterne Spiele am Anfang",
        Kostenkriterium.ParalleleSpiele => "Parallele Spiele",
        Kostenkriterium.Auswaertskoppel => "Auswärtskoppel",
        Kostenkriterium.Heimkoppel => "Heimkoppel unbedingt",
        Kostenkriterium.HeimkoppelWennMoeglich => "Heimkoppel wenn möglich",
        Kostenkriterium.SperrtermineViele => "Sperrtermine (viele)",
        Kostenkriterium.WechselSerie => "Lange Serien",
        _ => k.ToString(),
    };

    /// <summary>
    /// Löst mehrere Ziele gleichzeitig, jedes auf seiner Kopie des Modells (HiGHS rechnet je Lauf auf einem Kern). Die Kopie entsteht
    /// erst, wenn ihr Lauf beginnt (Peter, 15.12.2026: neun Kopien auf einmal hielten bei R07 rund 250 MB, obwohl nur zwei rechneten).
    /// </summary>
    private static (int Schranke, int? Gefunden, double[]? Werte, bool Unloesbar)[] Parallel(Func<int, Ganzzahlmodell> kopie, List<List<(int Spalte, double Faktor)>> ziele, ISchrankenloeser loeser, TimeSpan zeit, Func<bool>? aufhoeren = null, double[]? start = null, Laufzeitregel? regel = null)
    {
        var ergebnis = new (int Schranke, int? Gefunden, double[]? Werte, bool Unloesbar)[ziele.Count];
        var optionen = new ParallelOptions { MaxDegreeOfParallelism = Rechnerausstattung.HighsGleichzeitig };
        System.Threading.Tasks.Parallel.For(0, ziele.Count, optionen, i => ergebnis[i] = Minimieren(kopie(i), ziele[i], loeser, zeit, start, aufhoeren, regel));
        return ergebnis;
    }

    private static List<(int Spalte, double Faktor)> Zusammenfassen(IEnumerable<(int Spalte, double Faktor)> eintraege) =>
        eintraege.GroupBy(e => e.Spalte).Select(g => (g.Key, g.Sum(e => e.Faktor))).Where(e => e.Item2 != 0).ToList();

    /// <summary>
    /// Ob HiGHS ein Kriterium der Stufe C in Proben und Feinschliff auslässt: der strenge Heim/Auswärts-Wechsel (Zustände je
    /// Spieltag; in 20 s keine Verbesserung, viel Speicher) – ihn glättet der Automodus. Seine Grenze und B bleiben unberührt.
    /// </summary>
    private bool ZuSchwerInC(Kostenkriterium k) => k == Kostenkriterium.WechselSerie || (k == Kostenkriterium.WechselFenster && d.Wechselregel == Wechselregel.Streng);

    /// <summary>Die Kriterien mit Anzahl, die das Modell nicht kennt (legt dabei ihre Hilfsspalten an).</summary>
    private List<Kostenkriterium> Unbekannt() =>
        Enum.GetValues<Kostenkriterium>().Where(k => Stufeneinteilung.HatAnzahl(k) && Ziel(k) is null).ToList();

    private Schrankenbericht Rechnen(ISchrankenloeser loeser, TimeSpan zeit, TimeSpan zeitC, Stufeneinteilung einteilung, Action<Schrankenfortschritt> fortschritt)
    {
        List<(int Spalte, double Faktor)> a1 = ohneTermin.Select(u => (u.Spalte, 1.0)).ToList();

        // Ein Löser mit mehreren Fäden (CP-SAT) braucht die Vorarbeit für HiGHS nicht: Er rechnet nur die Summen von A und B.
        bool nurSummen = loeser.Faeden > 1;
        mitVarianten &= !nurSummen;
        mitStufeC &= !nurSummen;

        // Die Kette läuft nacheinander, jede Stufe wird für die nächste festgehalten: A1 (Spiele ohne Termin), dann die Summe
        // aller A-Verstöße, dann die Summe aller B-Verstöße – wie der Automodus vergleicht (innerhalb einer Stufe zählt jeder
        // Verstoß gleich). Nach A1 rechnet jedes Kriterium allein auf eigenen Kopien des Modells parallel dazu (die Spalte
        // „Bestmöglich“ je Kriterium), nach der Kette die C-Werte und der Feinschliff. Die Ziele der Kriterien entstehen erst
        // nach A1: Die genauen Formen gelten nur, wenn A1 auf 0 festgehalten ist.
        var einzelne = new List<(string Stufe, string Name, Kostenkriterium? Kriterium, List<(int Spalte, double Faktor)> Ziel)>();
        var unbekannt = new List<Kostenkriterium>();
        var kettenziele = new List<(string Stufe, string Name, List<(int Spalte, double Faktor)> Ziel)>
        {
            ("A1", "Spiele ohne Termin", Zusammenfassen(a1)),
        };

        // Abstand H/A und Setzliste (genau) machen das Modell für HiGHS schwer: Ihre Zeilen werden zuletzt angelegt und gemerkt –
        // die Stufe B rechnet erst ohne sie („leicht“, dort findet HiGHS schnell gute Pläne) und dann mit ihnen von diesen Plänen aus.
        var schwereZeilen = new List<(int Von, int Bis)>();
        void ZieleAnlegen(bool spaete)
        {
            var reihenfolge = new List<(string Stufe, Kostenkriterium Kriterium)>();
            foreach ((string buchstabe, IReadOnlyList<Kostenkriterium> liste, int erste) in new[] { ("A", einteilung.A, 2), ("B", einteilung.B, 1) })
            {
                reihenfolge.AddRange(liste.Select((k, i) => (buchstabe + (i + erste).ToString(CultureInfo.InvariantCulture), k)));
            }

            foreach ((string stufe, Kostenkriterium k) in reihenfolge.Where(e => Spaet(e.Stufe, e.Kriterium) == spaete).OrderBy(e => SchwerInB(e.Kriterium)))
            {
                int zeilen = modell.Zeilen;
                if (Ziel(k) is not { } ziel)
                {
                    hinweise.Add($"{stufe}: {Name(k)} kennt das Modell nicht – fehlt in Grenze und Varianten der Stufe.");
                    unbekannt.Add(k);
                    continue;
                }

                if ((stufe[0] == 'B' ? SchwerInB(k) : Schwer(k)) && modell.Zeilen > zeilen)
                {
                    schwereZeilen.Add((zeilen, modell.Zeilen));
                }

                einzelne.Add((stufe, Name(k), k, ziel));
            }

            einzelne.Sort((x, y) => x.Stufe[0] != y.Stufe[0]
                ? x.Stufe[0].CompareTo(y.Stufe[0])
                : int.Parse(x.Stufe[1..], CultureInfo.InvariantCulture).CompareTo(int.Parse(y.Stufe[1..], CultureInfo.InvariantCulture)));
            (string, string, List<(int Spalte, double Faktor)>) summeB = ("B", "Stufe B gesamt", Zusammenfassen(einzelne.Where(z => z.Stufe[0] == 'B').SelectMany(z => z.Ziel)));
            if (spaete)
            {
                kettenziele[2] = summeB;
                return;
            }

            kettenziele.Add(("A", "Stufe A gesamt", Zusammenfassen(einzelne.Where(z => z.Stufe[0] == 'A').SelectMany(z => z.Ziel))));
            kettenziele.Add(summeB);
        }

        // Das leichte Modell: eine Kopie, in der die schweren Zeilen nicht gelten (ihre Hilfsspalten sind dann frei und fallen
        // beim Lösen weg); null, wenn es nichts Schweres gibt.
        Ganzzahlmodell? Leicht()
        {
            if (schwereZeilen.Count == 0)
            {
                return null;
            }

            Ganzzahlmodell kopie = modell.Kopie();
            foreach ((int von, int bis) in schwereZeilen)
            {
                for (int r = von; r < bis; r++)
                {
                    kopie.ZeileGrenzen(r, double.NegativeInfinity, double.PositiveInfinity);
                }
            }

            return kopie;
        }

        // Ein Plan des leichten Modells im vollen: Ansetzungen festlegen, Hilfsspalten (auch die schweren) ergänzen.
        double[]? Ergaenzen(double[] leicht)
        {
            List<(int Spalte, double Faktor)> alles = Zusammenfassen(a1.Concat(einzelne.SelectMany(z => z.Ziel)));
            Ganzzahlmodell kopie = modell.Kopie();
            foreach (int spalte in termine.Select(t => t.Spalte).Concat(ohneTermin.Select(u => u.Spalte)))
            {
                double wert = Math.Round(leicht[spalte]);
                kopie.Zeile([spalte], wert, wert);
            }

            return Minimieren(kopie, alles, loeser, zeit, aufhoeren: aufhoeren).Werte;
        }

        var kette = new List<(int Schranke, int? Gefunden, bool Bewiesen, double Sekunden)>();
        double[]? beste = null;
        int[] einzeln = [];
        int?[] alleinGefunden = [];

        // Gedächtnis: Für dasselbe Modell (Fingerabdruck vor der Kette, festgehaltene Stufen) und Ziel gilt eine einmal bewiesene
        // Schranke auch jetzt – die Grenze sinkt bei einer neuen Rechnung nicht wieder.
        string grundmodell = modell.Fingerabdruck();
        var festgehalten = new System.Text.StringBuilder();
        string Schluessel(List<(int Spalte, double Faktor)> ziel) =>
            grundmodell + "|" + festgehalten + "|" + string.Join(";", ziel.OrderBy(e => e.Spalte).Select(e => string.Create(CultureInfo.InvariantCulture, $"{e.Spalte}:{e.Faktor}")));

        // Versuch (Schrankenvorrat): dasselbe nach dem Sinn – festgehaltene Stufen als Mengen von Kriterien mit Obergrenze, das Ziel als
        // Menge von Kriterien. So gilt eine Rechnung auch für eine andere Einteilung mit denselben Mengen.
        var festSinn = new System.Text.StringBuilder();
        static string Sinn(string fest, IEnumerable<string> ziel) => fest + "|" + string.Join(",", ziel.Order(StringComparer.Ordinal));
        string berichtSchluessel = einteilung.Text() + (schnell ? "|schnell" : string.Empty) + (mitVarianten ? string.Empty : "|ohne Varianten") + (mitStufeC ? string.Empty : "|ohne C");
        if (vorrat is not null)
        {
            vorrat.Modell(grundmodell);
            if (vorrat.Bericht(berichtSchluessel) is { } gemerkt)
            {
                // Dieselbe Einteilung mit bewiesenem A und B: nichts neu rechnen.
                vorrat.Getroffen();
                return gemerkt;
            }
        }

        // Ein Plan im Modell (mit Hilfsspalten), wenn er die festgehaltenen Stufen einhält (sonst null).
        double[]? WerteVon(IReadOnlyList<Spiel> p)
        {
            List<(int Spalte, double Faktor)> alles = Zusammenfassen(a1.Concat(einzelne.SelectMany(z => z.Ziel)));
            double[] x = Abbilden(p, out int fremd);
            if (fremd > 0)
            {
                return null;
            }

            Ganzzahlmodell kopie = modell.Kopie();
            foreach (int spalte in termine.Select(t => t.Spalte).Concat(ohneTermin.Select(u => u.Spalte)))
            {
                kopie.Zeile([spalte], x[spalte], x[spalte]);
            }

            return Minimieren(kopie, alles, loeser, zeit, aufhoeren: aufhoeren).Werte;
        }

        // Der beste Plan der Generierung im Modell (mit Hilfsspalten): Startlösung jeder Stufe, solange er die festgehaltenen
        // Stufen einhält (sonst null).
        double[]? VomPlan() => startplan?.Invoke() is not { Count: > 0 } p || aufhoeren?.Invoke() == true ? null : WerteVon(p);

        // Versuch: eine bewiesene Rechnung aus dem Gedächtnis, deren Plan hier gilt (sonst null – dann wird gerechnet).
        (int Schranke, int? Gefunden, double[]? Werte, bool Unloesbar)? AusVorrat(string sinn, List<(int Spalte, double Faktor)> ziel)
        {
            if (vorrat?.Holen(sinn) is not { Bewiesen: true } e || WerteVon(e.Plan!) is not { } w || (int)Math.Round(Wert(ziel, w)) != e.Gefunden)
            {
                return null;
            }

            vorrat.Getroffen();
            return (e.Schranke, e.Gefunden, w, false);
        }

        // Für die Alternativen in B: das Modell mit festgehaltenem A (vor den Bedingungen der Summe B) und je B-Kriterium sein
        // Ergebnis allein.
        Ganzzahlmodell? mitA = null;
        var alleinB = new Dictionary<int, (int? Gefunden, double[]? Werte)>();
        List<(int Index, double[] Werte)> alternativenB = [];
        double[]? summenplanB = null;

        // Für den Plan „A und B zusammen“: das Modell nach A1 (ohne Spiele ohne Termin), A noch frei.
        Ganzzahlmodell? nachA1 = null;

        // Bessere Pläne mitten in einem Schritt gehen gleich hinaus (höchstens alle Meldeabstand): Der Automodus soll früh einen
        // guten Plan haben, nicht erst am Ende des Schritts.
        long letzteMeldung = 0;
        Action<double[]> Zwischen(string text) => werte =>
        {
            long jetzt = Stopwatch.GetTimestamp();
            long alt = Interlocked.Read(ref letzteMeldung);
            if (alt != 0 && Stopwatch.GetElapsedTime(alt, jetzt) < Meldeabstand)
            {
                return;
            }

            if (Interlocked.CompareExchange(ref letzteMeldung, jetzt, alt) == alt)
            {
                fortschritt(new Schrankenfortschritt(text, 0, 0, Plan(werte), NurPlan: true));
            }
        };

        // Wie viele Verstöße gegen die Pflicht es mindestens sind, schon während der Löser daran rechnet.
        void PflichtgrenzeMelden(int wert) => GrenzeMelden(fortschritt, [.. einteilung.A.Where(Stufeneinteilung.HatAnzahl)], _ => 1, wert, Grenzart.Pflicht);

        // Die Summe B früh: gleich nach Stufe A neben den B-Kriterien einzeln und den Varianten (die vor allem Grenzen und Pläne zum
        // Wählen liefern). Ihre Pläne gehen sofort hinaus; die eigentliche Summe B beginnt dann bei ihrem besten.
        var hauptBeginnt = new System.Runtime.CompilerServices.StrongBox<bool>();
        Task<double[]?>? summeFrueh = null;
        const int Stufen = 3;

        // Versuch: die Kriterien einer Stufe der Kette nach dem Sinn (A1, dann die Kriterien von A bzw. B), und die Szenarien
        // „A + Kriterium“, die neben Stufe A rechnen.
        List<string> Kettennamen(int n) => n == 0 ? ["A1"] : [.. einzelne.Where(z => z.Stufe[0] == kettenziele[n].Stufe[0]).Select(z => z.Kriterium!.Value.ToString())];
        Task<List<Szenariorechnung>>? szenarien = null;

        // Kriterien der Pflicht, die vor den übrigen kommen (Peter, 24.12.2026: Sperrtermine beim DTTB auf 0): so wenige wie möglich, dann
        // festhalten. Sonst tauschte die Summe A einen Sperrtermin gegen eine Heimkoppel.
        void VorabSenken()
        {
            List<(int Spalte, double Faktor)> vorab = Zusammenfassen(einzelne.Where(z => z.Stufe[0] == 'A' && zuerst?.Contains(z.Kriterium!.Value) == true).SelectMany(z => z.Ziel));
            if (vorab.Count == 0 || aufhoeren?.Invoke() == true)
            {
                return;
            }

            const string Schritt = "Stufe A: Sperrtermine zuerst";
            fortschritt(new Schrankenfortschritt(Schritt, 1, Stufen + 1, beste is null ? null : Plan(beste)));
            (_, int? gefunden, double[]? werte, _) = Minimieren(modell, vorab, loeser, zeit, beste, aufhoeren, laufzeit is null ? null : Geduldig(laufzeit), Zwischen(Schritt));
            if (gefunden is not int halten)
            {
                return;
            }

            beste = werte ?? beste;
            modell.Zeile(vorab, double.NegativeInfinity, halten);
            festgehalten.Append(CultureInfo.InvariantCulture, $"vorab≤{halten};");
            festSinn.Append(CultureInfo.InvariantCulture, $"{{{string.Join(",", zuerst!.Order())}}}≤{halten};");
        }

        // „Zusammen/im Wechsel mit“ (Peter, 25.12.2026): Geht die Pflicht ganz ohne Verstoß? Als Bedingung ist das schnell beantwortet
        // (Kreisliga: nach 20 s nein), beim Minimieren blieb die Grenze minutenlang bei 0, und für die Wünsche fehlte die Zeit.
        void OhneVerstossPruefen(List<(int Spalte, double Faktor)> ziel)
        {
            if (ziel.Count == 0 || !HatVereinswuensche || aufhoeren?.Invoke() == true)
            {
                return;
            }

            const string Schritt = "Stufe A: ohne Verstoß?";
            fortschritt(new Schrankenfortschritt(Schritt, 1, Stufen + 1, beste is null ? null : Plan(beste)));
            Ganzzahlmodell probe = modell.Kopie();
            probe.Zeile(ziel, double.NegativeInfinity, 0);
            (_, _, double[]? werte, bool unloesbar) = Minimieren(probe, ziel, loeser, NullprobeZeit, null, aufhoeren);
            beste = werte ?? beste;
            if (unloesbar)
            {
                modell.Zeile(ziel, 1, double.PositiveInfinity);
            }
        }

        for (int n = 0; n < Stufen && n < kettenziele.Count; n++)
        {
            (string stufe, string name, List<(int Spalte, double Faktor)> ziel) = kettenziele[n];
            if (n == 1)
            {
                VorabSenken();
                OhneVerstossPruefen(ziel);
            }

            // Startlösung: der bessere aus dem Plan der Generierung und dem Plan der vorigen Stufe. Der Plan der Generierung fehlt,
            // wenn er die festgehaltenen Stufen nicht einhält (etwa noch Spiele ohne Termin hat) – dann begann HiGHS ohne Startlösung
            // und fand in der Zeit oft nur schlechte Pläne (Verbandsoberliga: A 72 statt 10, nicht bewiesen).
            double[]? vomPlan = VomPlan();
            double[]? stufenstart = new[] { vomPlan, beste }.OfType<double[]>().Where(w => w.Length == modell.Spalten).MinBy(w => Wert(ziel, w));
            if (!nurSummen && stufe == "B" && ziel.Count > 0 && Rechnerausstattung.HighsGleichzeitig >= FruehAb - 1 && aufhoeren?.Invoke() != true)
            {
                Ganzzahlmodell frueh = modell.Kopie();
                List<(int Spalte, double Faktor)> zielB = ziel;
                double[]? fruehStart = stufenstart;

                // Sie läuft, bis die eigentliche Summe B beginnt (mit viel Geduld: Bis dahin rechnet HiGHS sonst nur Grenzen).
                Laufzeitregel? fruehRegel = laufzeit is null ? null : laufzeit with { Hoechstens = TimeSpan.FromMinutes(10), Stillstand = TimeSpan.FromMinutes(2) };
                summeFrueh = Task.Run(() => Minimieren(frueh, zielB, loeser, zeit, fruehStart, () => Volatile.Read(ref hauptBeginnt.Value) || aufhoeren?.Invoke() == true, fruehRegel, Zwischen("Summe B früh")).Werte);
            }

            if (n > 0 && !nurSummen)
            {
                // Vor der Summe einer Stufe ihre Kriterien einzeln (auf Kopien, gleichzeitig): Ihre Summe ist eine untere
                // Schranke der Summe; als Bedingung im Modell beweist HiGHS die Summe damit oft sofort. Bei A gelten die Werte für
                // jeden Plan ohne Spiele ohne Termin (die Spalte „Bestmöglich“ je Kriterium), bei B bei bestmöglichem A.
                int[] index = Enumerable.Range(0, einzelne.Count).Where(i => einzelne[i].Stufe[0] == stufe[0]).ToArray();
                List<List<(int Spalte, double Faktor)>> alleine = index.Select(i => Zusammenfassen(einzelne[i].Ziel)).ToList();
                Ganzzahlmodell? leicht = stufe[0] == 'B' ? Leicht() : null;
                Ganzzahlmodell Kopie(int j) => leicht is not null && !SchwerInB(einzelne[index[j]].Kriterium!.Value) ? leicht.Kopie() : modell.Kopie();
                if (stufe[0] == 'B')
                {
                    mitA = modell.Kopie();
                }

                // Versuch: Was das Gedächtnis bewiesen kennt, wird übernommen; nur der Rest rechnet.
                string[] sinne = index.Select(i => Sinn(festSinn.ToString(), [einzelne[i].Kriterium!.Value.ToString()])).ToArray();
                var ergebnisse = new (int Schranke, int? Gefunden, double[]? Werte, bool Unloesbar)[index.Length];
                var offen = new List<int>();
                for (int j = 0; j < index.Length; j++)
                {
                    if (AusVorrat(sinne[j], alleine[j]) is { } bekannt)
                    {
                        ergebnisse[j] = bekannt;
                    }
                    else
                    {
                        offen.Add(j);
                    }
                }

                (int Schranke, int? Gefunden, double[]? Werte, bool Unloesbar)[] gerechnet = Parallel(o => Kopie(offen[o]), [.. offen.Select(j => alleine[j])], loeser, zeit, aufhoeren, stufenstart, laufzeit);
                for (int j = 0; j < offen.Count; j++)
                {
                    ergebnisse[offen[j]] = gerechnet[j];
                    vorrat?.Merken(sinne[offen[j]], gerechnet[j].Schranke, gerechnet[j].Gefunden, gerechnet[j].Werte is { } w ? Plan(w) : null);
                }

                int[] einzelwerte = ergebnisse.Select((r, i) => Schrankengedaechtnis.Merken(Schluessel(alleine[i]), r.Schranke)).ToArray();
                for (int i = 0; i < index.Length; i++)
                {
                    einzeln[index[i]] = einzelwerte[i];
                    alleinGefunden[index[i]] = ergebnisse[i].Gefunden;
                    if (stufe[0] == 'B')
                    {
                        alleinB[index[i]] = (ergebnisse[i].Gefunden, ergebnisse[i].Werte);
                    }
                }

                if (einzelwerte.Sum() > 0 && ziel.Count > 0)
                {
                    modell.Zeile(ziel, einzelwerte.Sum(), double.PositiveInfinity);
                }
            }

            // Vor der Summe B die Alternativen (je B-Kriterium bestmöglich, gleichzeitig): Die beste nach der Summe ist der
            // Startplan der Summe B – ohne ihn findet HiGHS dort in der Zeit oft nur schlechte Pläne.
            // Startlösung: die beste aus dem Plan der Generierung und den Alternativen.
            double[]? start = stufenstart;
            if (stufe == "B" && mitA is not null && mitVarianten && aufhoeren?.Invoke() != true)
            {
                fortschritt(new Schrankenfortschritt("Varianten in Stufe B", n, Stufen + 1, beste is null ? null : Plan(beste)));
                Dictionary<int, double[]> starts = [];
                if (Leicht() is { } mitALeicht)
                {
                    // Erst leicht (ohne die schweren Kriterien): Varianten und Summe der übrigen B-Kriterien, dann die Pläne im
                    // vollen Modell ergänzt als Startlösungen – von dort aus senkt HiGHS auch Abstand und Setzliste, so weit es kommt.
                    int[] leichte = Enumerable.Range(0, einzelne.Count).Where(i => einzelne[i].Stufe[0] == 'B' && !SchwerInB(einzelne[i].Kriterium!.Value)).ToArray();
                    List<(int Spalte, double Faktor)> summeLeicht = Zusammenfassen(leichte.SelectMany(i => einzelne[i].Ziel));
                    List<(int Index, double[] Werte)> leichtAlternativen = Alternativen(einzelne, alleinB, mitALeicht, summeLeicht, loeser, zeit, leichte);
                    double[]? leichtStart = leichtAlternativen.Select(e => e.Werte).Append(stufenstart).OfType<double[]>().MinBy(w => Wert(summeLeicht, w));
                    string schwere = string.Join(", ", einzelne.Where(z => z.Stufe[0] == 'B' && SchwerInB(z.Kriterium!.Value)).Select(z => z.Kriterium switch { Kostenkriterium.AbstandHeimAuswaerts => "Abstand H/A", Kostenkriterium.DreiTageAbstand => "Mindestabstand", _ => z.Name }));
                    fortschritt(new Schrankenfortschritt($"Summe B ohne {schwere}", n, Stufen + 1, beste is null ? null : Plan(beste)));
                    double[]? leichtSumme = Minimieren(mitALeicht, summeLeicht, loeser, zeit, leichtStart, aufhoeren, laufzeit).Werte ?? leichtStart;
                    List<double[]> leichtePlaene = [.. leichtAlternativen.Select(e => e.Werte), .. leichtSumme is null ? Array.Empty<double[]>() : [leichtSumme]];
                    var ergaenzt = new double[]?[leichtePlaene.Count];
                    var optionen = new ParallelOptions { MaxDegreeOfParallelism = Rechnerausstattung.HighsGleichzeitig };
                    System.Threading.Tasks.Parallel.For(0, ergaenzt.Length, optionen, j => ergaenzt[j] = Ergaenzen(leichtePlaene[j]));
                    for (int j = 0; j < leichtAlternativen.Count; j++)
                    {
                        if (ergaenzt[j] is { } w)
                        {
                            starts[leichtAlternativen[j].Index] = w;
                        }
                    }

                    if (leichtSumme is not null && ergaenzt[^1] is { } s && (stufenstart is null || Wert(ziel, s) < Wert(ziel, stufenstart)))
                    {
                        start = s;
                    }

                    fortschritt(new Schrankenfortschritt($"Varianten in Stufe B mit {schwere}", n, Stufen + 1, beste is null ? null : Plan(beste)));
                }

                alternativenB = Alternativen(einzelne, alleinB, mitA, ziel, loeser, zeit, starts: starts);
                start = alternativenB.Select(e => e.Werte).Append(start).OfType<double[]>().MinBy(w => Wert(ziel, w));
            }

            if (summeFrueh is not null)
            {
                // Die frühe Summe B endet hier; ihr Plan ist Startlösung, wenn er besser ist.
                Volatile.Write(ref hauptBeginnt.Value, true);

                // Die Schranke rechnet auf einem Hintergrund-Thread ohne Synchronisationskontext: Warten blockiert keine Oberfläche.
#pragma warning disable VSTHRD002
                if (summeFrueh.GetAwaiter().GetResult() is { } f && (start is null || Wert(ziel, f) < Wert(ziel, start)))
                {
                    start = f;
                }
#pragma warning restore VSTHRD002

                summeFrueh = null;
            }

            fortschritt(new Schrankenfortschritt(n == 0 ? $"{stufe} {name}" : name, n, Stufen + 1, beste is null ? null : Plan(beste)));
            var uhr = Stopwatch.StartNew();

            // Stufe A mit mehr Geduld: Mit der Regel für die übrigen Schritte brach sie nach 27 s mit A 66 ab, wenige Sekunden bevor
            // HiGHS A 10 gefunden und bewiesen hätte (Verbandsoberliga).
            Laufzeitregel? regel = n == 1 && laufzeit is not null ? Geduldig(laufzeit) : laufzeit;
            if (n == 2 && nurSummen && laufzeit is not null)
            {
                // CP-SAT findet auch nach einer Minute ohne Fortschritt noch deutlich bessere Pläne (Verbandsoberliga, 22.12.2026).
                regel = new Laufzeitregel(laufzeit.Mindestens, TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(75));
            }

            string kettensinn = Sinn(festSinn.ToString(), Kettennamen(n));
            (int schranke, int? gefunden, double[]? werte, bool unloesbar) = AusVorrat(kettensinn, ziel)
                ?? Minimieren(modell, ziel, loeser, zeit, start, aufhoeren, regel, Zwischen(n == 0 ? $"{stufe} {name}" : name), grenze: n == 1 && nurSummen ? PflichtgrenzeMelden : null, gedaechtnis: nurSummen ? gedaechtnis : null);
            schranke = Schrankengedaechtnis.Merken(Schluessel(ziel), schranke);
            vorrat?.Merken(kettensinn, schranke, gefunden, werte is null ? null : Plan(werte));
            if (stufe == "B")
            {
                summenplanB = werte ?? start;
            }

            if (aufhoeren?.Invoke() == true)
            {
                hinweise.Add("Abgebrochen.");
                break;
            }

            if (unloesbar)
            {
                hinweise.Add($"{name}: Das Modell hat keine Lösung (Fehler im Modell?).");
                break;
            }

            bool bewiesen = gefunden == schranke;
            kette.Add((schranke, gefunden, bewiesen, uhr.Elapsed.TotalSeconds));
            beste = werte ?? beste;
            if (!bewiesen && gefunden is null)
            {
                hinweise.Add($"{name}: HiGHS hat in der Zeit keinen Plan gefunden – die weiteren Stufen hängen davon ab und fehlen.");
                break;
            }

            // Weiter nur mit einem Plan, der mindestens so gut ist wie der der Generierung – sonst gälten die weiteren Stufen (B,
            // Varianten, A+B, C) für Pläne, die schon in dieser Stufe schlechter sind, und wären unbrauchbar.
            if (!bewiesen && vomPlan is not null && gefunden > Wert(ziel, vomPlan) + 0.5)
            {
                hinweise.Add($"{name} in der Zeit nicht bewiesen, und HiGHS fand nur {gefunden} (der Plan der Generierung hat {Wert(ziel, vomPlan):0}) – die weiteren Stufen fehlen.");
                break;
            }

            // Nicht bewiesen: Die Stufe bleibt beim besten gefundenen Wert, und es geht weiter – die Grenzen danach gelten dann für
            // Pläne, die in dieser Stufe so gut sind wie der gefundene (der Klassenleiter sieht trotzdem B, A+B und C).
            int halten = bewiesen ? schranke : gefunden!.Value;
            if (!bewiesen)
            {
                hinweise.Add($"{name} in der Zeit nicht bewiesen (Grenze {schranke}, bester Plan {halten}) – die weiteren Stufen gelten bei {stufe} ≤ {halten}.");
            }

            int haltezeile = modell.Zeilen;
            if (ziel.Count > 0)
            {
                // Höhere Stufe festhalten: Die nächste darf sie nicht verschlechtern.
                modell.Zeile(ziel, double.NegativeInfinity, halten);
            }

            festgehalten.Append(CultureInfo.InvariantCulture, $"{stufe}≤{halten};");
            festSinn.Append(CultureInfo.InvariantCulture, $"{{{string.Join(",", Kettennamen(n).Order(StringComparer.Ordinal))}}}≤{halten};");
            if (n == 1 && einteilung.B.Any(k => Spaet("B", k)))
            {
                // Die späten B-Kriterien erst jetzt ins Modell (sie machten Stufe A für HiGHS um ein Vielfaches langsamer); der
                // Plan von A und das Modell für „A und B zusammen“ (nach A1, A frei) bekommen ihre Hilfsspalten nachträglich.
                ZieleAnlegen(spaete: true);
                Array.Resize(ref einzeln, einzelne.Count);
                Array.Resize(ref alleinGefunden, einzelne.Count);
                nachA1 = modell.Kopie();
                if (ziel.Count > 0)
                {
                    nachA1.ZeileGrenzen(haltezeile, double.NegativeInfinity, double.PositiveInfinity);
                }

                if (beste is not null && beste.Length < modell.Spalten)
                {
                    beste = Ergaenzen(beste) ?? beste;
                }
            }

            if (n == 1)
            {
                // Die Schranke von A gleich weitergeben: Hat der beste Plan sie, ist bei A nichts mehr zu holen. Und die
                // Teilneuplanung darf rechnen (auch wenn A nicht bewiesen ist: A bleibt dann beim gefundenen Wert).
                fortschritt(new Schrankenfortschritt("Stufe B: Kriterien einzeln", 2, Stufen + 1, beste is null ? null : Plan(beste), SchrankeA: bewiesen ? halten : null, AFertig: true));
            }

            if (n == 0)
            {
                // Die genauen Formen (Spieltage, Abstand H/A, Setzliste) zählen nur Spiele mit Termin: nur, wenn es keine gibt.
                genauMoeglich = halten == 0 && d.Vorgegeben.Length == 0;
                if (halten > 0)
                {
                    hinweise.Add("Spiele ohne Termin sind unvermeidbar: Abstand H/A, Setzliste und Spieltage kennt das Modell dann nicht.");
                }
                else if (!genauMoeglich)
                {
                    hinweise.Add("Mit Vorgabespielen kennt das Modell Abstand H/A, Setzliste und Spieltage nicht.");
                }

                ZieleAnlegen(spaete: false);
                einzeln = new int[einzelne.Count];
                alleinGefunden = new int?[einzelne.Count];
                nachA1 = modell.Kopie();

                // Der Plan aus A1 kennt die neuen Hilfsspalten noch nicht: ergänzen (sonst fehlen ihm die Werte der Kriterien).
                if (beste is not null && beste.Length < modell.Spalten)
                {
                    beste = Ergaenzen(beste) ?? beste;
                }

                // Versuch: neben Stufe A je B-Kriterium (das das Modell schon kennt) das Szenario „A + Kriterium“.
                if (vorrat is not null && !schnell && mitVarianten && aufhoeren?.Invoke() != true)
                {
                    szenarien = SzenarienStarten();
                }
            }
        }

        // A und B zusammen: Jeder Verstoß in A und B zählt gleich – der Staffelleiter sieht, ob ein etwas schlechteres A deutlich
        // weniger B-Verstöße bringt. Start ist der Plan für die Summe B (er erfüllt das Modell nach A1).
        List<(int Spalte, double Faktor)> zielAB = kettenziele.Count > 2 ? Zusammenfassen(kettenziele[1].Ziel.Concat(kettenziele[2].Ziel)) : [];
        (double[]? Werte, bool Bewiesen)? planAB = null;
        if (nachA1 is not null && summenplanB is not null && zielAB.Count > 0 && !schnell && mitVarianten && aufhoeren?.Invoke() != true)
        {
            fortschritt(new Schrankenfortschritt("A und B zusammen", Stufen, Stufen + 1, beste is null ? null : Plan(beste)));
            (int schrankeAB, int? gefundenAB, double[]? werteAB, _) = Minimieren(nachA1, zielAB, loeser, zeit, summenplanB, aufhoeren, laufzeit, Zwischen("A und B zusammen"));
            planAB = (werteAB, werteAB is not null && gefundenAB == schrankeAB);
        }

        // Je Kriterium der Stufen A und B: Schranke ist der Wert allein (A: kein Plan ohne Spiele ohne Termin unterschreitet ihn;
        // B: bei bestmöglichem A), „Gefunden“ sein Wert im besten Plan; bewiesen, wenn die Summe seiner Stufe bewiesen ist.
        Schrankenstufe? Summe(int n) => n < kette.Count
            ? new Schrankenstufe(kettenziele[n].Stufe, kettenziele[n].Name, kette[n].Schranke, kette[n].Gefunden, kette[n].Bewiesen, kette[n].Sekunden)
            : null;
        Schrankenstufe? summeA = Summe(1);
        Schrankenstufe? summeB = Summe(2);
        Schrankenbericht Bericht(double[]? endplan, List<Schrankenstufe> c)
        {
            var stufen = einzelne.Select((z, i) =>
            {
                bool bewiesen = (z.Stufe[0] == 'A' ? summeA : summeB)?.Bewiesen == true;
                int? gefunden = endplan is null ? null : (int)Math.Round(Wert(Zusammenfassen(z.Ziel), endplan));
                return new Schrankenstufe(z.Stufe, z.Name, einzeln[i], gefunden, bewiesen, 0, z.Kriterium, einzeln[i]);
            }).Where(z => kette.Count >= (z.Stufe[0] == 'A' ? 2 : 3)).ToList();
            if (kette.Count > 0)
            {
                stufen.Insert(0, new Schrankenstufe("A1", "Spiele ohne Termin", kette[0].Schranke, kette[0].Gefunden, kette[0].Bewiesen, kette[0].Sekunden, null, kette[0].Schranke));
            }

            stufen.AddRange(c);

            // Varianten nur, wo sie sich vom Plan der Summe unterscheiden: Ihr Kriterium ist dort schlechter. Dazu immer der Plan
            // für die Summe in B selbst – auch ohne andere Varianten ist er zur Wahl. „Bewiesen“: der Wert des Kriteriums allein
            // bzw. die Summe B.
            double[]? vergleich = endplan ?? summenplanB;
            var alternativen = alternativenB
                .Where(e => vergleich is null || Wert(Zusammenfassen(einzelne[e.Index].Ziel), e.Werte) < Wert(Zusammenfassen(einzelne[e.Index].Ziel), vergleich) - 0.5)
                .Select(e => new Planalternative(einzelne[e.Index].Kriterium, einzelne[e.Index].Name, Plan(e.Werte), alleinGefunden[e.Index] == einzeln[e.Index]))
                .ToList();
            if (summenplanB is not null)
            {
                // Kennt das Modell nicht alle Kriterien der Stufe, gilt der Plan nur für die bekannten – und „optimal“ nur dort.
                bool optimal = summeB?.Bewiesen == true;
                string b = Stufenname('B');
                alternativen.Insert(0, new Planalternative(null, optimal ? $"Plan {b} optimal" : $"Bester Plan für {b} aus HiGHS", Plan(endplan ?? summenplanB), optimal));

                // A und B zusammen nur, wenn es dort weniger Verstöße gibt (dann mit mehr in A, weniger in B).
                if (planAB is { Werte: { } ab } && Wert(zielAB, ab) < Wert(zielAB, summenplanB) - 0.5)
                {
                    string ab2 = unbekannt.Count == 0 ? "A+B" : $"{Stufenname('A')} + {b}";
                    alternativen.Add(new Planalternative(null, planAB.Value.Bewiesen ? $"Plan {ab2} optimal" : $"Bester Plan für {ab2} aus HiGHS", Plan(ab), planAB.Value.Bewiesen, AUndB: true));
                }
            }

            return new Schrankenbericht(modell.Spalten, modell.Zeilen, stufen, hinweise, Plan(endplan ?? beste), summeA, summeB, alternativen, unbekannt);
        }

        // Name einer Stufe in den Varianten: „B“, wenn das Modell alle ihre Kriterien kennt, sonst die bekannten („B1–B7“).
        string Stufenname(char stufe)
        {
            if (!unbekannt.Any(k => einteilung.StufeVon(k) == (stufe == 'A' ? Stufe.A : Stufe.B)))
            {
                return stufe.ToString();
            }

            List<string> bekannt = einzelne.Where(z => z.Stufe[0] == stufe).Select(z => z.Stufe).ToList();
            bool fortlaufend = bekannt.Count > 1 && bekannt.Select(s => int.Parse(s[1..], CultureInfo.InvariantCulture)).Zip(bekannt.Skip(1).Select(s => int.Parse(s[1..], CultureInfo.InvariantCulture))).All(p => p.Second == p.First + 1);
            return bekannt.Count switch
            {
                0 => stufe + " (nichts)",
                1 => bekannt[0],
                _ when fortlaufend => $"{bekannt[0]}–{bekannt[^1]}",
                _ => string.Join(", ", bekannt),
            };
        }

        // Versuch: je B-Kriterium die Summe von A und ihm minimieren, auf einer Kopie des Modells nach A1 (A frei), gleichzeitig mit
        // Stufe A auf einem Viertel der Kerne. Bewiesen Bekanntes kommt aus dem Gedächtnis.
        Task<List<Szenariorechnung>> SzenarienStarten()
        {
            string fest = festSinn.ToString();
            List<string> aNamen = Kettennamen(1);
            List<(int Spalte, double Faktor)> aZiel = Zusammenfassen(einzelne.Where(z => z.Stufe[0] == 'A').SelectMany(z => z.Ziel));
            var auftraege = einzelne.Where(z => z.Stufe[0] == 'B').Select(z => (
                Kriterium: z.Kriterium!.Value,
                z.Name,
                Sinn: Sinn(fest, aNamen.Append(z.Kriterium.Value.ToString())),
                Ziel: Zusammenfassen(aZiel.Concat(z.Ziel)),
                Modell: nachA1.Kopie())).ToList();
            double[]? start = beste is not null && beste.Length == modell.Spalten ? (double[])beste.Clone() : null;
            return Task.Run(() =>
            {
                var ergebnis = new Szenariorechnung[auftraege.Count];
                var optionen = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 4) };
                System.Threading.Tasks.Parallel.For(0, auftraege.Count, optionen, i =>
                {
                    var a = auftraege[i];
                    if (vorrat.Holen(a.Sinn) is { Bewiesen: true } e)
                    {
                        vorrat.Getroffen();
                        ergebnis[i] = new Szenariorechnung(a.Kriterium, a.Name, a.Sinn, e.Schranke, e.Gefunden, e.Plan!, 0);
                        return;
                    }

                    var uhr = Stopwatch.StartNew();
                    (int schranke, int? gefunden, double[]? werte, _) = Minimieren(a.Modell, a.Ziel, loeser, zeit, start, aufhoeren, laufzeit);
                    List<Spiel> plan = Plan(werte);
                    vorrat.Merken(a.Sinn, schranke, gefunden, plan.Count > 0 ? plan : null);
                    ergebnis[i] = new Szenariorechnung(a.Kriterium, a.Name, a.Sinn, schranke, gefunden, plan, uhr.Elapsed.TotalSeconds);
                });
                return ergebnis.ToList();
            });
        }

        // Versuch: Ein Szenario ist für A ohne Nachteil, wenn seine Grenze A plus das Kriterium bei bestmöglichem A erreicht – der
        // Plan mit Vorrang für das Kriterium hat genau diesen Wert und ist dann der beste der neuen Stufe A (er kommt ins Gedächtnis).
        // Ein Plan mit weniger heißt Tausch. Ohne Nachteil insgesamt nur, wenn auch B zusammen nicht schlechter wird: Die Variante
        // mit Vorrang für das Kriterium (übrige B-Verstöße so klein wie möglich) hat dann so viele B-Verstöße wie die Summe B.
        Szenario Auswerten(Szenariorechnung r)
        {
            int i = einzelne.FindIndex(z => z.Kriterium == r.Kriterium);
            Schrankenstufe? a = Summe(1);
            Schrankenstufe? bSumme = Summe(2);
            int? vergleich = a is { Bewiesen: true } && i >= 0 && alleinGefunden[i] == einzeln[i] ? a.Schranke + einzeln[i] : null;
            double[]? vorrang = alternativenB.Where(e => e.Index == i).Select(e => e.Werte).FirstOrDefault() ?? summenplanB;
            int? bDanach = vorrang is not null && kettenziele.Count > 2 ? (int)Math.Round(Wert(kettenziele[2].Ziel, vorrang)) : null;
            int? bBestmoeglich = bSumme is { Bewiesen: true } ? bSumme.Schranke : null;
            if (vergleich is int v && r.Schranke >= v)
            {
                IReadOnlyList<Spiel> plan = r.Gefunden == v || !alleinB.TryGetValue(i, out (int? Gefunden, double[]? Werte) allein) ? r.Spiele : Plan(allein.Werte);
                vorrat?.Merken(r.Sinn, v, v, plan.Count > 0 ? plan : null);
                Szenarioergebnis fuerB = Szenarioergebnis.Offen;
                if (bDanach is int danach && bBestmoeglich is int bestmoeglich)
                {
                    fuerB = danach > bestmoeglich ? Szenarioergebnis.BSchlechter : Szenarioergebnis.OhneNachteil;
                }

                return new Szenario(r.Kriterium, r.Bezeichnung, v, v, true, fuerB, v, plan, r.Sekunden, bDanach, bBestmoeglich);
            }

            Szenarioergebnis ergebnis = vergleich is int w && r.Gefunden < w ? Szenarioergebnis.Tausch : Szenarioergebnis.Offen;
            return new Szenario(r.Kriterium, r.Bezeichnung, r.Schranke, r.Gefunden, r.Gefunden == r.Schranke, ergebnis, vergleich, r.Spiele, r.Sekunden, bDanach, bBestmoeglich);
        }

        // Am Ende: die Szenarien abwarten und auswerten; mit bewiesenem A und B merkt sich das Gedächtnis den ganzen Bericht.
        Schrankenbericht Fertig(Schrankenbericht b)
        {
            if (szenarien is not null)
            {
                // Die Schranke rechnet auf einem Hintergrund-Thread ohne Synchronisationskontext: Warten blockiert keine Oberfläche.
#pragma warning disable VSTHRD002
                List<Szenariorechnung> roh = szenarien.GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
                b = b with { Szenarien = [.. roh.Select(Auswerten)] };
            }

            if (vorrat is not null && b.SchrankeA is not null && b.SchrankeB is not null && !hinweise.Contains("Abgebrochen."))
            {
                vorrat.BerichtMerken(berichtSchluessel, b);
            }

            return b;
        }

        if (kette.Count == Stufen && beste is not null && schnell)
        {
            // Einfacher Modus: A und B sind fertig; je C-Kriterium eine Probe bei festgehaltenem A und B.
            fortschritt(new Schrankenfortschritt("Proben in Stufe C", Stufen, Stufen + 1, Plan(beste), Bericht(beste, []) with { Alternativen = [] }));
            return Fertig(Bericht(beste, []) with { Alternativen = [], Proben = Proben(einteilung, beste, loeser, zeitC) });
        }

        // Die Zeilen, die eine Gruppe des Feinschliffs festhalten, und die Ziele der Gruppen.
        var feinzeilen = new List<(int Gruppe, int Zeile)>();
        var feinziele = new Dictionary<int, List<(int Spalte, double Faktor)>>();

        // Dieselben Ziele je Kriterium, für den Beweis und für ihre Grenzen.
        var einzelziele = new Dictionary<Kostenkriterium, List<(int Spalte, double Faktor)>>();

        // Mit einer Bedingung für den Feinschliff kommen vorher noch einmal die Wünsche dran, solange ihr Bestwert nicht bewiesen ist.
        bool wuenscheVersucht = feinschliffBeginnt is null;
        bool feinschliffOffen = false;

        // Senkt die erste Gruppe (was am meisten zählt) nebenher bis zum Beweis, auch während schon die nächsten dran sind.
        Dauerlauf? dauerlauf = null;

        // Der Plan des Dauerlaufs, wenn er bei der ersten Gruppe besser ist als der angegebene.
        double[]? VomDauerlauf(double[] plan) => dauerlauf is not null && feinziele.TryGetValue(0, out List<(int Spalte, double Faktor)>? erste) ? dauerlauf.Besser(Wert(erste, plan)) : null;

        // Heben auf eigenen Fäden die Grenzen der einzelnen Kriterien an: jedes für sich, sobald die Pflicht steht, und die nach der ersten
        // Gruppe, sobald deren bester Wert bewiesen ist. Bei wenigen Prozessoren kommt beides erst nach dem Beweis und nacheinander.
        List<Grenzlauf> grenzlaeufe = [];
        var grenzsperre = new Lock();
        bool alleinBegonnen = false;
        bool danachBegonnen = false;

        // Ob die Suche daneben schon einen Plan hat, der bei der ersten Gruppe die bewiesene Grenze erreicht; passt er dann doch nicht ins
        // Modell, zählt das nicht mehr.
        bool vertraut = true;
        bool AmZiel() => vertraut && dauerlauf is { Rechnet: true } && amZiel?.Invoke() == true;

        // Ein Kriterium, das das Modell genauso zählt wie die Bewertung.
        bool Genau(Kostenkriterium k) => k != Kostenkriterium.AbstandHeimAuswaerts && Stufeneinteilung.HatAnzahl(k) && !unbekannt.Contains(k);

        IReadOnlyDictionary<Kostenkriterium, int> Gezaehlt(IEnumerable<Kostenkriterium> ks) => ks.Where(Genau).ToDictionary(k => k, _ => 1);

        void GrenzlaufBeginnen(int? vorn)
        {
            bool nebeneinander = Environment.ProcessorCount >= ZweiGrenzlaeufeAb;
            if (loeser.Grenzrechner is not { } rechner || gruppenDanach is null || (vorn is null && !nebeneinander))
            {
                return;
            }

            lock (grenzsperre)
            {
                (IReadOnlyDictionary<Kostenkriterium, int>, int) pflicht = (Gezaehlt(einteilung.A), kette[1].Gefunden ?? 0);
                var allein = new List<Grenzaufgabe>();
                if (!alleinBegonnen)
                {
                    alleinBegonnen = true;
                    allein = [.. einteilung.B.Concat(gruppenDanach.SelectMany(g => g)).Distinct().Where(k => einteilung.StufeVon(k) != Stufe.A && Genau(k)).Select(k => new Grenzaufgabe(k, Grenzart.Allein, [pflicht]))];
                }

                var danach = new List<Grenzaufgabe>();
                if (vorn is int wert && !danachBegonnen)
                {
                    danachBegonnen = true;
                    bool mehrere = Mehrere(gruppenDanach[0]);
                    Dictionary<Kostenkriterium, int> gewichte = gruppenDanach[0].Where(k => einteilung.StufeVon(k) == Stufe.C && Genau(k)).ToDictionary(k => k, k => mehrere ? einteilung.Feinpunkte(k) : einteilung.Vorgabengewicht(k));
                    danach = [.. gruppenDanach.Skip(1).SelectMany(g => g).Distinct().Where(k => !gruppenDanach[0].Contains(k) && Genau(k))
                        .Select(k => new Grenzaufgabe(k, Grenzart.Danach, [pflicht, (Gezaehlt(einteilung.B), kette[2].Gefunden ?? 0), (gewichte, wert)]))];
                }

                void Melden(Grenzaufgabe a, int schranke) => GrenzeMelden(fortschritt, [a.Kriterium], _ => 1, schranke, a.Art);
                IReadOnlyList<Grenzaufgabe>[] laeufe = nebeneinander ? [allein, danach] : [[.. allein, .. danach]];
                grenzlaeufe.AddRange(laeufe.Where(l => l.Count > 0).Select(l => new Grenzlauf(d, kette[0].Gefunden ?? 0, l, rechner, gedaechtnis, aufhoeren, Melden)));
            }
        }

        // Gibt die Gruppen ab der angegebenen wieder frei.
        void Freigeben(int abGruppe)
        {
            foreach ((_, int z) in feinzeilen.Where(e => e.Gruppe >= abGruppe))
            {
                modell.ZeileGrenzen(z, double.NegativeInfinity, double.PositiveInfinity);
            }

            feinzeilen.RemoveAll(e => e.Gruppe >= abGruppe);
        }

        // Ob in einer Gruppe verschiedenes nach Punkten zusammenzählt; sonst gilt, was unter den Vorgaben vorgeht.
        bool Mehrere(IReadOnlyList<Kostenkriterium> gruppe) => d.WieMeinl || (einteilung.Guete is { } guete ? !gruppe.Any(k => guete.Punkte(k) is not null) : gruppe.Contains(Kostenkriterium.Spielverteilung));

        // Der beste Wert der ersten Gruppe steht fest – für alle Pläne nur, wenn auch Pflicht und Wünsche bewiesen sind, und nur für Kriterien, die
        // das Modell genauso zählt wie die Bewertung.
        void BeweisMelden(IReadOnlyList<Kostenkriterium> gruppe, int wert)
        {
            Kostenkriterium[] ks = [.. gruppe.Where(k => einteilung.StufeVon(k) == Stufe.C && Stufeneinteilung.HatAnzahl(k))];
            bool genau = !ks.Any(k => unbekannt.Contains(k) || k == Kostenkriterium.AbstandHeimAuswaerts || (einteilung.Wiederholungsgewicht(k) > 0 && einzelziele.GetValueOrDefault(k) is not { Count: 0 }));
            if (genau && ks.Length > 0 && kette[1].Bewiesen && kette[2].Bewiesen)
            {
                bool mehrere = Mehrere(gruppe);
                fortschritt(new Schrankenfortschritt("Feinschliff", Stufen, Stufen + 1, null) { Beweis = new Gruppenbeweis(ks.ToDictionary(k => k, k => mehrere ? einteilung.Feinpunkte(k) : einteilung.Vorgabengewicht(k)), wert) });
                if (hoechstzahlen is null)
                {
                    GrenzlaufBeginnen(wert);
                }
            }
        }

        // Was die erste Gruppe mindestens wiegt, solange der Dauerlauf rechnet.
        void GruppengrenzeMelden(IReadOnlyList<Kostenkriterium> gruppe, int wert)
        {
            bool mehrere = Mehrere(gruppe);
            GrenzeMelden(fortschritt, [.. gruppe.Where(k => einteilung.StufeVon(k) == Stufe.C && Stufeneinteilung.HatAnzahl(k))], k => mehrere ? einteilung.Feinpunkte(k) : einteilung.Vorgabengewicht(k), wert, Grenzart.Vorn);
        }

        // Nach A und B eine Gruppe der Stufe C senken (den Abstand von Hin- und Rückspiel genähert, genau ist er zu schwer); begonnen
        // wird mit dem besseren aus dem Plan bisher und dem der Generierung. Die späteren Gruppen gelten dafür nicht.
        double[] Senken(double[] plan, int nummer)
        {
            IReadOnlyList<Kostenkriterium> gruppe = gruppenDanach[nummer];
            bool mehrere = Mehrere(gruppe);
            if (!feinziele.TryGetValue(nummer, out List<(int Spalte, double Faktor)>? ziel))
            {
                Kostenkriterium[] gezaehlt = [.. gruppe.Where(k => einteilung.StufeVon(k) == Stufe.C && (Stufeneinteilung.HatAnzahl(k) || d.WieMeinl))];
                foreach (Kostenkriterium k in gezaehlt)
                {
                    einzelziele[k] = Ziel(k, naeherung: true) ?? [];
                }

                // Gewichtet wie in der Summe der Stufe; bei den Vorgaben zählt nur, was dort vorgeht, mehr.
                ziel = Zusammenfassen(gezaehlt
                    .SelectMany(k => einzelziele[k].Select(e => (e.Spalte, e.Faktor * (mehrere ? einteilung.Feinpunkte(k) : einteilung.Vorgabengewicht(k))))));
                if (gruppe.Contains(Kostenkriterium.Ausweichtermine) && einteilung.Wiederholungsgewicht(Kostenkriterium.Ausweichtermine) is > 0 and int weitere)
                {
                    ziel = Zusammenfassen(ziel.Concat(WeitereAusweichtermine().Select(e => (e.Spalte, e.Faktor * weitere))));
                }

                feinziele[nummer] = ziel;
            }

            if (nummer > 0 && nummer == gruppenDanach.Count - 1 && ziel.Count > 0 && (!wuenscheVersucht || feinschliffBeginnt?.Invoke() == false))
            {
                feinschliffOffen = true;
                return plan;
            }

            if (ziel.Count == 0 || aufhoeren?.Invoke() == true)
            {
                return plan;
            }

            Freigeben(nummer + 1);

            double[] jetzt = MitHilfsspalten(plan, ziel, loeser, zeit) ?? plan;
            double[]? generiert = VomPlan() is { } g ? MitHilfsspalten(g, ziel, loeser, zeit) : null;
            double[]? nebenher = nummer == 0 && VomDauerlauf(plan) is { } n ? MitHilfsspalten(n, ziel, loeser, zeit) : null;
            double[]? start = new[] { jetzt, generiert, nebenher }.OfType<double[]>().Where(w => w.Length == modell.Spalten).MinBy(w => Wert(ziel, w));

            // Die Hauptgruppe rechnet weiter, solange das Programm noch wartet (es wertet vier Minuten ohne Fortschritt als ausgereizt).
            TimeSpan stillstand = TimeSpan.FromSeconds(gruppe.Contains(Kostenkriterium.Spielverteilung) ? 240 : 60);
            Laufzeitregel? regel = laufzeit is null ? null : new Laufzeitregel(laufzeit.Mindestens, TimeSpan.FromMinutes(15), stillstand);
            Action<double[]> zwischen = Zwischen("Feinschliff: " + Name(gruppe[0]));
            if (nummer == 0 && !gruppe.Contains(Kostenkriterium.Spielverteilung) && start is not null && Wert(ziel, start) < 0.5)
            {
                BeweisMelden(gruppe, 0);
            }

            if (nummer == 0 && dauerlauf is null && loeser.Beweiser is { } beweiser && regel is not null && start is not null && Wert(ziel, start) > 0.5 && !gruppe.Contains(Kostenkriterium.Spielverteilung))
            {
                dauerlauf = new Dauerlauf(modell.Kopie(), ziel, beweiser, start, aufhoeren, zwischen, wert => BeweisMelden(gruppe, wert), wert => GruppengrenzeMelden(gruppe, wert), gedaechtnis);
            }

            if (nummer == 0 && dauerlauf is not null && start is not null)
            {
                bool gemeldet = AmZiel();
                vertraut = dauerlauf.Annehmen(start) || !gemeldet;
            }

            (Dauerlauf? daneben, Func<bool>? unterbrechen) = nummer == 0 ? (dauerlauf, (Func<bool>?)AmZiel) : (null, () => VomDauerlauf(plan) is not null || AmZiel());
            double[]? werte = regel is not null && start is not null
                ? Verbessern(ziel, loeser.Nebenher, start, regel, () => startplan?.Invoke() is { Count: > 0 } p ? Reparieren(p, ziel, loeser.Nebenher) : null, zwischen, daneben, unterbrechen)
                : Minimieren(modell, ziel, loeser.Nebenher, zeit, start, aufhoeren, regel, zwischen).Werte ?? start;
            if (werte is null)
            {
                return plan;
            }

            feinzeilen.Add((nummer, modell.Zeilen));
            modell.Zeile(ziel, double.NegativeInfinity, Math.Round(Wert(ziel, werte)));
            return werte;
        }

        // Ob eine Gruppe des Feinschliffs im neuen Plan besser ist (nach einer früheren zählt keine spätere mehr); nach der ersten
        // Runde fehlen dem Plan davor noch die Hilfsspalten, dann gilt er als schlechter.
        bool Besser(double[] vorher, double[] neu) => vorher.Length < neu.Length
            || feinziele.OrderBy(e => e.Key).Select(e => Wert(e.Value, neu).CompareTo(Wert(e.Value, vorher))).FirstOrDefault(v => v != 0) < 0;

        // Ist sonst nichts mehr zu tun, wartet die Rechnung auf den Dauerlauf; true, wenn er einen besseren Plan hat.
        bool AufDauerlaufWarten(double[] plan)
        {
            while (dauerlauf is { Rechnet: true } && VomDauerlauf(plan) is null && !AmZiel() && aufhoeren?.Invoke() != true)
            {
                Thread.Sleep(200);
            }

            return VomDauerlauf(plan) is not null || AmZiel();
        }

        // Die Wünsche noch einmal, solange ihr Bestwert nicht bewiesen ist (die Zeilen des Feinschliffs gelten
        // dafür nicht); null, wenn sie nicht besser werden.
        double[]? WuenscheWeiter(double[] plan)
        {
            Freigeben(0);
            List<(int Spalte, double Faktor)> ziel = kettenziele[2].Ziel;
            Laufzeitregel? regel = laufzeit is null ? null : new Laufzeitregel(laufzeit.Mindestens, TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(90));
            (int schranke, int? gefunden, double[]? werte, _) = Minimieren(modell, ziel, loeser.Nebenher, zeit, plan, aufhoeren, regel, Zwischen("Stufe B noch einmal"));
            (int Schranke, int? Gefunden, bool Bewiesen, double Sekunden) alt = kette[2];
            bool besser = werte is not null && gefunden < alt.Gefunden;
            int? bestes = besser ? gefunden : alt.Gefunden;
            int untere = Math.Max(schranke, alt.Schranke);
            kette[2] = (untere, bestes, bestes == untere, alt.Sekunden);
            summeB = Summe(2);
            if (besser)
            {
                modell.Zeile(ziel, double.NegativeInfinity, bestes!.Value);
            }

            return besser ? werte : null;
        }

        if (nurSummen && gruppenDanach is not null && kette.Count == Stufen && beste is not null && !schnell)
        {
            beste = PflichtNachPreis(einteilung, beste, loeser, fortschritt);
            if (hoechstzahlen is null)
            {
                GrenzlaufBeginnen(null);
            }
            else if (Einhalten(hoechstzahlen, [beste, VomPlan()], loeser, out bool unmoeglich) is { } passend)
            {
                beste = passend;
            }
            else
            {
                fortschritt(new Schrankenfortschritt("Höchstzahlen", 0, 0, null, NurPlan: true) { Unmoeglich = unmoeglich });
                return Fertig(Bericht(beste, []));
            }

            fortschritt(new Schrankenfortschritt("Feinschliff bei festen Wünschen", Stufen, Stufen + 1, Plan(beste), Bericht(beste, [])));
            if (kette[2].Gefunden == 0 && einteilung.StufeVon(Kostenkriterium.DreiTageAbstand) == Stufe.B)
            {
                NieZuEng();
            }

            double[]? naechster = beste;
            wuenscheVersucht |= kette[2].Bewiesen;
            while (naechster is not null)
            {
                beste = naechster;
                feinschliffOffen = false;

                // Nach den Pausen zurück zum Wechsel, solange eine Runde noch etwas bringt (Peter, 23.12.2026: Der Wechsel blieb bei
                // 46 stehen, möglich sind 22). Eine frühere Gruppe geht vor: Für sie darf eine spätere wieder schlechter werden.
                double[] vorher;
                do
                {
                    vorher = beste;
                    for (int i = 0; i < gruppenDanach.Count; i++)
                    {
                        beste = Senken(beste, i);
                    }

                    if (hoechstzahlen is null && dauerlauf is not { Rechnet: true } && feinziele.TryGetValue(0, out List<(int Spalte, double Faktor)>? vorn))
                    {
                        // Ohne Beweis gilt, was der beste Plan dort erreicht.
                        GrenzlaufBeginnen((int)Math.Round(Wert(vorn, beste)));
                    }
                }
                while (aufhoeren?.Invoke() != true && (Besser(vorher, beste) || AufDauerlaufWarten(beste)));

                // Mit neuen Wünschen gilt sein Modell nicht mehr.
                dauerlauf?.Dispose();
                dauerlauf = null;
                naechster = kette[2].Bewiesen || aufhoeren?.Invoke() == true ? null : WuenscheWeiter(beste);
                if (naechster is null && feinschliffOffen)
                {
                    wuenscheVersucht = true;
                    while (feinschliffBeginnt?.Invoke() == false && aufhoeren?.Invoke() != true)
                    {
                        Thread.Sleep(500);
                    }

                    naechster = aufhoeren?.Invoke() == true ? null : beste;
                }
            }
        }

        if (grenzlaeufe.Count > 0)
        {
            fortschritt(new Schrankenfortschritt("Grenzen", 0, 0, null, NurPlan: true) { NurGrenzen = true });
            foreach (Grenzlauf l in grenzlaeufe)
            {
                l.Abwarten();
                l.Dispose();
            }
        }

        if (kette.Count == Stufen && beste is not null && mitStufeC)
        {
            // A und B sind fertig: Bericht mit den Varianten schon jetzt (zum Wählen, während C rechnet).
            fortschritt(new Schrankenfortschritt("Stufe C und Feinschliff", Stufen, Stufen + 1, Plan(beste), Bericht(beste, [])));
            (List<Schrankenstufe> c, double[] plan) = StufeC(einteilung, beste, loeser, zeitC);
            return Fertig(Bericht(plan, c));
        }

        return Fertig(Bericht(beste, []));
    }

    /// <summary>
    /// Alternativen in B (bei festgehaltenem A): je B-Kriterium bleibt es bei seinem Wert allein, und die übrigen B-Verstöße
    /// werden zusammen so klein wie möglich (ab seinem Plan allein, auf eigenen Kopien gleichzeitig). So sieht der
    /// Staffelleiter, was er für ein Kriterium in den anderen bezahlt.
    /// </summary>
    private List<(int Index, double[] Werte)> Alternativen(
        List<(string Stufe, string Name, Kostenkriterium? Kriterium, List<(int Spalte, double Faktor)> Ziel)> einzelne,
        Dictionary<int, (int? Gefunden, double[]? Werte)> alleinB,
        Ganzzahlmodell mitA,
        List<(int Spalte, double Faktor)> summe,
        ISchrankenloeser loeser,
        TimeSpan zeit,
        int[]? nur = null,
        Dictionary<int, double[]>? starts = null)
    {
        int[] b = nur ?? Enumerable.Range(0, einzelne.Count).Where(i => einzelne[i].Stufe[0] == 'B').ToArray();
        if (b.Length < 2)
        {
            return [];
        }

        var kandidaten = new List<(int Index, double[] Start, Ganzzahlmodell Modell)>();
        foreach (int i in b)
        {
            if (alleinB.GetValueOrDefault(i) is { Gefunden: int wert, Werte: double[] allein })
            {
                Ganzzahlmodell kopie = mitA.Kopie();
                kopie.Zeile(Zusammenfassen(einzelne[i].Ziel), double.NegativeInfinity, wert);
                kandidaten.Add((i, starts?.GetValueOrDefault(i) ?? allein, kopie));
            }
        }

        var ergebnis = new (int Schranke, int? Gefunden, double[]? Werte, bool Unloesbar)[kandidaten.Count];
        var optionen = new ParallelOptions { MaxDegreeOfParallelism = Rechnerausstattung.HighsGleichzeitig };
        System.Threading.Tasks.Parallel.For(0, kandidaten.Count, optionen, j =>
            ergebnis[j] = Minimieren(kandidaten[j].Modell, summe, loeser, zeit, kandidaten[j].Start, aufhoeren, laufzeit));
        return kandidaten.Select((k, j) => (k.Index, ergebnis[j].Werte ?? k.Start)).ToList();
    }

    /// <summary>
    /// Bei der Wertung wie Meinl kosten die Verstöße gegen die Pflicht nicht gleich viel (<see cref="Meinlwertung.Pflichtpreis"/>). Unter den
    /// Plänen mit gleich vielen gilt hier die billigste Mischung, und dabei bleibt es (01.01.2027, Verbandsliga Süd-West: Mit einer
    /// Heimkoppel und drei Pflichtspielen statt zwei und zwei kam kein Lauf unter 1.067.687 Punkte, mit der billigeren sind es 936.695).
    /// </summary>
    private double[] PflichtNachPreis(Stufeneinteilung einteilung, double[] beste, ISchrankenloeser loeser, Action<Schrankenfortschritt> fortschritt)
    {
        if (!d.WieMeinl || aufhoeren?.Invoke() == true)
        {
            return beste;
        }

        List<(int Spalte, double Faktor)> ziel = Zusammenfassen(einteilung.A
            .Where(Stufeneinteilung.HatAnzahl)
            .SelectMany(k => (Ziel(k) ?? []).Select(e => (e.Spalte, e.Faktor * Meinlwertung.Pflichtpreis(k)))));
        if (ziel.Count == 0 || MitHilfsspalten(beste, ziel, loeser, Stockt) is not { } start || Wert(ziel, start) < 0.5)
        {
            return beste;
        }

        double[] billigste = Minimieren(modell, ziel, loeser, Pflichtpreiszeit, start, aufhoeren).Werte ?? start;
        modell.Zeile(ziel, double.NegativeInfinity, Math.Round(Wert(ziel, billigste)));
        if (Wert(ziel, billigste) < Wert(ziel, start) - 0.5)
        {
            fortschritt(new Schrankenfortschritt("Pflicht nach Preis", 0, 0, Plan(billigste), NurPlan: true));
        }

        return billigste;
    }

    /// <summary>
    /// Ein Plan mit den Hilfsspalten eines neuen Ziels (Ansetzungen fest); <c>null</c>, wenn er die festgehaltenen Stufen nicht
    /// einhält.
    /// </summary>
    private double[]? MitHilfsspalten(double[] plan, List<(int Spalte, double Faktor)> ziel, ISchrankenloeser loeser, TimeSpan zeit, bool ohneWarten = false)
    {
        Ganzzahlmodell kopie = modell.Kopie();
        foreach (int spalte in termine.Select(t => t.Spalte).Concat(ohneTermin.Select(u => u.Spalte)))
        {
            double wert = Math.Round(plan[spalte]);
            kopie.Zeile([spalte], wert, wert);
        }

        return Minimieren(kopie, ziel, loeser, zeit, aufhoeren: aufhoeren, ohneWarten: ohneWarten).Werte;
    }

    /// <summary>
    /// Die Proben der schnellen Schranke: je Kriterium der Stufe C, das das Modell kennt und im Plan Verstöße hat, so wenige wie
    /// möglich bei festgehaltenem A und B (gleichzeitig auf Kopien, Start ist der beste Plan).
    /// </summary>
    private List<Kriteriumsprobe> Proben(Stufeneinteilung einteilung, double[] beste, ISchrankenloeser loeser, TimeSpan zeit)
    {
        if (zeit <= TimeSpan.Zero)
        {
            return [];
        }

        var ziele = einteilung.C
            .Where(k => Stufeneinteilung.HatAnzahl(k) && !ZuSchwerInC(k))
            .Select(k => (Kriterium: k, Ziel: Ziel(k)))
            .Where(e => e.Ziel is { Count: > 0 })
            .Select(e => (e.Kriterium, Ziel: Zusammenfassen(e.Ziel!)))
            .ToList();
        if (ziele.Count == 0 || aufhoeren?.Invoke() == true)
        {
            return [];
        }

        // Die neuen Hilfsspalten im besten Plan ergänzen (Ansetzungen fest).
        double[] start = beste;
        if (start.Length < modell.Spalten)
        {
            start = MitHilfsspalten(start, Zusammenfassen(ziele.SelectMany(z => z.Ziel)), loeser, zeit) ?? start;
        }

        if (start.Length < modell.Spalten)
        {
            return [];
        }

        var mitVerstoss = ziele.Where(z => Wert(z.Ziel, start) > 0.5).ToList();
        (int Schranke, int? Gefunden, double[]? Werte, bool Unloesbar)[] ergebnisse = Parallel(_ => modell.Kopie(), [.. mitVerstoss.Select(z => z.Ziel)], loeser, zeit, aufhoeren, start);
        return [.. mitVerstoss.Select((z, i) => new Kriteriumsprobe(
            z.Kriterium,
            (int)Math.Round(Wert(z.Ziel, start)),
            ergebnisse[i].Gefunden,
            ergebnisse[i].Schranke,
            ergebnisse[i].Werte is { } w ? Plan(w) : []))];
    }

    /// <summary>
    /// Nach A und B (festgehalten): je C-Kriterium, das das Modell kennt, der bestmögliche Wert (gleichzeitig auf Kopien) und
    /// parallel dazu der Feinschliff des Startplans, der sie gewichtet in der Reihenfolge der Einteilung verbessert.
    /// </summary>
    private (List<Schrankenstufe> Stufen, double[] Plan) StufeC(Stufeneinteilung einteilung, double[] beste, ISchrankenloeser loeser, TimeSpan zeit)
    {
        // Der Heim/Auswärts-Wechsel im Fenster ist ohne Zustände je Spieltag leicht genug (Peter, 01.12.2026); der strenge
        // Wechsel brachte in 20 s keine Verbesserung und bleibt dem Automodus (ZuSchwerInC). Abstand H/A und Setzliste (genau):
        // Ihre Grenzen werden berechnet, der Feinschliff lässt sie aus.
        var c = einteilung.C
            .Select((k, i) => (Kriterium: k, Stufe: "C" + (i + 1).ToString(CultureInfo.InvariantCulture), Ziel: ZuSchwerInC(k) ? null : Ziel(k)))
            .Where(e => e.Ziel is { Count: > 0 })
            .Select(e => (e.Kriterium, e.Stufe, Ziel: Zusammenfassen(e.Ziel!)))
            .ToList();
        if (c.Count == 0)
        {
            return ([], beste);
        }

        var fein = new List<(int Spalte, double Faktor)>();
        double gewicht = 8;
        foreach ((Kostenkriterium k, _, List<(int Spalte, double Faktor)> ziel) in c)
        {
            if (k is Kostenkriterium.AbstandHeimAuswaerts or Kostenkriterium.Setzliste)
            {
                continue;
            }

            fein.AddRange(ziel.Select(e => (e.Spalte, e.Faktor * gewicht)));
            gewicht = Math.Max(1, gewicht / 2);
        }

        Ganzzahlmodell feinModell = modell.Kopie();
        var uhr = Stopwatch.StartNew();
        double[] plan = beste;
        (int Schranke, int? Gefunden, double[]? Werte, bool Unloesbar)[] werte = [];
        System.Threading.Tasks.Parallel.Invoke(
            () => werte = Parallel(_ => modell.Kopie(), c.Select(e => e.Ziel).ToList(), loeser, zeit, aufhoeren),
            () => plan = Feinschliff(feinModell, Zusammenfassen(fein), beste, loeser, zeit));
        hinweise.Add("Startplan zusätzlich verbessert in: " + string.Join(", ", c.Select(e => e.Kriterium).Where(k => k is not (Kostenkriterium.AbstandHeimAuswaerts or Kostenkriterium.Setzliste))) + ".");
        List<Schrankenstufe> stufen = c.Select((e, i) => new Schrankenstufe(
            e.Stufe, e.Kriterium.ToString(), werte[i].Schranke, werte[i].Gefunden, werte[i].Gefunden == werte[i].Schranke, uhr.Elapsed.TotalSeconds, e.Kriterium, -1)).ToList();
        return (stufen, plan);
    }

    /// <summary>Termine, ein Termin je Wunschtermin, ein Spiel je Mannschaft und Tag, Runden der Paarungen.</summary>
    private void Grundmodell()
    {
        var jeSpiel = new List<int>[d.SpielHeim.Length];
        for (int s = 0; s < d.SpielHeim.Length; s++)
        {
            int heim = d.SpielHeim[s];
            var eintraege = new List<int>();
            jeSpiel[s] = eintraege;
            for (int w = d.WunschStart[heim]; w < d.WunschStart[heim + 1]; w++)
            {
                if (!d.WunschInPlanung[w] || d.WunschSpielfrei[w])
                {
                    continue;
                }

                int i = termine.Count;
                termine.Add((modell.Spalte(0), s, w));
                jeMannschaft[heim].Add(i);
                jeMannschaft[d.SpielGast[s]].Add(i);
                if (!jeWunsch.TryGetValue(w, out List<int>? liste))
                {
                    jeWunsch[w] = liste = [];
                }

                liste.Add(i);
                eintraege.Add(termine[i].Spalte);
            }
        }

        if (d.Rundenplanung == Rundenplanung.Beide)
        {
            // Jedes Spiel bekommt einen Termin.
            for (int s = 0; s < jeSpiel.Length; s++)
            {
                SpielOderOhneTermin(s, jeSpiel[s]);
            }

            // Vorgabespiele (predefinedgames) bleiben mit Paarung, Datum und Uhrzeit: genau dieser Termin ist festgelegt.
            foreach (FesterTermin v in d.Vorgegeben)
            {
                int spalte = termine.First(t => d.SpielHeim[t.Spiel] == v.Heim && d.SpielGast[t.Spiel] == v.Gast
                    && Math.Abs(d.WunschDatum[t.Wunsch] - v.Datum) < 1e-4).Spalte;
                modell.Zeile([spalte], 1, 1);
            }
        }
        else
        {
            // Halbrunde, nur Vor- oder Rückrunde: je Paarung die Hälfte ihrer Spiele (eins, bei Doppelrunde zwei). Die Richtung ist
            // frei, je Richtung aber höchstens so viele, wie nach den festen Spielen (bei der Rückrunde die Vorrunde aus dem bestehenden
            // Plan) noch offen sind; ist eine Richtung ausgeschöpft, ist die andere gesetzt.
            for (int h = 0; h < d.N; h++)
            {
                for (int g = h + 1; g < d.N; g++)
                {
                    int[] hin = d.Paarung[(h * d.N) + g];
                    int[] rueck = d.Paarung[(g * d.N) + h];
                    int hinOffen = Math.Max(0, hin.Length - feste.Count(f => f.Heim == h && f.Gast == g));
                    int rueckOffen = Math.Max(0, rueck.Length - feste.Count(f => f.Heim == g && f.Gast == h));
                    int[] erlaubt = [.. hin.Take(hinOffen), .. rueck.Take(rueckOffen)];
                    foreach (int s in hin.Concat(rueck).Except(erlaubt).Where(s => jeSpiel[s].Count > 0))
                    {
                        modell.Zeile(jeSpiel[s], 0, 0);
                    }

                    int anzahl = Math.Min((hin.Length + rueck.Length) / 2, erlaubt.Length);
                    if (anzahl > 0)
                    {
                        SpieleOderOhneTermin(erlaubt, erlaubt.SelectMany(s => jeSpiel[s]).ToList(), anzahl);
                    }
                }
            }

            // Vorgabespiele in der geplanten Runde bleiben an ihrem Termin (wie bei Hin- und Rückrunde).
            foreach (FesterTermin v in d.Vorgegeben)
            {
                int spalte = termine.First(t => d.SpielHeim[t.Spiel] == v.Heim && d.SpielGast[t.Spiel] == v.Gast
                    && Math.Abs(d.WunschDatum[t.Wunsch] - v.Datum) < 1e-4).Spalte;
                modell.Zeile([spalte], 1, 1);
            }
        }

        // Ein Wunschtermin nimmt ein Spiel auf.
        foreach (List<int> liste in jeWunsch.Values.Where(l => l.Count > 1))
        {
            modell.Zeile(liste.Select(i => termine[i].Spalte), 0, 1);
        }

        // Eine Mannschaft spielt höchstens einmal am Tag – außer bei Koppelterminen nach den Regeln des Originals.
        bool koppel = d.HatKoppeltermine || d.HatAuswaertsKoppeltermine;
        for (int t = 0; t < d.N; t++)
        {
            foreach (IGrouping<int, int> tag in jeMannschaft[t].GroupBy(i => d.WunschTag[termine[i].Wunsch]).Where(g => g.Count() > 1))
            {
                if (koppel)
                {
                    KoppelTag(t, tag.ToList());
                }
                else
                {
                    modell.Zeile(tag.Select(i => termine[i].Spalte), 0, 1);
                }
            }

            if (d.MindestpauseHeimAuswaerts > 0)
            {
                PauseHeimAuswaerts(t);
            }
        }

        Paarungen();
    }

    /// <summary>Genau eine der Termin-Spalten oder „ohne Termin“ (steht für <paramref name="spiel"/>).</summary>
    private void SpielOderOhneTermin(int spiel, List<int> spalten)
    {
        int ohne = modell.Zahl(0, 1);
        ohneTermin.Add((ohne, spiel));
        modell.Zeile([.. spalten, ohne], 1, 1);
    }

    /// <summary>
    /// Genau <paramref name="anzahl"/> der Termin-Spalten oder „ohne Termin“ (je fehlendem Spiel eine Spalte, sie stehen für die
    /// ersten <paramref name="anzahl"/> Spiele aus <paramref name="spiele"/>). Mit einem Spiel wie <see cref="SpielOderOhneTermin"/>.
    /// </summary>
    private void SpieleOderOhneTermin(int[] spiele, List<int> spalten, int anzahl)
    {
        if (anzahl == 1)
        {
            SpielOderOhneTermin(spiele[0], spalten);
            return;
        }

        var ohne = new List<int>();
        for (int k = 0; k < anzahl; k++)
        {
            int spalte = modell.Zahl(0, 1);
            ohneTermin.Add((spalte, spiele[k]));
            ohne.Add(spalte);
        }

        modell.Zeile([.. spalten, .. ohne], anzahl, anzahl);
    }

    /// <summary>
    /// Wie <c>KernPlan.IstTerminFrei</c> für zwei Spiele einer Mannschaft am selben Tag: zwei Heimspiele auf Koppelterminen
    /// oder zwei Auswärtsspiele mit passendem Auswärtskoppel-Wunsch, jeweils mindestens 3:30 h auseinander; Heim und
    /// auswärts nie. Eine Zweitzeit gilt nur mit passendem Spiel. Gebündelt je Termin (Heim) bzw. Gastgeber-Termin (auswärts).
    /// </summary>
    private void KoppelTag(int t, List<int> amTag)
    {
        // Je Wunschtermin die Termin-Entscheidungen von t (heim bzw. auswärts beim Gastgeber dieses Termins).
        var heim = amTag.Where(i => d.SpielHeim[termine[i].Spiel] == t).GroupBy(i => termine[i].Wunsch).ToDictionary(g => g.Key, g => g.Select(i => termine[i].Spalte).ToList());
        var aus = amTag.Where(i => d.SpielGast[termine[i].Spiel] == t).GroupBy(i => termine[i].Wunsch).ToDictionary(g => g.Key, g => g.Select(i => termine[i].Spalte).ToList());
        List<int> hw = [.. heim.Keys];
        List<int> aw = [.. aus.Keys];

        bool HeimPasst(int w1, int w2) =>
            Math.Abs(d.WunschDatum[w1] - d.WunschDatum[w2]) >= DelphiDatum.MinGameDistance
            && Terminoptionen.IstKoppel(d.WunschOptionen[w1]) && Terminoptionen.IstKoppel(d.WunschOptionen[w2]);
        bool AusPasst(int w1, int w2) =>
            Math.Abs(d.WunschDatum[w1] - d.WunschDatum[w2]) >= DelphiDatum.MinGameDistance
            && Array.Exists(d.Auswaertskoppeln[t], k => KoppelDatumPasst(k.Art, d.WunschDatum[w1], d.WunschDatum[w2])
                && ((k.A == Gastgeber(w1) && k.B == Gastgeber(w2)) || (k.A == Gastgeber(w2) && k.B == Gastgeber(w1))));

        // Heim und auswärts schließen sich aus: „heute heim“ h ≥ jedes Heimspiel, h + jedes Auswärtsspiel ≤ 1.
        if (hw.Count > 0 && aw.Count > 0)
        {
            int h = modell.Spalte(0);
            foreach (int w in hw)
            {
                modell.Zeile([(h, 1.0), .. heim[w].Select(c => (c, -1.0))], 0, double.PositiveInfinity);
            }

            foreach (int w in aw)
            {
                modell.Zeile([(h, 1.0), .. aus[w].Select(c => (c, 1.0))], double.NegativeInfinity, 1);
            }
        }

        Paare(hw, heim, HeimPasst, Wunschterminoptionen.KoppelZweitzeit);
        Paare(aw, aus, AusPasst, Wunschterminoptionen.AuswaertsKoppelZweitzeit);
    }

    /// <summary>
    /// Wie <c>KernPlan.IstTerminFrei</c> (Peter, 21.12.2026): Ein Heim- und ein Auswärtsspiel der Mannschaft an aufeinanderfolgenden
    /// Tagen, näher als die Mindestpause, schließen sich aus.
    /// </summary>
    private void PauseHeimAuswaerts(int t)
    {
        var termineJeWunsch = jeMannschaft[t].GroupBy(i => (termine[i].Wunsch, Heim: d.SpielHeim[termine[i].Spiel] == t))
            .Select(g => (g.Key.Wunsch, g.Key.Heim, Spalten: g.Select(i => termine[i].Spalte).ToList()))
            .ToList();
        foreach ((int Wunsch, bool Heim, List<int> Spalten) h in termineJeWunsch.Where(e => e.Heim))
        {
            foreach ((int Wunsch, bool Heim, List<int> Spalten) a in termineJeWunsch.Where(e => !e.Heim
                && Math.Abs(d.WunschTag[h.Wunsch] - d.WunschTag[e.Wunsch]) == 1
                && Math.Abs(d.WunschDatum[h.Wunsch] - d.WunschDatum[e.Wunsch]) < d.MindestpauseHeimAuswaerts))
            {
                modell.Zeile([.. h.Spalten, .. a.Spalten], 0, 1);
            }
        }
    }

    private int Gastgeber(int w) => Array.FindLastIndex(d.WunschStart, start => start <= w);

    /// <summary>Unverträgliche Termine schließen sich aus; eine Zweitzeit braucht ein verträgliches Spiel am selben Tag.</summary>
    private void Paare(List<int> termineAmTag, Dictionary<int, List<int>> spalten, Func<int, int, bool> passt, Wunschterminoptionen zweitzeit)
    {
        for (int a = 0; a < termineAmTag.Count; a++)
        {
            int w1 = termineAmTag[a];
            for (int b = a + 1; b < termineAmTag.Count; b++)
            {
                int w2 = termineAmTag[b];
                if (!passt(w1, w2))
                {
                    modell.Zeile([.. spalten[w1], .. spalten[w2]], 0, 1);
                }
            }

            if (Terminoptionen.Hat(d.WunschOptionen[w1], zweitzeit))
            {
                IEnumerable<int> partner = termineAmTag.Where(w2 => w2 != w1 && passt(w1, w2)).SelectMany(w2 => spalten[w2]);
                modell.Zeile([.. spalten[w1].Select(c => (c, 1.0)), .. partner.Select(c => (c, -1.0))], double.NegativeInfinity, 0);
            }
        }
    }

    /// <summary>Hin- und Rückspiel nicht in derselben Runde; bei Doppelrunde dieselbe Richtung nicht in derselben Hälfte.</summary>
    private void Paarungen()
    {
        var jeSpiel = termine.Select((t, i) => (t.Spiel, i)).ToLookup(e => e.Spiel, e => e.i);
        for (int h = 0; h < d.N; h++)
        {
            for (int g = 0; g < d.N; g++)
            {
                int[] hin = d.Paarung[(h * d.N) + g];
                if (h < g)
                {
                    IEnumerable<int> beide = hin.Concat(d.Paarung[(g * d.N) + h]).SelectMany(s => jeSpiel[s]);
                    Gruppen(beide, i => d.WunschRunde[termine[i].Wunsch]);
                }

                if (hin.Length > 1)
                {
                    Gruppen(hin.SelectMany(s => jeSpiel[s]), i => d.WunschRunde[termine[i].Wunsch] / 2);
                }
            }
        }
    }

    private void Gruppen(IEnumerable<int> termin, Func<int, int> schluessel)
    {
        foreach (IGrouping<int, int> gruppe in termin.GroupBy(schluessel).Where(g => g.Count() > 1))
        {
            modell.Zeile(gruppe.Select(i => termine[i].Spalte), 0, 1);
        }
    }

    /// <summary>
    /// Das Ziel eines Kriteriums im Modell (Zahl der Verstöße wie die Bewertung); <c>null</c>, wenn das Modell es nicht kennt.
    /// Für eine Schranke genau (Abstand H/A und Setzliste nach der Reihenfolge der eigenen Spiele, Spieltage); diese Formen
    /// zählen nur Spiele mit Termin und gelten erst, wenn A1 auf 0 festgehalten ist (<see cref="genauMoeglich"/>).
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="naeherung">
    /// Für die Teilneuplanung: Abstand H/A und Setzliste genähert (die genauen Formen machen die Ausschnitte für HiGHS zu
    /// schwer), es sei denn, sie sind ausdrücklich gewünscht.
    /// </param>
    private List<(int Spalte, double Faktor)>? Ziel(Kostenkriterium k, bool naeherung = false) => k switch
    {
        _ when !Stufeneinteilung.Beruecksichtigt(k, d.Optionen) => [],
        Kostenkriterium.AbstandHeimAuswaerts when d.WieMeinl => HinRueckZuNah(),
        Kostenkriterium.LetzterSpieltagLaenge when d.WieMeinl => Schlussspieltag(),
        Kostenkriterium.AbstandHeimAuswaerts when naeherung => AbstandHeimAuswaerts(),
        Kostenkriterium.Setzliste when naeherung => Setzliste(),
        Kostenkriterium.AbstandHeimAuswaerts => genauMoeglich ? AbstandGenau() : null,
        Kostenkriterium.Setzliste => genauMoeglich ? SetzlisteGenau() : null,
        Kostenkriterium.Spielverteilung => Pausen(),
        Kostenkriterium.Spieltaglaenge when naeherung || genauMoeglich => Spieltage()?.Laenge,
        Kostenkriterium.Spieltagueberlappung when naeherung || genauMoeglich => Spieltage()?.Ueberlappung,
        Kostenkriterium.LetzterSpieltagLaenge when naeherung || genauMoeglich => Spieltage()?.LetzteLaenge,
        Kostenkriterium.LetzterSpieltagUeberlappung when naeherung || genauMoeglich => Spieltage()?.LetzteUeberlappung,
        Kostenkriterium.SechzigKilometerRegel => SechzigKilometer(),
        Kostenkriterium.Hallenbelegung => Hallenbelegung(),
        Kostenkriterium.ParalleleSpiele => ParalleleSpiele(),
        Kostenkriterium.Pflichtspieltage => Pflichtspieltage(),
        Kostenkriterium.VereinsinterneSpieleAmAnfang when d.Optionen.VereinsinterneSpieleAmAnfang == Gewichtung.NichtBeruecksichtigen => [],
        Kostenkriterium.VereinsinterneSpieleAmAnfang => VereinsinterneAmAnfang(),
        Kostenkriterium.Sperrtermine => Sperrtermine(viele: false),
        Kostenkriterium.SperrtermineViele => Sperrtermine(viele: true),
        Kostenkriterium.Ausweichtermine => Ausweichtermine(),
        Kostenkriterium.Heimkoppel => Heimkoppel(hart: true),
        Kostenkriterium.HeimkoppelWennMoeglich => Heimkoppel(hart: false),
        Kostenkriterium.Auswaertskoppel => Auswaertskoppel(),
        Kostenkriterium.GleicheHeimtermine => GleicheHeimtermine(),
        Kostenkriterium.ZweiSpieleProWoche => ZweiSpieleProWoche(),
        Kostenkriterium.DreiTageAbstand => DreiTageAbstand(),
        Kostenkriterium.UngleichHeimAuswaerts => UngleichHeimAuswaerts(),
        Kostenkriterium.WechselHeimAuswaerts => [],
        Kostenkriterium.WechselFenster => [.. d.Wechselregel == Wechselregel.Streng ? (strengeZiele ??= StrengerWechsel()).Fenster : WechselFenster()],
        Kostenkriterium.WechselSerie when d.SerieWieMeinl && d.Meinl != Meinlwerte.Mindestabstand => [.. serieWieMeinl ??= StrafferWechsel(wieMeinl: true).Serie],
        Kostenkriterium.WechselSerie => [.. (strengeZiele ??= StrengerWechsel()).Serie],
        _ => null,
    };

    /// <summary>
    /// Feinschliff ab dem besten Plan: erst dessen Ansetzungen festlegen und nur die neuen Hilfsspalten ergänzen (schnell),
    /// dann die Festlegung lösen und mit diesem vollständigen Startpunkt die C-Kriterien verbessern.
    /// </summary>
    private double[] Feinschliff(Ganzzahlmodell m, List<(int Spalte, double Faktor)> ziel, double[] beste, ISchrankenloeser loeser, TimeSpan zeit)
    {
        int erste = m.Zeilen;
        IEnumerable<int> ansetzungen = termine.Select(e => e.Spalte).Concat(ohneTermin.Select(u => u.Spalte));
        foreach (int c in ansetzungen)
        {
            double wert = Math.Round(beste[c]);
            m.Zeile([c], wert, wert);
        }

        (_, int? vorher, double[]? ergaenzt, _) = Minimieren(m, ziel, loeser, zeit, aufhoeren: aufhoeren);
        for (int r = erste; r < m.Zeilen; r++)
        {
            m.ZeileGrenzen(r, 0, 1);
        }

        if (ergaenzt is null)
        {
            hinweise.Add("Feinschliff: Ergänzen der Hilfsspalten ohne Ergebnis.");
            return beste;
        }

        (_, int? nachher, double[]? besser, _) = Minimieren(m, ziel, loeser, zeit, ergaenzt, aufhoeren);
        hinweise.Add($"Feinschliff (gewichtete C-Verstöße): {vorher} → {nachher?.ToString(CultureInfo.InvariantCulture) ?? "–"}.");
        return besser ?? ergaenzt;
    }

    /// <summary>Wie <c>KernPlan.GleicheHeimtermine</c>: je Heimspiel die gewünschten Nachbar-Heimspiele, die an dem Tag fehlen.</summary>
    private List<(int Spalte, double Faktor)> GleicheHeimtermine()
    {
        List<(int Spalte, double Faktor)> ziel = Vereinswuensche();
        ziel.AddRange(termine
            .Where(e => d.GleicheHeimtageTeams[d.SpielHeim[e.Spiel]].Length > 0)
            .Select(e =>
            {
                int t = d.SpielHeim[e.Spiel];
                int tag = d.WunschTag[e.Wunsch];
                int[] teams = d.GleicheHeimtageTeams[t];
                if (!d.Nachbarspiele[t].TryGetValue(tag, out Nachbarspiel[]? liste))
                {
                    return (e.Spalte, (double)teams.Length);
                }

                int fehlend = teams.Count(team => !Array.Exists(liste, n => n.IstHeimspiel && n.ParalleleHeimspiele && n.Tag == tag && n.Schluessel == team));
                return (e.Spalte, (double)fehlend);
            })
            .Where(e => e.Item2 > 0));
        return ziel;
    }

    /// <summary>
    /// Wie <c>KernPlan.VereinswunschVerstoesse</c>: „zusammen mit“ – je Heimtag der anderen Mannschaft eine Spalte, die 1 ist, wenn das
    /// eigene Heimspiel fehlt; „im Wechsel mit“ – 1, wenn beide am selben Tag Heimspiel haben, in derselben Staffel 1, wenn beide am
    /// selben Tag spielen (nicht gegeneinander).
    /// </summary>
    private List<(int Spalte, double Faktor)> Vereinswuensche()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        for (int t = 0; t < d.N; t++)
        {
            foreach (int tag in d.ZusammenTage[t])
            {
                Fehlt(t, tag, null);
            }

            foreach (int tag in d.WechselTage[t])
            {
                ziel.AddRange(Heimspiele(t, tag).Select(s => (s, 1.0)));
            }

            foreach (int p in d.ZusammenTeams[t])
            {
                foreach (int tag in Heimtage(p))
                {
                    Fehlt(t, tag, Heimspiele(p, tag));
                }
            }

            foreach (int p in d.WechselTeams[t])
            {
                ILookup<int, int> eigene = SpieleOhne(t, p);
                ILookup<int, int> andere = SpieleOhne(p, t);
                foreach (int tag in eigene.Select(g => g.Key).Where(andere.Contains).ToList())
                {
                    // z ≥ t spielt + p spielt − 1; ohne Koppeltermine spielt jede höchstens einmal am Tag, das ist genauer.
                    int z = modell.Spalte(0);
                    IEnumerable<(int Spalte, double Faktor)> spielen = d.HatKoppeltermine || d.HatAuswaertsKoppeltermine
                        ? [(Tagesart(eigene[tag]), -1), (Tagesart(andere[tag]), -1)]
                        : eigene[tag].Concat(andere[tag]).Select(i => (termine[i].Spalte, -1.0));
                    modell.Zeile([(z, 1), .. spielen], -1, double.PositiveInfinity);
                    ziel.Add((z, 1));
                }
            }
        }

        return ziel;

        // z ≥ Heimspiel der anderen Mannschaft (ohne Angabe: 1) − eigene Heimspiele
        void Fehlt(int t, int tag, List<int>? andere)
        {
            int z = modell.Spalte(0);
            modell.Zeile([(z, 1), .. Heimspiele(t, tag).Select(s => (s, 1.0)), .. (andere ?? []).Select(s => (s, -1.0))], andere is null ? 1 : 0, double.PositiveInfinity);
            ziel.Add((z, 1));
        }

        ILookup<int, int> SpieleOhne(int t, int ohne) => jeMannschaft[t]
            .Where(i => d.SpielHeim[termine[i].Spiel] != ohne && d.SpielGast[termine[i].Spiel] != ohne)
            .ToLookup(i => d.WunschTag[termine[i].Wunsch]);

        IEnumerable<int> Heimtage(int t) => jeMannschaft[t].Where(i => d.SpielHeim[termine[i].Spiel] == t).Select(i => d.WunschTag[termine[i].Wunsch]).Distinct();

        List<int> Heimspiele(int t, int tag) => [.. jeMannschaft[t].Where(i => d.SpielHeim[termine[i].Spiel] == t && d.WunschTag[termine[i].Wunsch] == tag).Select(i => termine[i].Spalte)];
    }

    /// <summary>
    /// Gekoppelte Paare von t (zwei Heimspiele auf Koppelterminen höchstens einen Tag auseinander, zwei Auswärtsspiele nach
    /// einem Auswärtskoppel-Wunsch): Spalte ≤ beide Spiele; mit den beiden Tagen. Je Mannschaft einmal angelegt.
    /// </summary>
    private List<(int Spalte, int Tag1, int Tag2)> KoppelPaare(int t)
    {
        if (koppelPaare.TryGetValue(t, out List<(int Spalte, int Tag1, int Tag2)>? fertig))
        {
            return fertig;
        }

        var paare = new List<(int Spalte, int Tag1, int Tag2)>();
        var heim = jeMannschaft[t].Where(i => d.SpielHeim[termine[i].Spiel] == t && Terminoptionen.IstKoppel(d.WunschOptionen[termine[i].Wunsch]))
            .GroupBy(i => termine[i].Wunsch).ToList();
        for (int a = 0; a < heim.Count; a++)
        {
            for (int b = a + 1; b < heim.Count; b++)
            {
                int w1 = heim[a].Key;
                int w2 = heim[b].Key;
                if (Math.Abs(d.WunschTag[w1] - d.WunschTag[w2]) <= 1 && Math.Abs(d.WunschDatum[w1] - d.WunschDatum[w2]) >= DelphiDatum.MinGameDistance)
                {
                    paare.Add(Paar(heim[a].Select(i => termine[i].Spalte), heim[b].Select(i => termine[i].Spalte), d.WunschTag[w1], d.WunschTag[w2]));
                    heimPaare.Add(paare[^1].Spalte);
                    NurNebeneinander(t, paare[^1], heim[a].First(), heim[b].First());
                }
            }
        }

        ILookup<int, int> auswaerts = jeMannschaft[t].Where(i => d.SpielGast[termine[i].Spiel] == t).ToLookup(i => d.SpielHeim[termine[i].Spiel]);
        foreach ((int a, int b, AuswaertsKoppelTyp art) in d.Auswaertskoppeln[t].Where(k => k.A >= 0 && k.B >= 0))
        {
            foreach (int i in auswaerts[a])
            {
                foreach (int j in auswaerts[b].Where(j => KoppelDatumPasst(art, d.WunschDatum[termine[i].Wunsch], d.WunschDatum[termine[j].Wunsch])))
                {
                    paare.Add(Paar([termine[i].Spalte], [termine[j].Spalte], d.WunschTag[termine[i].Wunsch], d.WunschTag[termine[j].Wunsch]));
                    NurNebeneinander(t, paare[^1], i, j);
                }
            }
        }

        koppelPaare[t] = paare;
        return paare;
    }

    private (int Spalte, int Tag1, int Tag2) Paar(IEnumerable<int> erstes, IEnumerable<int> zweites, int tag1, int tag2)
    {
        int paar = modell.Spalte(0);
        modell.Zeile([(paar, 1.0), .. erstes.Select(c => (c, -1.0))], double.NegativeInfinity, 0);
        modell.Zeile([(paar, 1.0), .. zweites.Select(c => (c, -1.0))], double.NegativeInfinity, 0);
        return (paar, Math.Min(tag1, tag2), Math.Max(tag1, tag2));
    }

    /// <summary>
    /// Ein Paar über zwei Tage gilt wie bei <c>KernPlan.Gekoppelt</c> nur, wenn dazwischen kein anderes Spiel der Mannschaft liegt und das
    /// zweite nicht schon mit einem späteren am selben Tag ein Paar ist. Wäre das erste auch mit einem früheren am selben Tag eins, zählt die
    /// Bewertung diese beiden als zu eng; hier sind es dann die beiden Tage, zusammen ebenso viel. Ohne das zählte das Modell an Wochenenden
    /// mit drei Spielen enge Spiele und fehlende Wechsel zu wenig (01.01.2027, Verbandsliga Süd-West: 4 enge Spiele statt 5). Wo mehr Spiele
    /// zusammenkommen, als diese Zeilen kennen, zählt es weiter höchstens zu wenig; als Untergrenze bleibt es gültig.
    /// </summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <param name="paar">Das Paar.</param>
    /// <param name="a">Eine Ansetzung des einen Spiels.</param>
    /// <param name="b">Eine Ansetzung des anderen.</param>
    private void NurNebeneinander(int t, (int Spalte, int Tag1, int Tag2) paar, int a, int b)
    {
        if (paar.Tag1 == paar.Tag2)
        {
            return;
        }

        double Datum(int i) => d.WunschDatum[termine[i].Wunsch];
        int Tag(int i) => d.WunschTag[termine[i].Wunsch];
        (int erstes, int zweites) = Datum(a) < Datum(b) ? (a, b) : (b, a);
        foreach (IGrouping<double, int> uhrzeit in jeMannschaft[t].Where(i => Tag(i) == paar.Tag1 && Datum(i) < Datum(erstes) && Koppelbar(t, i, erstes)).GroupBy(Datum))
        {
            modell.Zeile([(paar.Spalte, 1.0), .. uhrzeit.Select(i => (termine[i].Spalte, 1.0))], double.NegativeInfinity, 1);
        }

        int[] danach = [.. jeMannschaft[t].Where(i => Datum(i) > Datum(erstes) && Tag(i) <= paar.Tag2 + 1)];
        foreach (IGrouping<double, int> uhrzeit in danach.Where(i => Datum(i) < Datum(zweites)).GroupBy(Datum))
        {
            modell.Zeile([(paar.Spalte, 1.0), .. uhrzeit.Select(i => (termine[i].Spalte, 1.0))], double.NegativeInfinity, 1);
        }

        foreach (IGrouping<double, int> uhrzeit in danach.Where(i => Datum(i) > Datum(zweites) && Tag(i) <= paar.Tag2).GroupBy(Datum))
        {
            int[] folgen = [.. uhrzeit.Where(i => Koppelbar(t, zweites, i))];
            if (folgen.Length > 0)
            {
                // Liegt noch eins dazwischen oder ist auch das spätere mit einem danach gekoppelt, sagt die Zeile nichts.
                IEnumerable<int> offen = danach.Where(i => (Datum(i) > Datum(zweites) && Datum(i) < uhrzeit.Key) || (Datum(i) > uhrzeit.Key && Array.Exists(folgen, f => Koppelbar(t, f, i))));
                modell.Zeile([(paar.Spalte, 1.0), .. folgen.Select(i => (termine[i].Spalte, 1.0)), .. offen.Select(i => (termine[i].Spalte, -1.0))], double.NegativeInfinity, 1);
            }
        }
    }

    /// <summary>Wie <c>KernPlan.IstGekoppelt</c>: ob zwei Ansetzungen einer Mannschaft nebeneinander ein Paar wären.</summary>
    private bool Koppelbar(int t, int a, int b)
    {
        (int wa, int wb) = (termine[a].Wunsch, termine[b].Wunsch);
        (int ha, int hb) = (d.SpielHeim[termine[a].Spiel], d.SpielHeim[termine[b].Spiel]);
        if (ha == t && hb == t)
        {
            return Math.Abs(d.WunschTag[wa] - d.WunschTag[wb]) <= 1 && Terminoptionen.IstKoppel(d.WunschOptionen[wa]) && Terminoptionen.IstKoppel(d.WunschOptionen[wb]);
        }

        return ha != t && hb != t && d.Auswaertskoppeln[t].Any(k => k.A >= 0 && k.B >= 0
            && ((k.A == ha && k.B == hb) || (k.A == hb && k.B == ha)) && KoppelDatumPasst(k.Art, d.WunschDatum[wa], d.WunschDatum[wb]));
    }

    /// <summary>
    /// Wie <c>KernPlan.ZweiSpieleDieWoche</c>: je Woche aufeinanderfolgende Spiele, die nicht gekoppelt sind –
    /// mindestens Spiele der Woche − 1 − gekoppelte Paare der Woche.
    /// </summary>
    private List<(int Spalte, double Faktor)> ZweiSpieleProWoche()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        for (int t = 0; t < d.N; t++)
        {
            List<(int Spalte, int Tag1, int Tag2)> paare = KoppelPaare(t);
            foreach (IGrouping<int, int> woche in jeMannschaft[t].GroupBy(i => DelphiDatum.InterneWochennummer(d.WunschTag[termine[i].Wunsch])))
            {
                int w = woche.Key;
                int y = modell.Zahl(0, woche.Count());
                modell.Zeile(
                    [(y, 1.0), .. woche.Select(i => (termine[i].Spalte, -1.0)), .. paare.Where(p => DelphiDatum.InterneWochennummer(p.Tag1) == w && DelphiDatum.InterneWochennummer(p.Tag2) == w).Select(p => (p.Spalte, 1.0))],
                    -1,
                    double.PositiveInfinity);
                ziel.Add((y, 1));
            }
        }

        return ziel;
    }

    /// <summary>
    /// Wie <c>KernPlan.EngeTermine</c>: aufeinanderfolgende Spieltage einer Mannschaft zu eng (<see cref="Abstandsregel"/>), die
    /// nicht gekoppelt sind. „Spielt am Tag“ q ≥ halbe Zahl der Spiele des Tages (höchstens zwei).
    /// </summary>
    private List<(int Spalte, double Faktor)> DreiTageAbstand()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        int reichweite = Abstandsregel.Reichweite(d.Mindestabstand, d.WochenendeDazwischen);
        for (int t = 0; t < d.N; t++)
        {
            List<(int Spalte, int Tag1, int Tag2)> paare = KoppelPaare(t);
            var tage = jeMannschaft[t].GroupBy(i => d.WunschTag[termine[i].Wunsch]).OrderBy(g => g.Key).ToList();
            var q = new Dictionary<int, int>();
            foreach (IGrouping<int, int> tag in tage)
            {
                int spielt = modell.Spalte(0);
                q[tag.Key] = spielt;
                modell.Zeile([(spielt, 2.0), .. tag.Select(i => (termine[i].Spalte, -1.0))], 0, double.PositiveInfinity);
                modell.Zeile([(spielt, 1.0), .. tag.Select(i => (termine[i].Spalte, -1.0))], double.NegativeInfinity, 0);
            }

            for (int a = 0; a < tage.Count; a++)
            {
                for (int b = a + 1; b < tage.Count && tage[b].Key - tage[a].Key <= reichweite; b++)
                {
                    int d1 = tage[a].Key;
                    int d2 = tage[b].Key;
                    if (!Abstandsregel.ZuEng(d1, d2, d.Mindestabstand, d.WochenendeDazwischen))
                    {
                        continue;
                    }

                    // z ≥ q(d1) + q(d2) − 1 − Spieltage dazwischen − gekoppelte Paare dieser beiden Tage
                    int z = modell.Spalte(0);
                    var zeile = new List<(int Spalte, double Faktor)> { (z, 1), (q[d1], -1), (q[d2], -1) };
                    zeile.AddRange(tage.Skip(a + 1).Take(b - a - 1).Select(g => (q[g.Key], 1.0)));
                    zeile.AddRange(paare.Where(p => (!engeNachTagen || !heimPaare.Contains(p.Spalte)) && p.Tag1 == d1 && p.Tag2 == d2).Select(p => (p.Spalte, 1.0)));
                    modell.Zeile(zeile, -1, double.PositiveInfinity);
                    if (engeNachTagen && d1 % 7 == 0 && d2 == d1 + 1)
                    {
                        // Auswärts am Samstag und am Sonntag ohne Koppelwunsch (KernPlan.EngePaare).
                        int x = modell.Spalte(0);
                        int aus1 = Tagesart(tage[a].Where(i => d.SpielGast[termine[i].Spiel] == t));
                        int aus2 = Tagesart(tage[b].Where(i => d.SpielGast[termine[i].Spiel] == t));
                        modell.Zeile([(x, 1.0), (aus1, -1.0), (aus2, -1.0), .. paare.Where(p => p.Tag1 == d1 && p.Tag2 == d2 && !heimPaare.Contains(p.Spalte)).Select(p => (p.Spalte, 1.0))], -1, double.PositiveInfinity);
                        ziel.Add((x, Meinlwertung.AuswaertsAmWochenende));
                    }

                    ziel.Add((z, engeNachTagen ? Meinlwertung.DichterAbstand(d2 - d1, d.Mindestabstand, d.WochenendeDazwischen) : 1));
                }
            }
        }

        return ziel;
    }

    /// <summary>
    /// Nur wenn alle Wünsche erfüllt sind (B = 0, auch der Mindestabstand): höchstens ein Spiel in jeder Folge von Tagen, die
    /// untereinander zu eng liegen. Das folgt schon aus den Zeilen von <see cref="DreiTageAbstand"/>, hilft dem Löser aber sehr
    /// (23.12.2026). Mannschaften mit möglichen Paaren bleiben außen vor.
    /// </summary>
    private void NieZuEng()
    {
        for (int t = 0; t < d.N; t++)
        {
            if (KoppelPaare(t).Count > 0)
            {
                continue;
            }

            var tage = jeMannschaft[t].GroupBy(i => d.WunschTag[termine[i].Wunsch]).OrderBy(g => g.Key).ToList();
            for (int a = 0; a < tage.Count; a++)
            {
                IEnumerable<int> folge = tage.Skip(a)
                    .TakeWhile(g => g.Key == tage[a].Key || Abstandsregel.ZuEng(tage[a].Key, g.Key, d.Mindestabstand, d.WochenendeDazwischen))
                    .SelectMany(g => g.Select(i => termine[i].Spalte));
                modell.Zeile([.. folge], double.NegativeInfinity, 1);
            }
        }
    }

    /// <summary>
    /// Heim/Auswärts-Wechsel im Fenster wie <c>KernPlan.WechselFenster</c> (Peter, 01.12.2026,
    /// <see cref="Kostenkriterium.WechselFenster"/>): je Kalenderwoche der Mannschaft ihre Heimtermine H und Auswärtstermine A
    /// (spielt an einem Tag zu Hause bzw. auswärts, ohne das zweite Spiel eines gekoppelten Paars über zwei Tage), die Zwischensumme
    /// Q = Σ (H − A) und je Fenster aus bis zu <c>KernPlan.FensterWochen</c> Wochen, das mit einer Woche mit Heimtermin endet:
    /// e ≥ Q(Ende) − Q(davor) − 1 − M·(1 − „Heimtermin in der Woche“), ebenso für Auswärtstermine. Wochen statt Tage halten das
    /// Modell klein (Kreisklassen spielen auch unter der Woche). Die langen
    /// Serien zählt <see cref="StrengerWechsel"/>.
    /// </summary>
    private List<(int Spalte, double Faktor)> WechselFenster()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        for (int t = 0; t < d.N; t++)
        {
            List<(int Spalte, int Tag1, int Tag2)> paare = KoppelPaare(t);
            var wochen = jeMannschaft[t]
                .GroupBy(i => d.WunschTag[termine[i].Wunsch])
                .GroupBy(g => Woche(g.Key))
                .OrderBy(w => w.Key)
                .ToList();
            int versatz = jeMannschaft[t].Select(i => d.WunschTag[termine[i].Wunsch]).Distinct().Count();
            int[] woche = new int[wochen.Count];
            int[] tageDerWoche = new int[wochen.Count];
            int[] q = new int[wochen.Count];
            int[] heimWoche = new int[wochen.Count];
            int[] auswaertsWoche = new int[wochen.Count];
            for (int w = 0; w < wochen.Count; w++)
            {
                woche[w] = wochen[w].Key;
                tageDerWoche[w] = wochen[w].Count();
                q[w] = modell.Zahl(0, 2 * versatz);
                heimWoche[w] = modell.Spalte(0);
                auswaertsWoche[w] = modell.Spalte(0);
                List<(int Spalte, double Faktor)> schritt = [(q[w], 1.0)];
                List<(int Spalte, double Faktor)> heimTermine = [];
                List<(int Spalte, double Faktor)> auswaertsTermine = [];
                if (w > 0)
                {
                    schritt.Add((q[w - 1], -1.0));
                }

                foreach (IGrouping<int, int> tag in wochen[w])
                {
                    int h = Tagesart(tag.Where(i => d.SpielHeim[termine[i].Spiel] == t));
                    int a = Tagesart(tag.Where(i => d.SpielGast[termine[i].Spiel] == t));

                    // Das zweite Spiel eines gekoppelten Paars über zwei Tage ist kein eigener Termin.
                    int dieserTag = tag.Key;
                    int[] endet = [.. paare.Where(p => p.Tag2 == dieserTag && p.Tag1 < p.Tag2).Select(p => p.Spalte)];
                    List<(int Spalte, double Faktor)> heim = [(h, 1.0), .. endet.Where(heimPaare.Contains).Select(p => (p, -1.0))];
                    List<(int Spalte, double Faktor)> auswaerts = [(a, 1.0), .. endet.Where(p => !heimPaare.Contains(p)).Select(p => (p, -1.0))];
                    schritt.AddRange(heim.Select(e => (e.Spalte, -e.Faktor)));
                    schritt.AddRange(auswaerts);
                    heimTermine.AddRange(heim);
                    auswaertsTermine.AddRange(auswaerts);

                    // „Heimtermin in der Woche“ ≥ jeder Heimtermin der Woche (ebenso auswärts).
                    modell.Zeile([(heimWoche[w], 1.0), .. heim.Select(e => (e.Spalte, -e.Faktor))], 0, double.PositiveInfinity);
                    modell.Zeile([(auswaertsWoche[w], 1.0), .. auswaerts.Select(e => (e.Spalte, -e.Faktor))], 0, double.PositiveInfinity);
                }

                // Q(w) = Q(w − 1) + Σ (H − A) der Woche; vor der ersten Woche ist Q = K (damit Q nicht negativ wird).
                double rest = w > 0 ? 0 : versatz;
                modell.Zeile(Zusammenfassen(schritt), rest, rest);

                // Ohne Termin der Art auch kein „Termin in der Woche“.
                modell.Zeile([(heimWoche[w], 1.0), .. heimTermine.Select(e => (e.Spalte, -e.Faktor))], double.NegativeInfinity, 0);
                modell.Zeile([(auswaertsWoche[w], 1.0), .. auswaertsTermine.Select(e => (e.Spalte, -e.Faktor))], double.NegativeInfinity, 0);
            }

            for (int w = 0; w < wochen.Count; w++)
            {
                int erste = w;
                while (erste > 0 && woche[w] - woche[erste - 1] < KernPlan.FensterWochen)
                {
                    erste--;
                }

                int tage = Enumerable.Range(erste, w - erste + 1).Sum(i => tageDerWoche[i]);
                int eh = modell.Zahl(0, tage);
                int ea = modell.Zahl(0, tage);
                ziel.Add((eh, 1));
                ziel.Add((ea, 1));
                for (int w1 = w; w1 >= erste; w1--)
                {
                    // Höchstens so viel Überschuss, wie das Fenster Tage hat.
                    int m = Enumerable.Range(w1, w - w1 + 1).Sum(i => tageDerWoche[i]);

                    // Σ = Q(w) − Q(w1 − 1); vor der ersten Woche ist Q = K (feste Zahl, wandert in die Grenze).
                    List<(int Spalte, double Faktor)> summe = [(q[w], 1.0)];
                    double vorher = versatz;
                    if (w1 > 0)
                    {
                        summe.Add((q[w1 - 1], -1.0));
                        vorher = 0;
                    }

                    // Heimüberschuss über das Erlaubte (KernPlan.FensterUeberhang): e ≥ Σ − u − m·(1 − H) ⇔ e − Σ − m·H ≥ −u − m
                    // (− K, wenn das Fenster mit der ersten Woche beginnt).
                    int u = KernPlan.FensterUeberhang;
                    modell.Zeile([(eh, 1.0), .. summe.Select(e => (e.Spalte, -e.Faktor)), (heimWoche[w], -m)], -u - m - vorher, double.PositiveInfinity);

                    // Auswärtsüberschuss: e ≥ −Σ − u − m·(1 − A).
                    modell.Zeile([(ea, 1.0), .. summe, (auswaertsWoche[w], -m)], -u - m + vorher, double.PositiveInfinity);
                }
            }
        }

        return ziel;
    }

    /// <summary>
    /// Wie <c>KernPlan.WechselHeimAuswaerts</c> (Anzahl) mit dem Zuschlag der Bewertung (<see cref="Zusatzverstoesse.Wechselzuschlag"/>):
    /// aufeinanderfolgende Spiele derselben Art (heim–heim, auswärts–auswärts), die nicht gekoppelt sind – das k-te solche Spiel
    /// einer Folge zählt k. Je Spieltag der Mannschaft: heim h, auswärts a, „schon gespielt“ G, „letztes Spiel heim“ L und die
    /// Länge F der laufenden Folge (gekoppelte Spiele und Tage ohne Spiel lassen sie stehen, ein Wechsel setzt sie auf 0).
    /// Die strenge Wechselregel (<c>KernPlan.StrengerWechsel</c>, Peter, 14.12.2026), getrennt nach Wiederholungen und Serien (ab dem
    /// dritten Spiel derselben Art; Peter, 23.12.2026).
    /// </summary>
    private (List<(int Spalte, double Faktor)> Fenster, List<(int Spalte, double Faktor)> Serie) StrengerWechsel()
    {
        if (straff || d.Meinl == Meinlwerte.Mindestabstand)
        {
            return StrafferWechsel(wieMeinl: d.Meinl == Meinlwerte.Mindestabstand);
        }

        var ziel = new List<(int Spalte, double Faktor)>();
        var serie = new List<(int Spalte, double Faktor)>();
        for (int t = 0; t < d.N; t++)
        {
            List<(int Spalte, int Tag1, int Tag2)> paare = KoppelPaare(t);
            int vorG = -1;
            int vorL = -1;
            int vorF = -1;
            var tage = jeMannschaft[t].GroupBy(i => d.WunschTag[termine[i].Wunsch]).OrderBy(g => g.Key).ToList();
            int m = Math.Max(1, tage.Count);
            foreach (IGrouping<int, int> tag in tage)
            {
                int h = Tagesart(tag.Where(i => d.SpielHeim[termine[i].Spiel] == t));
                int a = Tagesart(tag.Where(i => d.SpielGast[termine[i].Spiel] == t));
                int g = modell.Spalte(0);
                int l = modell.Spalte(0);

                // G: schon gespielt; L: letztes Spiel war ein Heimspiel (bis einschließlich heute).
                modell.Zeile([(g, 1.0), (h, -1.0)], 0, double.PositiveInfinity);
                modell.Zeile([(g, 1.0), (a, -1.0)], 0, double.PositiveInfinity);
                modell.Zeile([(l, 1.0), (h, -1.0)], 0, double.PositiveInfinity);
                modell.Zeile([(l, 1.0), (a, 1.0)], double.NegativeInfinity, 1);
                if (vorG < 0)
                {
                    modell.Zeile([(g, 1.0), (h, -1.0), (a, -1.0)], double.NegativeInfinity, 0);
                    modell.Zeile([(l, 1.0), (h, -1.0)], double.NegativeInfinity, 0);
                }
                else
                {
                    modell.Zeile([(g, 1.0), (vorG, -1.0)], 0, double.PositiveInfinity);
                    modell.Zeile([(g, 1.0), (vorG, -1.0), (h, -1.0), (a, -1.0)], double.NegativeInfinity, 0);
                    modell.Zeile([(l, 1.0), (vorL, -1.0), (a, 1.0)], 0, double.PositiveInfinity);
                    modell.Zeile([(l, 1.0), (vorL, -1.0), (h, -1.0)], double.NegativeInfinity, 0);

                    // Gleiche Art wie das letzte Spiel, abzüglich gekoppelter Paare, die heute enden.
                    List<(int Spalte, double Faktor)> gekoppelt = paare.Where(p => p.Tag2 == tag.Key && p.Tag1 < p.Tag2).Select(p => (p.Spalte, 1.0)).ToList();
                    int sh = modell.Spalte(0);
                    modell.Zeile([(sh, 1.0), (h, -1.0), (vorL, -1.0), .. gekoppelt], -1, double.PositiveInfinity);
                    int sa = modell.Spalte(0);
                    modell.Zeile([(sa, 1.0), (a, -1.0), (vorG, -1.0), (vorL, 1.0), .. gekoppelt], -1, double.PositiveInfinity);

                    // Die Folge beginnt nur nach einem Wechsel neu: heute heim nach auswärts (w1) oder auswärts nach heim (w2).
                    int w1 = modell.Spalte(0);
                    modell.Zeile([(w1, 1.0), (h, -1.0)], double.NegativeInfinity, 0);
                    modell.Zeile([(w1, 1.0), (vorL, 1.0)], double.NegativeInfinity, 1);
                    int w2 = modell.Spalte(0);
                    modell.Zeile([(w2, 1.0), (a, -1.0)], double.NegativeInfinity, 0);
                    modell.Zeile([(w2, 1.0), (vorL, -1.0)], double.NegativeInfinity, 0);

                    // F ≥ F(vorher) + sh + sa − m·(w1 + w2); das Spiel kostet F − 1 als Serie, wenn es eins derselben Art ist.
                    int f = modell.Zahl(0, m);
                    List<(int Spalte, double Faktor)> folge = [(f, 1.0), (sh, -1.0), (sa, -1.0), (w1, m), (w2, m)];
                    if (vorF >= 0)
                    {
                        folge.Add((vorF, -1.0));
                    }

                    modell.Zeile(folge, 0, double.PositiveInfinity);
                    int kosten = modell.Zahl(0, m);
                    modell.Zeile([(kosten, 1.0), (f, -1.0), (sh, -m), (sa, -m)], -m - 1, double.PositiveInfinity);
                    ziel.Add((sh, 1));
                    ziel.Add((sa, 1));
                    serie.Add((kosten, 1));

                    vorF = f;
                }

                vorG = g;
                vorL = l;
            }
        }

        return (ziel, serie);
    }

    /// <summary>
    /// Der strenge Wechsel wie <see cref="StrengerWechsel"/>, aber nur mit Ja/Nein-Spalten und Zeilen aus je zwei bis vier davon
    /// (23.12.2026): Mit der gezählten Folge und ihren großen Faktoren blieb CP-SAT in der Kreisliga B bei 45 stehen, so findet er 22 in
    /// Sekunden. Je Spieltag der Mannschaft: L „letztes Spiel heim“ und W1, W2 „letztes Spiel war mindestens die erste bzw. zweite
    /// Wiederholung derselben Art“. Ab der dritten Wiederholung zählt jede weitere 3 (sonst 4, 5 …); so lange Folgen kommen in guten
    /// Plänen nicht vor. In der Wertung des Meinl-Generators kostet jede Wiederholung nach zwei Spielen derselben Art eine Serie, auch wenn
    /// beide am selben Tag waren (<c>KernPlan.WechselWieMeinl</c>).
    /// </summary>
    private (List<(int Spalte, double Faktor)> Fenster, List<(int Spalte, double Faktor)> Serie) StrafferWechsel(bool wieMeinl)
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        var serie = new List<(int Spalte, double Faktor)>();
        for (int t = 0; t < d.N; t++)
        {
            List<(int Spalte, int Tag1, int Tag2)> paare = KoppelPaare(t);
            int vorL = -1;
            int vorW1 = -1;
            int vorW2 = -1;
            foreach (IGrouping<int, int> tag in jeMannschaft[t].GroupBy(i => d.WunschTag[termine[i].Wunsch]).OrderBy(g => g.Key))
            {
                // Ohne mögliches Paar an diesem Tag gibt es höchstens ein Spiel, dann ist die Spalte genau die Summe.
                bool einzeln = !paare.Exists(p => p.Tag1 == tag.Key && p.Tag2 == tag.Key);
                int h = Tagesart(tag.Where(i => d.SpielHeim[termine[i].Spiel] == t), einzeln);
                int a = Tagesart(tag.Where(i => d.SpielGast[termine[i].Spiel] == t), einzeln);
                int l = modell.Spalte(0);
                modell.Zeile([(l, 1.0), (h, -1.0)], 0, double.PositiveInfinity);
                modell.Zeile([(l, 1.0), (a, 1.0)], double.NegativeInfinity, 1);
                if (vorL < 0)
                {
                    // Vor dem ersten Spiel gibt es keine Wiederholung; die Art davor darf der Löser frei wählen.
                    vorL = l;
                    vorW1 = einzeln || !wieMeinl ? -1 : ZweiAmTag(modell.Spalte(0), t, tag);
                    continue;
                }

                modell.Zeile([(l, 1.0), (vorL, -1.0), (a, 1.0)], 0, double.PositiveInfinity);
                modell.Zeile([(l, 1.0), (vorL, -1.0), (h, -1.0)], double.NegativeInfinity, 0);

                // Wiederholung: dieselbe Art wie das letzte Spiel, außer bei einem gekoppelten Paar, das heute endet.
                List<(int Spalte, double Faktor)> gekoppelt = [.. paare.Where(p => (!wieMeinl || !heimPaare.Contains(p.Spalte)) && p.Tag2 == tag.Key && p.Tag1 < p.Tag2).Select(p => (p.Spalte, 1.0))];
                int w = modell.Spalte(0);
                modell.Zeile([(w, 1.0), (h, -1.0), (vorL, -1.0), .. gekoppelt], -1, double.PositiveInfinity);
                modell.Zeile([(w, 1.0), (a, -1.0), (vorL, 1.0), .. gekoppelt], 0, double.PositiveInfinity);
                ziel.Add((w, 1));

                // Die zweite und jede weitere Wiederholung in Folge zählen je 1 mehr.
                int zweite = Zusammen(w, vorW1);
                if (wieMeinl)
                {
                    vorW1 = Merken(w, vorW1, h, a, gekoppelt);
                    _ = einzeln ? vorW1 : ZweiAmTag(vorW1, t, tag);
                    vorL = l;
                    continue;
                }

                _ = Zusammen(w, vorW2);
                vorW1 = Merken(w, vorW1, h, a, gekoppelt);
                vorW2 = zweite < 0 ? -1 : Merken(zweite, vorW2, h, a, gekoppelt);
                vorL = l;
            }
        }

        return (ziel, serie);

        // Setzt den Merker, wenn an dem Tag zwei Spiele derselben Art sind.
        int ZweiAmTag(int merker, int t, IGrouping<int, int> tag)
        {
            foreach (int[] spiele in new[] { d.SpielHeim, d.SpielGast })
            {
                modell.Zeile([(merker, 1.0), .. tag.Where(i => spiele[termine[i].Spiel] == t).Select(i => (termine[i].Spalte, -1.0))], -1, double.PositiveInfinity);
            }

            return merker;
        }

        // Kostet als Serie 1, wenn beide 1 sind.
        int Zusammen(int eine, int andere)
        {
            if (andere < 0)
            {
                return -1;
            }

            int beide = modell.Spalte(0);
            modell.Zeile([(beide, 1.0), (eine, -1.0), (andere, -1.0)], -1, double.PositiveInfinity);
            serie.Add((beide, 1));
            return beide;
        }

        // 1 nach dem auslösenden Spiel und danach an Tagen ohne Spiel und bei gekoppelten Spielen, bis die Art wechselt.
        int Merken(int ausloeser, int vorher, int h, int a, List<(int Spalte, double Faktor)> gekoppelt)
        {
            int merker = modell.Spalte(0);
            modell.Zeile([(merker, 1.0), (ausloeser, -1.0)], 0, double.PositiveInfinity);
            if (vorher >= 0)
            {
                modell.Zeile([(merker, 1.0), (vorher, -1.0), (h, 1.0), (a, 1.0)], 0, double.PositiveInfinity);
                if (gekoppelt.Count > 0)
                {
                    modell.Zeile([(merker, 1.0), (vorher, -1.0), .. gekoppelt.Select(g => (g.Spalte, -1.0))], -1, double.PositiveInfinity);
                }
            }

            return merker;
        }
    }

    /// <summary>Spalte „spielt heute (in dieser Art)“: 1, sobald eines der Spiele stattfindet (höchstens zwei am Tag).</summary>
    private int Tagesart(IEnumerable<int> termineDerArt, bool einzeln = false)
    {
        int[] spalten = termineDerArt.Select(i => termine[i].Spalte).ToArray();
        int q = modell.Spalte(0, spalten.Length > 0);
        if (spalten.Length > 0)
        {
            modell.Zeile([(q, einzeln ? 1.0 : 2.0), .. spalten.Select(c => (c, -1.0))], 0, double.PositiveInfinity);
            modell.Zeile([(q, 1.0), .. spalten.Select(c => (c, -1.0))], double.NegativeInfinity, 0);
        }

        return q;
    }

    /// <summary>
    /// Wie <c>KernPlan.ZahlHeimspiele</c>: je zu planende Runde |Heimspiele − Ziel| (abgerundet) plus Verstöße gegen
    /// Heimrecht-Vorgaben (je Spiel, für die Mannschaft mit der Vorgabe).
    /// </summary>
    private List<(int Spalte, double Faktor)> UngleichHeimAuswaerts()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        bool rundenIgnorieren = d.Rundenplanung == Rundenplanung.Halbrunde && !d.Doppelrunde;
        int rundenAnzahl = rundenIgnorieren ? 1 : d.Runden.Length;
        for (int t = 0; t < d.N; t++)
        {
            int spiele = Enumerable.Range(0, d.SpielHeim.Length).Count(s => d.SpielHeim[s] == t || d.SpielGast[s] == t);
            for (int r = 0; r < rundenAnzahl; r++)
            {
                if (!rundenIgnorieren && !d.RundeZuPlanen[r])
                {
                    continue;
                }

                double soll = rundenIgnorieren ? spiele * 0.25 : spiele * 0.5 / d.Runden.Length;
                if (!rundenIgnorieren && d.Rundenplanung == Rundenplanung.Halbrunde && d.Doppelrunde)
                {
                    soll = spiele * 0.25 / d.Runden.Length;
                }

                if (!rundenIgnorieren && d.HeimspieleRundeEins[t] >= 0)
                {
                    soll = r % 2 == 0 ? d.HeimspieleRundeEins[t] : d.N - d.HeimspieleRundeEins[t] - 1;
                }

                // Feste Heimspiele dieser Runde (nur Rückrunde) zählen mit.
                int fest = feste.Count(f => f.Heim == t && (rundenIgnorieren || d.RundeZuDatum(f.Datum) == r));
                List<int> heim = jeMannschaft[t].Where(i => d.SpielHeim[termine[i].Spiel] == t && (rundenIgnorieren || d.WunschRunde[termine[i].Wunsch] == r)).ToList();
                double rest = soll - Math.Floor(soll);
                int abw = modell.Zahl(0, heim.Count + fest + (int)Math.Ceiling(soll));

                // abw ≥ |h − soll| − Bruchteil (abgerundeter Betrag)
                modell.Zeile([(abw, 1.0), .. heim.Select(i => (termine[i].Spalte, -1.0))], fest - soll - rest, double.PositiveInfinity);
                modell.Zeile([(abw, 1.0), .. heim.Select(i => (termine[i].Spalte, 1.0))], soll - fest - rest, double.PositiveInfinity);
                ziel.Add((abw, 1));
            }
        }

        // Heimrecht: falsche Richtung je Spiel für die Mannschaft mit Vorgabe.
        foreach ((int spalte, int s, int w) in termine)
        {
            int h = d.SpielHeim[s];
            int g = d.SpielGast[s];
            int runde = rundenIgnorieren ? 0 : d.WunschRunde[w];
            int fehler = HeimrechtFehler(h, g, runde, istHeim: true) + HeimrechtFehler(g, h, runde, istHeim: false);
            if (fehler > 0)
            {
                ziel.Add((spalte, fehler));
            }
        }

        return ziel;
    }

    private int HeimrechtFehler(int t, int gegner, int runde, bool istHeim)
    {
        if (!d.HatHeimrechte[t])
        {
            return 0;
        }

        HeimrechtWert recht = d.HeimrechtGegen[(t * d.N) + gegner];
        if (recht == HeimrechtWert.Keins)
        {
            return 0;
        }

        bool zielHeim = runde % 2 == 0;
        if (recht == HeimrechtWert.Runde2)
        {
            zielHeim = !zielHeim;
        }

        return istHeim == zielHeim ? 0 : 1;
    }

    /// <summary>
    /// Wie <c>KernPlan.SperrtermineKosten</c>: je Mannschaft jedes Spiel (Heim oder Gast) an einem ihrer Sperrtage – nur die
    /// Mannschaften mit vielen bzw. wenigen Sperrterminen (<see cref="Sperrterminregel"/>, Peter, 15.12.2026).
    /// </summary>
    private List<(int Spalte, double Faktor)> Sperrtermine(bool viele) =>
        termine
            .Select(e =>
            {
                int tag = d.WunschTag[e.Wunsch];
                bool Gesperrt(int t) => d.VieleSperrtermine[t] == viele && d.IstInZuPlanenderRunde(tag) && Array.BinarySearch(d.Sperrtage[t], (double)tag) >= 0;
                return (e.Spalte, (double)((Gesperrt(d.SpielHeim[e.Spiel]) ? 1 : 0) + (Gesperrt(d.SpielGast[e.Spiel]) ? 1 : 0)));
            })
            .Where(e => e.Item2 > 0)
            .ToList();

    /// <summary>Wie <c>KernPlan.AusweichtermineKosten</c>: Heimspiele an einem Ausweichtag der Heimmannschaft.</summary>
    private List<(int Spalte, double Faktor)> Ausweichtermine() =>
        d.HatAusweichtermine
            ? termine
                .Where(e => Array.BinarySearch(d.Ausweichtage[d.SpielHeim[e.Spiel]], (double)d.WunschTag[e.Wunsch]) >= 0)
                .Select(e => (e.Spalte, 1.0))
                .ToList()
            : [];

    /// <summary>Heimspiele einer Mannschaft an Ausweichtagen über das erste hinaus (<see cref="Stufeneinteilung.Wiederholungsgewicht"/>).</summary>
    private List<(int Spalte, double Faktor)> WeitereAusweichtermine()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        if (!d.HatAusweichtermine)
        {
            return ziel;
        }

        foreach (IGrouping<int, (int Spalte, int Spiel, int Wunsch)> team in termine
            .Where(e => Array.BinarySearch(d.Ausweichtage[d.SpielHeim[e.Spiel]], (double)d.WunschTag[e.Wunsch]) >= 0)
            .GroupBy(e => d.SpielHeim[e.Spiel]))
        {
            int mehr = modell.Zahl(0, d.N);
            modell.Zeile([(mehr, 1.0), .. team.Select(e => (e.Spalte, -1.0))], -1, double.PositiveInfinity);
            ziel.Add((mehr, 1));
        }

        return ziel;
    }

    /// <summary>
    /// Wie <c>KernPlan.Koppeltermine</c>: je Mannschaft Soll (gemeldete Koppeltermine je Runde, halbiert und gedeckelt) minus
    /// gekoppelte Heimspiel-Paare, mindestens 0 (negative Zahlen zählt die Qualität nicht). Als Paar zählt jedes Paar belegter
    /// Koppel-Wunschtermine höchstens einen Tag auseinander (Lockerung: ohne Reihenfolge und Ausschlüsse). Getrennt nach
    /// „unbedingt“ und „wenn möglich“ (Peter, 12.11.2026): Ein Paar zählt für „unbedingt“, wenn einer seiner Termine so gemeldet
    /// ist, für „wenn möglich“, wenn nicht beide – so bleibt es eine Lockerung der Zählung je Art. Nur mögliche Koppeln und
    /// Doppelwochenenden zählen nicht (<see cref="KoppelZaehlt"/>).
    /// </summary>
    /// <param name="hart"><c>true</c> für „unbedingt“, <c>false</c> für „wenn möglich“.</param>
    private List<(int Spalte, double Faktor)> Heimkoppel(bool hart)
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        if (!d.HatKoppeltermine)
        {
            return ziel;
        }

        for (int t = 0; t < d.N; t++)
        {
            var hoch = new int[d.Runden.Length];
            var weich = new int[d.Runden.Length];
            var koppel = new List<int>();
            for (int w = d.WunschStart[t]; w < d.WunschStart[t + 1]; w++)
            {
                Wunschterminoptionen o = d.WunschOptionen[w];
                if (!Terminoptionen.IstKoppel(o) || !d.WunschInPlanung[w])
                {
                    continue;
                }

                koppel.Add(w);
                int runde = d.WunschRunde[w];
                if (runde < 0)
                {
                    continue;
                }

                hoch[runde] += Terminoptionen.IstKoppelHart(o) ? 1 : 0;
                weich[runde] += Terminoptionen.IstKoppelWeich(o) ? 1 : 0;
            }

            hoch = [.. hoch.Select(h => h / 2)];
            weich = [.. weich.Select(g => g / 2)];
            Koppelgrenze.Deckeln(hoch, weich, d.N, !d.Korrekturen.HeimkoppelNurAmSelbenTag);
            int soll = (hart ? hoch : weich).Sum();

            if (soll <= 0)
            {
                continue;
            }

            // fehlend ≥ soll − Σ Paare; ein Paar nur, wenn beide Termine mit einem Heimspiel belegt sind.
            var zeile = new List<(int Spalte, double Faktor)>();
            int fehlend = modell.Zahl(0, soll);
            zeile.Add((fehlend, 1));
            List<int> belegt = koppel.Where(jeWunsch.ContainsKey).ToList();
            for (int i = 0; i < belegt.Count; i++)
            {
                for (int j = i + 1; j < belegt.Count; j++)
                {
                    int w1 = belegt[i];
                    int w2 = belegt[j];
                    bool beideHart = Terminoptionen.IstKoppelHart(d.WunschOptionen[w1]) && Terminoptionen.IstKoppelHart(d.WunschOptionen[w2]);
                    bool einerHart = Terminoptionen.IstKoppelHart(d.WunschOptionen[w1]) || Terminoptionen.IstKoppelHart(d.WunschOptionen[w2]);
                    if (Math.Abs(d.WunschTag[w1] - d.WunschTag[w2]) > 1 || Math.Abs(d.WunschDatum[w1] - d.WunschDatum[w2]) < DelphiDatum.MinGameDistance
                        || (hart ? !einerHart : beideHart) || !KoppelZaehlt(w1, w2))
                    {
                        continue;
                    }

                    int paar = modell.Spalte(0);
                    zeile.Add((paar, 1));
                    modell.Zeile([(paar, 1.0), .. jeWunsch[w1].Select(x => (termine[x].Spalte, -1.0))], double.NegativeInfinity, 0);
                    modell.Zeile([(paar, 1.0), .. jeWunsch[w2].Select(x => (termine[x].Spalte, -1.0))], double.NegativeInfinity, 0);
                }
            }

            modell.Zeile(zeile, soll, double.PositiveInfinity);
            ziel.Add((fehlend, 1));
        }

        return ziel;
    }

    /// <summary>
    /// Ob ein Paar von Koppelterminen einen Heimkoppelwunsch erfüllen kann: Es zählt der frühere Termin. Ist er nur „möglich“, zählt
    /// das Paar nicht; ist er ein Wunsch für einen Tag, müssen beide Spiele an diesem Tag sein (Peter, 22.12.2026).
    /// </summary>
    private bool KoppelZaehlt(int w1, int w2)
    {
        Wunschterminoptionen erster = d.WunschOptionen[d.WunschDatum[w1] <= d.WunschDatum[w2] ? w1 : w2];
        bool nurMoeglich = Terminoptionen.Hat(erster, Wunschterminoptionen.DoppelMoeglich) || Terminoptionen.Hat(erster, Wunschterminoptionen.KoppelMoeglich);
        bool andererTag = d.Optionen.Korrekturen.HeimkoppelNurAmSelbenTag && Terminoptionen.IstKoppelAmTag(erster) && d.WunschTag[w1] != d.WunschTag[w2];
        return !nurMoeglich && !andererTag;
    }

    /// <summary>
    /// Wie <c>KernPlan.AuswaertsKoppeltermine</c>: Jeder Gegner aus den Auswärtskoppel-Wünschen einer Mannschaft hat einen
    /// Zähler (Runden / 2), den jede gekoppelte Auswärtsfahrt zu ihm um 1 senkt; Verstöße = Σ max(0, Zähler) / 2 (abgerundet).
    /// </summary>
    private List<(int Spalte, double Faktor)> Auswaertskoppel()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        if (!d.HatAuswaertsKoppeltermine)
        {
            return ziel;
        }

        int zielwert = d.Runden.Length / 2;
        for (int t = 0; t < d.N; t++)
        {
            (int A, int B, AuswaertsKoppelTyp Art)[] koppeln = d.Auswaertskoppeln[t].Where(k => k.A >= 0 && k.B >= 0).ToArray();
            int[] gegner = koppeln.SelectMany(k => new[] { k.A, k.B }).Distinct().ToArray();
            if (gegner.Length == 0 || zielwert <= 0)
            {
                continue;
            }

            // Auswärtsspiele von t je Gastgeber.
            ILookup<int, int> auswaerts = jeMannschaft[t].Where(i => d.SpielGast[termine[i].Spiel] == t).ToLookup(i => d.SpielHeim[termine[i].Spiel]);
            var fahrten = gegner.ToDictionary(g => g, _ => new List<int>());
            foreach ((int a, int b, AuswaertsKoppelTyp art) in koppeln)
            {
                foreach (int i in auswaerts[a])
                {
                    foreach (int j in auswaerts[b].Where(j => KoppelDatumPasst(art, d.WunschDatum[termine[i].Wunsch], d.WunschDatum[termine[j].Wunsch])))
                    {
                        int fahrt = modell.Spalte(0);
                        modell.Zeile([(fahrt, 1.0), (termine[i].Spalte, -1.0)], double.NegativeInfinity, 0);
                        modell.Zeile([(fahrt, 1.0), (termine[j].Spalte, -1.0)], double.NegativeInfinity, 0);
                        fahrten[a].Add(fahrt);
                        fahrten[b].Add(fahrt);
                    }
                }
            }

            // Feste gekoppelte Fahrten der Vorrunde (nur Rückrunde) senken die Zähler schon vorab (eher zu viele: Lockerung).
            var vorab = gegner.ToDictionary(g => g, _ => 0);
            FesterTermin[] festAuswaerts = feste.Where(f => f.Gast == t).ToArray();
            foreach ((int a, int b, AuswaertsKoppelTyp art) in koppeln)
            {
                int paare = festAuswaerts.Where(f => f.Heim == a).Sum(f1 => festAuswaerts.Count(f2 => f2.Heim == b && KoppelDatumPasst(art, f1.Datum, f2.Datum)));
                vorab[a] += paare;
                vorab[b] += paare;
            }

            // m_g ≥ zielwert − Fahrten zu g, m_g ≥ 0; 2·Verstöße ≥ Σ m_g − 1.
            int verstoesse = modell.Zahl(0, gegner.Length * zielwert);
            var summe = new List<(int Spalte, double Faktor)> { (verstoesse, 2) };
            foreach (int g in gegner)
            {
                int m = modell.Zahl(0, zielwert);
                modell.Zeile([(m, 1.0), .. fahrten[g].Select(f => (f, 1.0))], zielwert - vorab[g], double.PositiveInfinity);
                summe.Add((m, -1));
            }

            modell.Zeile(summe, -1, double.PositiveInfinity);
            ziel.Add((verstoesse, 1));
        }

        return ziel;
    }

    private bool GleicheHalle(int lokalA, int halleA, int lokalB, int halleB) =>
        d.Korrekturen.HallenNachNamen && halleA != 0 && halleB != 0 ? halleA == halleB : lokalA == lokalB;

    /// <summary>
    /// Wie <c>KernPlan.Hallenbelegung</c>: Je Heimspiel am Wunschtermin w mit höchstens m parallelen Spielen zählt
    /// max(0, Belegung − m + 1); Belegung = Heimspiele der Nachbarmannschaften (fest) und der Vereinsmannschaften im Plan in
    /// derselben Halle bis 1:29 h Abstand.
    /// </summary>
    private List<(int Spalte, double Faktor)> Hallenbelegung()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        for (int t = 0; t < d.N; t++)
        {
            if (d.Nachbarspiele[t].Count == 0 && d.Vereinsteams[t].Length == 0)
            {
                continue;
            }

            for (int w = d.WunschStart[t]; w < d.WunschStart[t + 1]; w++)
            {
                if (d.WunschParallele[w] <= 0 || !jeWunsch.TryGetValue(w, out List<int>? hier))
                {
                    continue;
                }

                int extern_ = ExterneHallenbelegung(t, w);
                List<int> intern = InterneHallenbelegung(t, w);
                int c = extern_ - d.WunschParallele[w] + 1;
                if (intern.Count == 0)
                {
                    if (c > 0)
                    {
                        ziel.AddRange(hier.Select(i => (termine[i].Spalte, (double)c)));
                    }

                    continue;
                }

                // p ≥ c·X + Σ intern − M·(1 − X) mit X = Termin w belegt, M = Zahl der internen Kandidaten.
                int m = intern.Count;
                int p = modell.Zahl(0, Math.Max(c, 0) + m);
                var zeile = new List<(int Spalte, double Faktor)> { (p, 1) };
                zeile.AddRange(hier.Select(i => (termine[i].Spalte, (double)-(c + m))));
                zeile.AddRange(intern.Select(i => (termine[i].Spalte, -1.0)));
                modell.Zeile(Zusammenfassen(zeile), -m, double.PositiveInfinity);
                ziel.Add((p, 1));
            }
        }

        return ziel;
    }

    private int ExterneHallenbelegung(int t, int w)
    {
        double datum = d.WunschDatum[w];
        return d.Nachbarspiele[t].TryGetValue(d.WunschTag[w], out Nachbarspiel[]? nachbarn)
            ? nachbarn.Count(n => (d.Korrekturen.HallenNachNamen ? n.BelegtHalle : n.IstHeimspiel) && Math.Abs(n.Datum - datum) <= Hallenfenster && GleicheHalle(d.WunschLokal[w], d.WunschHalle[w], n.Lokal, n.Halle))
            : 0;
    }

    private List<int> InterneHallenbelegung(int t, int w)
    {
        double datum = d.WunschDatum[w];
        return d.Vereinsteams[t]
            .SelectMany(v => jeMannschaft[v].Where(i =>
            {
                (_, int s, int w2) = termine[i];
                return d.SpielHeim[s] == v && d.SpielGast[s] != t && Math.Abs(d.WunschDatum[w2] - datum) <= Hallenfenster
                    && GleicheHalle(d.WunschLokal[w2], d.WunschHalle[w2], d.WunschLokal[w], d.WunschHalle[w]);
            }))
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// Wie <c>KernPlan.ParalleleSpieleKosten</c>, aber nur sicher gezählte Fälle: alle festen Nachbarspiele (auch weitergereicht)
    /// und direkte Fälle zweier Vereinsmannschaften im Plan mit benachbarter Nummer (für beide Mannschaften je 1).
    /// </summary>
    private List<(int Spalte, double Faktor)> ParalleleSpiele()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        for (int t = 0; t < d.N; t++)
        {
            if (d.Nachbarspiele[t].Count == 0 && d.Vereinsteams[t].Length == 0)
            {
                continue;
            }

            foreach (int i in jeMannschaft[t])
            {
                int w = termine[i].Wunsch;
                int anzahl = ExternParallel(t, d.WunschDatum[w], d.WunschTag[w], d.Nummer[t], Suchrichtung.Beide);
                if (anzahl > 0)
                {
                    ziel.Add((termine[i].Spalte, anzahl));
                }
            }

            foreach (int v in d.Vereinsteams[t].Where(v => v > t && Math.Abs(d.Nummer[t] - d.Nummer[v]) == 1))
            {
                InternParallel(t, v, ziel);
            }
        }

        return ziel;
    }

    private void InternParallel(int t, int v, List<(int Spalte, double Faktor)> ziel)
    {
        ILookup<double, int> zeitenT = Zeiten(t, v);
        ILookup<double, int> zeitenV = Zeiten(v, t);
        foreach (IGrouping<double, int> a in zeitenT)
        {
            foreach (IGrouping<double, int> b in zeitenV.Where(b => Math.Abs(b.Key - a.Key) <= Parallelfenster))
            {
                // z ≥ X_t(a) + X_v(b) − 1
                int z = modell.Spalte(0);
                var zeile = new List<(int Spalte, double Faktor)> { (z, 1) };
                zeile.AddRange(a.Concat(b).Select(i => (termine[i].Spalte, -1.0)));
                modell.Zeile(Zusammenfassen(zeile), -1, double.PositiveInfinity);
                ziel.Add((z, 2));
            }
        }
    }

    /// <summary>Termin-Entscheidungen von <paramref name="t"/> ohne Spiele gegen <paramref name="ohne"/>, nach Zeitpunkt.</summary>
    private ILookup<double, int> Zeiten(int t, int ohne) =>
        jeMannschaft[t]
            .Where(i => d.SpielHeim[termine[i].Spiel] != ohne && d.SpielGast[termine[i].Spiel] != ohne)
            .ToLookup(i => d.WunschDatum[termine[i].Wunsch]);

    /// <summary>Wie <c>KernPlan.ParalleleSpiele</c>, nur mit den festen Nachbarspielen.</summary>
    private int ExternParallel(int t, double datum, int tag, int nummer, Suchrichtung richtung)
    {
        if (!d.Nachbarspiele[t].TryGetValue(tag, out Nachbarspiel[]? nachbarn))
        {
            return 0;
        }

        int anzahl = 0;
        foreach (Nachbarspiel spiel in nachbarn.Where(n => Math.Abs(n.Datum - datum) <= Parallelfenster))
        {
            int diff = nummer - spiel.Nummer;
            bool pruefen = richtung == Suchrichtung.Beide
                ? spiel.KeineParallelenSpiele
                : spiel.GleichesGeschlecht && ((diff == -1 && richtung == Suchrichtung.Tiefer) || (diff == 1 && richtung == Suchrichtung.Hoeher));
            if (!pruefen)
            {
                continue;
            }

            anzahl++;
            if (richtung is Suchrichtung.Beide or Suchrichtung.Tiefer)
            {
                anzahl += ExternParallel(t, datum, tag, spiel.Nummer, Suchrichtung.Tiefer);
            }

            if (richtung is Suchrichtung.Beide or Suchrichtung.Hoeher)
            {
                anzahl += ExternParallel(t, datum, tag, spiel.Nummer, Suchrichtung.Hoeher);
            }
        }

        return anzahl;
    }

    /// <summary>
    /// Wie <c>KernPlan.Pflichtspieltage</c>: fehlende Spiele je Mannschaft und Pflichtzeitraum. Mit der Regel für ungerade
    /// Mannschaftszahl darf je Zeitraum mit einem Spiel eine Mannschaft fehlen, die in der Woche davor gespielt hat.
    /// </summary>
    private List<(int Spalte, double Faktor)> Pflichtspieltage()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        foreach (RefPflichtzeit zeit in d.Pflichtzeiten.Where(z => d.IstInZuPlanenderRunde(z.Von)))
        {
            bool spielfrei = d.SpielfreiAmPflichtspieltag && zeit.AnzahlSpiele == 1;
            var frei = new List<int>();
            for (int t = 0; t < d.N; t++)
            {
                int fehlt = modell.Zahl(0, zeit.AnzahlSpiele);
                var zeile = new List<int> { fehlt };
                zeile.AddRange(jeMannschaft[t]
                    .Where(i => d.WunschTag[termine[i].Wunsch] >= zeit.Von && d.WunschTag[termine[i].Wunsch] <= zeit.Bis)
                    .Select(i => termine[i].Spalte));
                if (spielfrei)
                {
                    // Spielfrei sein darf nur, wer in der Woche davor gespielt hat.
                    int e = modell.Spalte(0);
                    zeile.Add(e);
                    frei.Add(e);
                    var davor = new List<(int Spalte, double Faktor)> { (e, 1) };
                    davor.AddRange(jeMannschaft[t]
                        .Where(i => d.WunschTag[termine[i].Wunsch] >= zeit.Von - 7 && d.WunschTag[termine[i].Wunsch] <= zeit.Von - 1)
                        .Select(i => (termine[i].Spalte, -1.0)));
                    modell.Zeile(davor, double.NegativeInfinity, 0);
                }

                modell.Zeile(zeile, zeit.AnzahlSpiele, double.PositiveInfinity);
                ziel.Add((fehlt, 1));
            }

            if (frei.Count > 0)
            {
                modell.Zeile(frei, 0, 1);
            }
        }

        return ziel;
    }

    /// <summary>
    /// Wie <c>KernPlan.TeamsNichtAmAnfang</c>: je Mannschaft die Spiele gegen fremde Vereine, die in ihrer Runde vor einem
    /// Spiel gegen eine Vereinsmannschaft liegen. Gleichzeitige Spiele zählen nicht (Lockerung); fehlt einer Mannschaft in
    /// einer Runde ein Vereinsspiel ganz, zählt das Original alle fremden Spiele – das Modell nur die davor (Lockerung).
    /// </summary>
    private List<(int Spalte, double Faktor)> VereinsinterneAmAnfang()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        for (int t = 0; t < d.N; t++)
        {
            if (d.Vereinsteams[t].Length == 0)
            {
                continue;
            }

            for (int r = 0; r < d.Runden.Length; r++)
            {
                if (d.RundeZuPlanen[r])
                {
                    VereinsinternInRunde(t, d.Runden[r], ziel);
                }
            }
        }

        return ziel;
    }

    private void VereinsinternInRunde(int t, RefRunde runde, List<(int Spalte, double Faktor)> ziel)
    {
        int n = d.N;
        List<int> inRunde = jeMannschaft[t].Where(i => runde.Enthaelt(d.WunschDatum[termine[i].Wunsch])).ToList();
        bool Verein(int i) => d.GleicherVerein[(t * n) + d.SpielHeim[termine[i].Spiel]] || d.GleicherVerein[(t * n) + d.SpielGast[termine[i].Spiel]];
        if (!inRunde.Exists(Verein) || inRunde.TrueForAll(Verein))
        {
            return;
        }

        double[] zeiten = inRunde.Select(i => d.WunschDatum[termine[i].Wunsch]).Distinct().Order().ToArray();
        int k = zeiten.Length;

        // b[j]: ein Vereinsspiel nach Zeitpunkt j; je fremdes Spiel zum Zeitpunkt j: z ≥ x + b[j] − 1 (gezählt, wenn danach
        // noch ein Vereinsspiel kommt).
        int[] b = Enumerable.Range(0, k).Select(_ => modell.Spalte(0)).ToArray();
        foreach (int i in inRunde.Where(Verein))
        {
            int j = Array.BinarySearch(zeiten, d.WunschDatum[termine[i].Wunsch]);
            if (j > 0)
            {
                modell.Zeile([(b[j - 1], 1.0), (termine[i].Spalte, -1.0)], 0, double.PositiveInfinity);
            }
        }

        for (int j = 0; j + 1 < k; j++)
        {
            modell.Zeile([(b[j], 1.0), (b[j + 1], -1.0)], 0, double.PositiveInfinity);
        }

        foreach (int i in inRunde.Where(i => !Verein(i)))
        {
            int j = Array.BinarySearch(zeiten, d.WunschDatum[termine[i].Wunsch]);
            int z = modell.Spalte(0);
            modell.Zeile([(z, 1.0), (termine[i].Spalte, -1.0), (b[j], -1.0)], -1, double.PositiveInfinity);
            ziel.Add((z, 1));
        }
    }

    private List<Spiel> Plan(double[]? werte)
    {
        if (werte is null)
        {
            return [];
        }

        var plan = ohneTermin
            .Where(u => werte[u.Spalte] > 0.5)
            .Select(u => new Spiel(null, d.Name[d.SpielHeim[u.Spiel]], d.Name[d.SpielGast[u.Spiel]], string.Empty))
            .Concat(feste.Select(f => new Spiel(DelphiDatum.ZuDateTime(f.Datum), d.Name[f.Heim], d.Name[f.Gast], string.Empty)))
            .ToList();

        foreach ((_, int s, int w) in termine.Where(e => werte[e.Spalte] > 0.5))
        {
            plan.Add(new Spiel(DelphiDatum.ZuDateTime(d.WunschDatum[w]), d.Name[d.SpielHeim[s]], d.Name[d.SpielGast[s]], d.WunschRef[w].Spiellokal));
        }

        return plan;
    }
}
