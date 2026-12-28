// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Application;

/// <summary>
/// Die Suche nach einem Plan mit einem <see cref="Schwerpunkt"/> und allen Kernen (Peter, 28.12.2026: ein Plan im normalen Modus statt der
/// „Pläne zur Wahl“; Alternativen erzeugt der Expertenmodus). Alle zwei Sekunden zählt sie den besten Plan nach der Einteilung der Staffel
/// (<see cref="Planmerkmale"/>). Sie endet, wenn er ausgereizt ist – frühestens nach <see cref="Schwerpunktzeiten.Mindestens"/> –, und hält
/// nach <see cref="Schwerpunktzeiten.Rueckfrage"/> an, bis der Klassenleiter den Plan nimmt oder weiterrechnen lässt.
/// </summary>
public sealed class Schwerpunktsuche : IDisposable
{
    private static readonly TimeSpan Takt = TimeSpan.FromSeconds(2);

    /// <summary>Eine Lücke zwischen zwei Takten über so viel gilt als Pause des Rechners (Energiesparmodus), nicht als Rechenzeit.</summary>
    private static readonly TimeSpan Luecke = TimeSpan.FromSeconds(30);

    private readonly Staffel staffel;
    private readonly Berechnungsoptionen optionen;
    private readonly Schwerpunktzeiten zeiten;
    private readonly Schwerpunkt schwerpunkt;
    private readonly Stufeneinteilung massstab;
    private readonly Stufeneinteilung einteilung;
    private readonly IReadOnlyDictionary<Kostenkriterium, int> vorgaben;
    private readonly Variantensuche suche;
    private readonly Lock sperre = new();
    private readonly Stopwatch uhr = new();
    private readonly Thread faden;
    private readonly ManualResetEventSlim aufwachen = new();
    private IReadOnlyList<Spiel> plan = [];
    private Planmerkmale? merkmale;
    private string schlechteste = string.Empty;
    private Stufenwert? wert;
    private Schwerpunktzustand zustand = Schwerpunktzustand.Rechnet;
    private int? schrankeA;
    private int? schrankeB;
    private bool loeserRechnet;
    private TimeSpan verbessert;
    private TimeSpan rueckfrage;
    private TimeSpan pause;
    private TimeSpan letzterTakt;
    private bool angehalten;
    private bool fertig;
    private volatile bool beendet;

    private Schwerpunktsuche(Staffel staffel, Berechnungsoptionen optionen, Schwerpunktzeiten zeiten, Schwerpunkt schwerpunkt, Func<ISchrankenloeser>? loeser, bool wechselVorKoppeln)
    {
        this.staffel = MitSperrterminenZuerst(staffel);
        this.optionen = optionen;
        this.zeiten = zeiten;
        this.schwerpunkt = schwerpunkt;
        rueckfrage = zeiten.Rueckfrage;
        massstab = Stufeneinteilung.FuerStaffel(staffel);
        bool koppeln = Schwerpunkte.KoppelnZuerst(schwerpunkt, Schwerpunkte.MitKoppeln(staffel, optionen), wechselVorKoppeln);
        einteilung = Schwerpunkte.Einteilung(schwerpunkt, massstab, koppeln);
        vorgaben = Schwerpunkte.Vorgaben(schwerpunkt, massstab, koppeln);
        Variantenzeiten lang = Variantenzeiten.Standard with { Gesamt = TimeSpan.FromHours(4), Nachlauf = TimeSpan.Zero };
        suche = Variantensuche.Starten(this.staffel with { Kriterienstufen = einteilung.Text() }, optionen, lang, loeser, ausgleich: true, zeiten.Kerne, nurBasis: true, weiche: vorgaben);
        uhr.Start();
        faden = new Thread(Beobachten) { IsBackground = true, Name = "Schwerpunktsuche" };
        faden.Start();
    }

    /// <summary>Startet die Suche.</summary>
    /// <param name="staffel">Die Staffel (ihre Einteilung ist der Maßstab und Ausgangspunkt des Schwerpunkts).</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="zeiten">Die Zeiten, oder <c>null</c> für <see cref="Schwerpunktzeiten.Standard"/>.</param>
    /// <param name="schwerpunkt">Worauf der Plan achten soll.</param>
    /// <param name="loeser">Der Löser für HiGHS, oder <c>null</c> für HiGHS selbst.</param>
    /// <param name="wechselVorKoppeln">Ob „Heim und Auswärts im Wechsel“ den Wechsel vor die Koppeln stellt (<see cref="Verbandsprofil.WechselVorKoppeln"/>).</param>
    /// <returns>Die laufende Suche.</returns>
    public static Schwerpunktsuche Starten(Staffel staffel, Berechnungsoptionen optionen, Schwerpunktzeiten? zeiten = null, Schwerpunkt schwerpunkt = Schwerpunkt.Wuensche, Func<ISchrankenloeser>? loeser = null, bool wechselVorKoppeln = false)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        return new Schwerpunktsuche(staffel, optionen, zeiten ?? Schwerpunktzeiten.Standard, schwerpunkt, loeser, wechselVorKoppeln);
    }

    /// <summary>Der Stand mit Plan und Kennzahlen.</summary>
    /// <returns>Der Stand.</returns>
    public Schwerpunktstand Stand()
    {
        lock (sperre)
        {
            TimeSpan jetzt = Rechenzeit();
            var lauf = new Schwerpunktlauf(
                schwerpunkt,
                plan,
                merkmale,
                angehalten && zustand == Schwerpunktzustand.Rechnet ? Schwerpunktzustand.Angehalten : zustand,
                jetzt - verbessert,
                schrankeA,
                schrankeB) { WuenscheVorn = merkmale is { } m ? einteilung.B.Sum(k => m.Anzahl.GetValueOrDefault(k)) : 0, Schlechteste = schlechteste, LoeserRechnet = loeserRechnet };
            return new Schwerpunktstand(jetzt, rueckfrage, angehalten, fertig, lauf);
        }
    }

    /// <summary>Rechnet nach der Rückfrage weiter.</summary>
    /// <param name="mehr">So viel länger bis zur nächsten Rückfrage.</param>
    public void Weiterrechnen(TimeSpan mehr)
    {
        lock (sperre)
        {
            rueckfrage = Rechenzeit() + mehr;
            if (!angehalten)
            {
                return;
            }

            angehalten = false;
            suche.Pausiert = false;
            uhr.Start();
        }

        aufwachen.Set();
    }

    /// <summary>Beendet die Suche; der letzte Stand bleibt.</summary>
    public void Beenden()
    {
        beendet = true;
        aufwachen.Set();
        faden.Join(TimeSpan.FromSeconds(30));
        lock (sperre)
        {
            fertig = true;
        }

        suche.Beenden();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Beenden();
        suche.Dispose();
        aufwachen.Dispose();
    }

    /// <summary>
    /// Stehen die Sperrtermine aller Mannschaften in der Pflicht (DTTB), gilt für sie „höchstens 0“ und sie kommen vor den übrigen
    /// Pflichten (Peter, 24.12.2026); eine eigene Grenze des Klassenleiters geht vor.
    /// </summary>
    private static Staffel MitSperrterminenZuerst(Staffel staffel)
    {
        Stufeneinteilung einteilung = Stufeneinteilung.FuerStaffel(staffel);
        if (einteilung.StufeVon(Kostenkriterium.SperrtermineViele) != Stufe.A || einteilung.StufeVon(Kostenkriterium.Sperrtermine) != Stufe.A)
        {
            return staffel;
        }

        var grenzen = new Dictionary<Kostenkriterium, int>(Kriteriengrenzen.Lesen(staffel.Kriteriengrenzen));
        grenzen.TryAdd(Kostenkriterium.Sperrtermine, 0);
        grenzen.TryAdd(Kostenkriterium.SperrtermineViele, 0);
        if (einteilung.WieMeinl)
        {
            // Sonst tauschte die Suche das vereinsinterne Spiel am Rundenanfang gegen „zusammen/im Wechsel mit“ (beide Pflicht).
            grenzen.TryAdd(Kostenkriterium.VereinsinterneSpieleAmAnfang, 0);
        }

        return staffel with { Kriteriengrenzen = Kriteriengrenzen.Text(grenzen) };
    }

    /// <summary>Was Verstöße nach dem ersten einer Mannschaft zusätzlich wiegen (<see cref="Stufeneinteilung.Wiederholungsgewicht"/>).</summary>
    private static int Wiederholt(Stufeneinteilung einteilung, Planbewertung b, Kostenkriterium k) =>
        einteilung.Wiederholungsgewicht(k) is > 0 and int gewicht ? gewicht * b.Mannschaften.Sum(m => Math.Max(0, m.JeKostenart[(int)k].Anzahl - 1)) : 0;

    /// <summary>Die Rechenzeit: die Zeit seit dem Start ohne Pausen des Rechners (Peter, 17.12.2026: der Laptop schlief mitten im Test ein).</summary>
    private TimeSpan Rechenzeit() => uhr.Elapsed - pause;

    private void Beobachten()
    {
        while (!beendet)
        {
            // Nur das Warten zählt als Lücke: Dauerte ein Schritt bei hoher Last lange, sprang die Zeit sonst zurück (Peter, 23.12.2026).
            lock (sperre)
            {
                letzterTakt = uhr.Elapsed;
            }

            aufwachen.Wait(Takt);
            aufwachen.Reset();
            if (beendet)
            {
                return;
            }

            bool halt;
            lock (sperre)
            {
                halt = angehalten;

                // Schlief der Rechner, zählt die Lücke nicht – sonst gälte der Plan nach dem Aufwachen als ausgereizt.
                TimeSpan seit = uhr.Elapsed - letzterTakt;
                if (seit > Luecke)
                {
                    pause += seit - Takt;
                }
            }

            if (!halt && Schritt())
            {
                return;
            }
        }
    }

    /// <summary>Ein Takt: den Plan zählen, dann beenden oder anhalten, wenn es so weit ist.</summary>
    /// <returns><c>true</c>, wenn die Suche zu Ende ist.</returns>
    private bool Schritt()
    {
        // Zählen außerhalb der Sperre (eine Bewertung dauert).
        Suchstand st = suche.Stand();
        IReadOnlyList<Spiel>? neu = st.Laeufe.FirstOrDefault(l => l.Art == Laufart.Basis)?.Plan;
        bool zaehlen = neu is { Count: > 0 } && !ReferenceEquals(neu, plan) && neu.All(x => x.Zeitpunkt is not null);
        Planbewertung? bewertung = zaehlen ? Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = neu! }, optionen) : null;
        lock (sperre)
        {
            TimeSpan jetzt = Rechenzeit();
            schrankeA = st.SchrankeA ?? schrankeA;

            // Nach der Wertung des Meinl-Generators gibt es keine Stufe B in der Suche, also auch keinen Beweis für die Wünsche.
            schrankeB = einteilung.WieMeinl ? null : st.SchrankeB ?? schrankeB;
            loeserRechnet = st.LoeserRechnet;
            if (bewertung is not null)
            {
                Uebernehmen(neu!, bewertung, jetzt);
            }

            // Solange der Löser noch Schritte vor sich hat (Wechsel, dann Pausen), ist der Plan nicht ausgereizt; die doppelte Ruhe
            // begrenzt das (Peter, 23.12.2026).
            if (st.Fertig || (merkmale is not null && jetzt >= zeiten.Mindestens && jetzt - verbessert >= (loeserRechnet ? 2 * zeiten.Ruhe : zeiten.Ruhe)))
            {
                zustand = Schwerpunktzustand.Ausgereizt;
                fertig = true;
            }
            else if (jetzt >= rueckfrage)
            {
                angehalten = true;
                uhr.Stop();
                suche.Pausiert = true;
            }
        }

        if (fertig)
        {
            suche.Beenden();
        }

        return fertig;
    }

    private void Uebernehmen(IReadOnlyList<Spiel> neu, Planbewertung b, TimeSpan jetzt)
    {
        // Die Kriterien mit weicher Grenze 0 zählen nach B und vor dem übrigen C (wie im Automodus).
        double[] anzahl = Stufeneinteilung.Anzahlen(b).Anzahl;
        Stufenwert w = einteilung.Zaehlen(b) with { Weich = (int)Math.Round(vorgaben.Keys.Sum(k => anzahl[(int)k] * einteilung.Vorgabengewicht(k))) + vorgaben.Keys.Sum(k => Wiederholt(einteilung, b, k)) };
        if (einteilung.Gerecht)
        {
            w = w with { CAnzahl = w.CAnzahl + (Gerechtigkeit.Zuschlag(Gerechtigkeit.Lasten(b), einteilung.WieMeinl) / (einteilung.WieMeinl ? 1 : Stufeneinteilung.Verstossgewicht)) };
        }

        if (wert is not { } alt || (w.Harte, w.A, w.B, w.Weich, w.CAnzahl).CompareTo((alt.Harte, alt.A, alt.B, alt.Weich, alt.CAnzahl)) < 0)
        {
            verbessert = jetzt;
        }

        plan = neu;
        merkmale = Planmerkmale.Aus(b, massstab);
        schlechteste = Mannschaftslast.Text(b);
        wert = w;
    }
}
