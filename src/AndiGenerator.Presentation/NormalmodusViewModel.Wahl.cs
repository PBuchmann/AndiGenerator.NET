// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Seite „Ihr Plan“ (Peter, 28.12.2026, statt der „Pläne zur Wahl“): Die <see cref="Schwerpunktsuche"/> rechnet einen Plan mit allen
/// Kernen, die Seite zeigt oben die Kurve mit Fortschritt und Urteil, darunter die Ziele je Mannschaft (<see cref="Zielliste"/>,
/// 29.12.2026); ein Klick auf ein Ziel zeigt, wen es trifft und wann. Nach zehn Minuten hält die Suche an und fragt – mit einer ehrlichen Einschätzung, ob
/// Weiterrechnen lohnt. „Diesen Plan nehmen“ zeigt das Ergebnis mit Terminplan, Diagrammen und Export.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    /// <summary>So stark vergrößert die Lupe höchstens.</summary>
    private const int HoechsteLupe = 8;

    /// <summary>So viel länger rechnet „weiterrechnen“ bis zur nächsten Rückfrage.</summary>
    private static readonly TimeSpan WeiterDauer = TimeSpan.FromMinutes(5);

    /// <summary>Eine Verbesserung in dieser Zeit zählt bei der Rückfrage als „wird noch besser“.</summary>
    private static readonly TimeSpan NochBesser = TimeSpan.FromMinutes(2);

    private (IReadOnlyList<Spiel> Plan, Planbewertung Bewertung)? wahlbewertung;
    private (IReadOnlyList<Spiel> Plan, Planpunkte Punkte)? meinlpunkte;
    private (IReadOnlyList<Spiel> Plan, int Grenzen)? zielstand;
    private Schwerpunktsuche? wahlsuche;
    private Schwerpunktstand? wahlstand;
    private int? ausweichgrenze;
    private Plansitzung? wahlSitzung;
    private bool wahlWechselVorKoppeln;
    private Timer? wahltakt;
    private int imWahltakt;
    private int wahltakte;
    private Zielverlauf zielverlauf = new();
    private Plankachel? planstand;
    private IReadOnlyList<Zielgruppe> ziele = [];
    private IReadOnlyList<Mannschaftskopf> mannschaftskoepfe = [];
    private Kurvenbild? kurve;
    private bool kurveGanz;
    private int lupe = 1;
    private IRelayCommand? groesserCommand;
    private IRelayCommand? kleinerCommand;
    private Suchspurbild? suchspurbild;
    private IReadOnlyDictionary<Kostenkriterium, Zielfarbe> zielfarben = new Dictionary<Kostenkriterium, Zielfarbe>();
    private string meinltext = string.Empty;
    private string wahlStatus = string.Empty;
    private string wahlFrage = string.Empty;
    private IAsyncRelayCommand<Plankachel?>? nehmenCommand;
    private IRelayCommand? weiterrechnenCommand;
    private IRelayCommand? jetztWaehlenCommand;
    private IRelayCommand? auswahlCommand;

    /// <summary>Holt oder setzt die Zeiten der Suche (Tests: kürzer).</summary>
    public Schwerpunktzeiten Wahlzeiten { get; set; } = Schwerpunktzeiten.Standard;

    /// <summary>
    /// Holt oder setzt einen Wert, der angibt, ob „Plan erstellen“ mit der <see cref="Schwerpunktsuche"/> rechnet (Standard) oder wie früher
    /// (Seite „Rechnen“; bleibt bis zum Rückbau für die Tests der alten Seite).
    /// </summary>
    public bool MitPlanwahl { get; set; } = true;

    /// <summary>Holt einen Wert, der angibt, ob die Seite „Ihr Plan“ angezeigt wird.</summary>
    public bool ZeigtWahl => Seite == Normalseite.Wahl;

    /// <summary>Holt Fortschritt, Urteil und Empfehlung zum Plan, oder <c>null</c>, solange nichts zu sagen ist.</summary>
    public Plankachel? Planstand
    {
        get => planstand;
        private set => SetProperty(ref planstand, value);
    }

    /// <summary>Holt die Ziele in ihren Gruppen (leer, solange es keinen Plan gibt).</summary>
    public IReadOnlyList<Zielgruppe> Ziele
    {
        get => ziele;
        private set
        {
            if (SetProperty(ref ziele, value))
            {
                OnPropertyChanged(nameof(HatZiele));
            }
        }
    }

    /// <summary>Holt die Spalten der Tabelle: die Mannschaften mit dem, was sie zusammen trifft.</summary>
    public IReadOnlyList<Mannschaftskopf> Mannschaftskoepfe
    {
        get => mannschaftskoepfe;
        private set => SetProperty(ref mannschaftskoepfe, value);
    }

    /// <summary>Holt die Kurve mit Plan und Grenze, oder <c>null</c>, solange es keinen Plan gibt.</summary>
    public Kurvenbild? Kurve
    {
        get => kurve;
        private set => SetProperty(ref kurve, value);
    }

    /// <summary>Holt oder setzt einen Wert, der angibt, ob die Kurve den ganzen Verlauf zeigt statt des vergrößerten Endes.</summary>
    public bool KurveGanz
    {
        get => kurveGanz;
        set
        {
            if (SetProperty(ref kurveGanz, value))
            {
                OnPropertyChanged(nameof(KurveVergroessert));
            }
        }
    }

    /// <summary>Holt oder setzt das Gegenteil von <see cref="KurveGanz"/>.</summary>
    public bool KurveVergroessert
    {
        get => !KurveGanz;
        set => KurveGanz = !value;
    }

    /// <summary>Holt, wievielmal stärker die Lupe den Ausschnitt der Kurve vergrößert.</summary>
    public int Lupe
    {
        get => lupe;
        private set
        {
            if (SetProperty(ref lupe, Math.Clamp(value, 1, HoechsteLupe)))
            {
                OnPropertyChanged(nameof(Lupentext));
                GroesserCommand.NotifyCanExecuteChanged();
                KleinerCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Holt die Lupe als Text, z. B. „4×“.</summary>
    public string Lupentext => $"{Lupe}×";

    /// <summary>Holt den Befehl, der die Kurve stärker vergrößert.</summary>
    public IRelayCommand GroesserCommand => groesserCommand ??= new RelayCommand(() => Lupe *= 2, () => Lupe < HoechsteLupe);

    /// <summary>Holt den Befehl, der die Vergrößerung zurücknimmt.</summary>
    public IRelayCommand KleinerCommand => kleinerCommand ??= new RelayCommand(() => Lupe /= 2, () => Lupe > 1);

    /// <summary>Holt, was die Rechenkerne gerade tun, oder <c>null</c>, wenn nicht gerechnet wird.</summary>
    public Suchspurbild? Suchspurbild
    {
        get => suchspurbild;
        private set
        {
            if (SetProperty(ref suchspurbild, value))
            {
                OnPropertyChanged(nameof(HatSuchspur));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob gerechnet wird und die Kerne zu sehen sind.</summary>
    public bool HatSuchspur => Suchspurbild is not null;

    /// <summary>Holt einen Wert, der angibt, ob es Ziele zu zeigen gibt.</summary>
    public bool HatZiele => Ziele.Count > 0;

    /// <summary>Holt die Strafpunkte des Meinl-Generators für diesen Plan in einem Satz, oder leer.</summary>
    public string Meinltext
    {
        get => meinltext;
        private set
        {
            if (SetProperty(ref meinltext, value))
            {
                OnPropertyChanged(nameof(HatMeinltext));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es <see cref="Meinltext"/> gibt.</summary>
    public bool HatMeinltext => Meinltext.Length > 0;

    /// <summary>Holt, wonach gerechnet wird; sonst hält man die Meinl-Punkte eines guten Plans für das Ziel (Peter, 29.12.2026).</summary>
    public string Zielname => basisEinteilung.WieMeinl ? "gerechnet nach der Wertung des Meinl-Generators" : "gerechnet als „Bester Plan“";

    /// <summary>Holt den Stand in einer Zeile, z. B. „Rechnet seit 3:20 – voraussichtlich noch mindestens 2 Minuten“.</summary>
    public string WahlStatus
    {
        get => wahlStatus;
        private set => SetProperty(ref wahlStatus, value);
    }

    /// <summary>Holt die Rückfrage nach der Rechenzeit mit der Einschätzung, oder leer.</summary>
    public string WahlFrage
    {
        get => wahlFrage;
        private set
        {
            if (SetProperty(ref wahlFrage, value))
            {
                OnPropertyChanged(nameof(HatWahlFrage));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob die Suche angehalten hat und fragt.</summary>
    public bool HatWahlFrage => WahlFrage.Length > 0;

    /// <summary>Holt einen Wert, der angibt, ob es zur Seite „Ihr Plan“ zurückgeht (nach dem Wählen auf der Ergebnisseite).</summary>
    public bool HatAuswahl => wahlstand is not null && Seite == Normalseite.Ergebnis;

    /// <summary>Holt den Befehl „Diesen Plan nehmen“: Suche beenden, Plan sichern, Ergebnis zeigen.</summary>
    public IAsyncRelayCommand<Plankachel?> NehmenCommand => nehmenCommand ??= new AsyncRelayCommand<Plankachel?>(NehmenAsync, k => k is { HatPlan: true });

    /// <summary>Holt den Befehl „Weiterrechnen“ nach der Rückfrage.</summary>
    public IRelayCommand WeiterrechnenCommand => weiterrechnenCommand ??= new RelayCommand(() =>
    {
        wahlsuche?.Weiterrechnen(WeiterDauer);
        WahlFrage = string.Empty;
    });

    /// <summary>Holt den Befehl „Jetzt wählen“: Die Suche endet, der Plan bleibt.</summary>
    public IRelayCommand JetztWaehlenCommand => jetztWaehlenCommand ??= new RelayCommand(WahlBeenden);

    /// <summary>Holt den Befehl „Zur Übersicht“ auf der Ergebnisseite: zurück zur Seite „Ihr Plan“.</summary>
    public IRelayCommand AuswahlCommand => auswahlCommand ??= new RelayCommand(() =>
    {
        if (wahlstand is not null)
        {
            Seite = Normalseite.Wahl;
            OnPropertyChanged(nameof(HatAuswahl));
        }
    });

    private static string Statuszeile(Schwerpunktstand st, bool laeuft, TimeSpan ruhe)
    {
        if (!laeuft)
        {
            return st.Lauf.Merkmale is null ? "Kein Plan gefunden." : "Fertig.";
        }

        if (st.Angehalten)
        {
            return $"Angehalten nach {Dauer(st.Zeit)}.";
        }

        // Die Suche endet, wenn der Plan eine Weile nicht besser wurde; solange der Löser noch rechnet, wartet sie doppelt so lange.
        TimeSpan rest = (st.Lauf.LoeserRechnet ? 2 * ruhe : ruhe) - st.Lauf.SeitVerbesserung;
        rest = TimeSpan.FromTicks(Math.Clamp(rest.Ticks, 0, Math.Max(0, (st.Rueckfrage - st.Zeit).Ticks)));
        string bis = rest < TimeSpan.FromMinutes(1) ? "gleich fertig" : $"fertig in {Dauer(rest)}, wenn bis dahin kein besserer Plan kommt";
        return $"Rechnet seit {Dauer(st.Zeit)} – {bis}; spätestens nach {Dauer(st.Rueckfrage)} fragt das Programm.";
    }

    /// <summary>Die ehrliche Einschätzung bei der Rückfrage: ob der Plan noch besser wird.</summary>
    private static string Einschaetzung(Schwerpunktstand st) => st.Lauf.SeitVerbesserung < NochBesser
        ? $"Die Rechenzeit ist um. Weiterrechnen lohnt sich voraussichtlich: Der Plan wurde zuletzt vor {Dauer(st.Lauf.SeitVerbesserung)} besser."
        : "Die Rechenzeit ist um. Der Plan wird voraussichtlich kaum noch besser – in den letzten zwei Minuten kam kein besserer. Weiterrechnen ist trotzdem möglich.";

    /// <summary>Der Name eines Plans: nach der Wertung des Meinl-Generators steht sie statt des Schwerpunkts.</summary>
    private string Planname(Schwerpunkt s) => basisEinteilung.WieMeinl ? "Wertung wie Meinl" : Schwerpunkte.Name(s);

    /// <summary>
    /// Die Strafpunkte, die der Meinl-Generator beim Bewerten des Plans ungefähr nennt (Peter, 28.12.2026: „eine Möglichkeit,
    /// Pläne zu erzeugen, die man mit Meinl vergleichen kann“), auch beim guten Plan; <c>null</c>, wo es nichts zu vergleichen gibt.
    /// </summary>
    private Planpunkte? Meinlpunkte(Schwerpunktlauf lauf)
    {
        if (wahlSitzung is not { } s || hauptfenster.ZumVergleichMitMeinl is not { } einteilung || lauf is not { Plan: { Count: > 0 } plan })
        {
            return null;
        }

        if (meinlpunkte is not { } alt || !ReferenceEquals(alt.Plan, plan))
        {
            alt = (plan, Meinlaufteilung(s, einteilung, plan));
            meinlpunkte = alt;
        }

        return alt.Punkte;
    }

    private Planpunkte Meinlaufteilung(Plansitzung s, Stufeneinteilung einteilung, IReadOnlyList<Spiel> plan) =>
        Meinlwertung.Aufteilung(Referenzbewertung.Bewerten(s.Staffel with { BestehenderSpielplan = plan, Kriterienstufen = einteilung.Text() }, s.Optionen), hauptfenster.Meinlmassstab);

    private Plankachel Kachel(Schwerpunktlauf l, bool laeuft, string beschreibung, Planurteil? urteil)
    {
        return new Plankachel(
            l.Schwerpunkt,
            Planname(l.Schwerpunkt),
            beschreibung,
            Planfazit.Bilden(l, laeuft, urteil?.Spielbar, Wahlzeiten.Ruhe),
            urteil)
        {
            Rechnet = laeuft && l.Zustand == Schwerpunktzustand.Rechnet,
            Fertig = l.Zustand == Schwerpunktzustand.Ausgereizt || (!laeuft && l.Merkmale is not null),
            HatPlan = l.Merkmale is not null && l.Plan.Count > 0,
            Schlechteste = l.Schlechteste,
        };
    }

    private void ZieleLeeren()
    {
        Planstand = null;
        Ziele = [];
        Mannschaftskoepfe = [];
        Kurve = null;
        Suchspurbild = null;
        Meinltext = string.Empty;
        zielverlauf = new Zielverlauf();
        zielstand = null;
        meinlpunkte = null;
    }

    /// <summary>Beginnt die Suche (Seite „Ihr Plan“).</summary>
    private void WahlStarten(Plansitzung s)
    {
        WahlAbbrechen();
        SternBeenden();
        wahlSitzung = s;
        wahlstand = null;
        ZieleLeeren();
        WahlFrage = string.Empty;
        DiagrammSchliessen();
        wahlbewertung = null;
        ausweichgrenze = null;
        WahlStatus = "Das Programm rechnet den Plan …";
        basisEinteilung = eigeneEinteilung ?? Normaleinteilung(s.Staffel);
        OnPropertyChanged(nameof(Zielname));
        Staffel staffel = s.Staffel with { Kriterienstufen = basisEinteilung.Text(), Kriteriengrenzen = Kriteriengrenzen.Text(eigeneGrenzen) };
        wahlWechselVorKoppeln = hauptfenster.WechselVorKoppeln;
        wahlsuche = Schwerpunktsuche.Starten(staffel, s.Optionen, Wahlzeiten, wechselVorKoppeln: wahlWechselVorKoppeln);
        hauptfenster.Oberflaeche.WachHalten(true);
        wahltakt?.Dispose();
        wahltakt = new Timer(_ => hauptfenster.Oberflaeche.AufOberflaeche(WahlTakt), null, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(250));
        Seite = Normalseite.Wahl;
        LaufGeaendert();
    }

    /// <summary>Beendet die Suche; der letzte Stand bleibt.</summary>
    private void WahlBeenden()
    {
        wahltakt?.Dispose();
        wahltakt = null;
        if (wahlsuche is { } alt)
        {
            wahlstand = alt.Stand();
            wahlsuche = null;
            hauptfenster.Oberflaeche.WachHalten(false);
            _ = Task.Run(alt.Dispose, CancellationToken.None);
        }

        WahlFrage = string.Empty;
        KachelnBilden();
        LaufGeaendert();
    }

    /// <summary>Bricht die Suche ab und vergisst den Stand (neue Planung, andere Staffel).</summary>
    private void WahlAbbrechen()
    {
        WahlBeenden();
        wahlstand = null;
        ZieleLeeren();
        DiagrammSchliessen();
        OnPropertyChanged(nameof(HatAuswahl));
    }

    private void WahlTakt()
    {
        if (Interlocked.Exchange(ref imWahltakt, 1) == 1)
        {
            return;
        }

        try
        {
            if (wahlsuche is not { } laufend)
            {
                return;
            }

            if (!ReferenceEquals(hauptfenster.Sitzung, wahlSitzung))
            {
                WahlAbbrechen();
                return;
            }

            // Die Zeit läuft jede Sekunde weiter, die Zielliste wird nur alle zwei Sekunden neu gebildet (Peter, 23.12.2026).
            wahlstand = laufend.Stand();
            if (wahltakte++ % 8 != 0)
            {
                if (wahlstand is { Fertig: false, Angehalten: false })
                {
                    WahlStatus = Statuszeile(wahlstand, true, Wahlzeiten.Ruhe);
                }

                return;
            }

            if (wahlstand.Fertig)
            {
                WahlBeenden();
                return;
            }

            WahlFrage = wahlstand.Angehalten ? Einschaetzung(wahlstand) : string.Empty;
            KachelnBilden();
        }
        finally
        {
            Volatile.Write(ref imWahltakt, 0);
        }
    }

    /// <summary>Fortschritt, Ziele und Status aus dem letzten Stand der Suche.</summary>
    private void KachelnBilden()
    {
        if (wahlstand is not { } st)
        {
            return;
        }

        bool laeuft = wahlsuche is not null;
        Berechnungsoptionen optionen = wahlSitzung?.Optionen ?? Berechnungsoptionen.Standard;
        bool koppeln = wahlSitzung is { } sitzung && Schwerpunkte.MitKoppeln(sitzung.Staffel, optionen);
        Schwerpunktlauf l = st.Lauf;
        string beschreibung = Schwerpunkte.Beschreibung(l.Schwerpunkt, basisEinteilung, optionen, Schwerpunkte.KoppelnZuerst(l.Schwerpunkt, koppeln, wahlWechselVorKoppeln));
        Planstand = laeuft || l.Merkmale is not null ? Kachel(l, laeuft, beschreibung, UrteilBilden(l, optionen)) : null;
        ZieleBilden(l, optionen, st.Zeit, laeuft);
        string vergleich = basisEinteilung.WieMeinl ? string.Empty : " (nur zum Vergleich, danach wird hier nicht gerechnet)";
        Meinltext = Meinlpunkte(l) is { } m ? $"Strafpunkte im Meinl-Generator: etwa {m.Summe.ToString("N0", CultureInfo.GetCultureInfo("de-DE"))}{vergleich}" : string.Empty;
        Suchspurbild = laeuft && st.Bewegung is { } bewegung ? Suchspur.Bilden(bewegung, l.LoeserRechnet) : null;
        DiagrammBilden();
        WahlStatus = Statuszeile(st, laeuft, Wahlzeiten.Ruhe);
        NehmenCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Wie gut der Plan eines Laufs ist; neu bewertet wird nur, wenn sich der Plan geändert hat.</summary>
    private Planurteil? UrteilBilden(Schwerpunktlauf l, Berechnungsoptionen optionen)
    {
        if (l.Merkmale is null || l.Plan.Count == 0 || wahlSitzung is not { } s)
        {
            return null;
        }

        ausweichgrenze ??= Ausweichgrenze.Berechnen(s.Staffel, optionen, hauptfenster.Einteilung);
        if (wahlbewertung is not { } alt || !ReferenceEquals(alt.Plan, l.Plan))
        {
            alt = (l.Plan, s.Bewerten(l.Plan));
            wahlbewertung = alt;
        }

        return Planurteil.Bilden(l, alt.Bewertung, hauptfenster.Einteilung, l.SchrankeA, ausweichgrenze.Value, Sucheinteilung(s, l, optionen).Einteilung.B);
    }

    /// <summary>Wie die Suche die Ziele einteilt (Stufe B: was sie gleich nach der Pflicht senkt) und was sie danach, vor dem Feinschliff, senkt.</summary>
    private (Stufeneinteilung Einteilung, IReadOnlyCollection<Kostenkriterium> Vorgaben) Sucheinteilung(Plansitzung s, Schwerpunktlauf l, Berechnungsoptionen optionen)
    {
        bool koppeln = Schwerpunkte.KoppelnZuerst(l.Schwerpunkt, Schwerpunkte.MitKoppeln(s.Staffel, optionen), wahlWechselVorKoppeln);
        return (Schwerpunkte.Einteilung(l.Schwerpunkt, basisEinteilung, koppeln), [.. Schwerpunkte.Vorgaben(l.Schwerpunkt, basisEinteilung, koppeln).Keys]);
    }

    /// <summary>
    /// Ziele, Mannschaften und Kurve zum Plan; der Verlauf wächst mit jedem neuen Plan (nach <see cref="UrteilBilden"/>, das ihn
    /// bewertet). Die Tabelle wird nur neu gebildet, wenn sich der Plan oder ein Beweis geändert hat, sonst flackerte der Hinweis der Maus.
    /// </summary>
    private void ZieleBilden(Schwerpunktlauf l, Berechnungsoptionen optionen, TimeSpan zeit, bool laeuft)
    {
        if (l.Merkmale is not { } merkmale || wahlSitzung is not { } s || wahlbewertung is not { } bewertet || !ReferenceEquals(bewertet.Plan, l.Plan))
        {
            return;
        }

        // Wer wie der Meinl-Generator wertet, sieht dessen geschätzte Strafpunkte (Peter, 29.12.2026).
        Stufeneinteilung einteilung = hauptfenster.Einteilung;
        (Stufeneinteilung ordnung, IReadOnlyCollection<Kostenkriterium> vorgaben) = Sucheinteilung(s, l, optionen);
        Planpunkte? meinl = basisEinteilung.WieMeinl ? Meinlpunkte(l) : null;
        Planpunkte gewichtet = meinl ?? Abkuehlsuche.Rangpunkte(optionen, ordnung, vorgaben, bewertet.Bewertung, Ranggewichte.Belastung);
        if (zielverlauf.Erster is null)
        {
            AnfangAufnehmen(s, optionen, einteilung, ordnung, vorgaben);
        }

        zielverlauf.Aufnehmen(l.Plan, merkmale, einteilung.Zaehlen(bewertet.Bewertung).OhneTermin, meinl ?? Abkuehlsuche.Rangpunkte(optionen, ordnung, vorgaben, bewertet.Bewertung, Ranggewichte.Streng), laeuft ? zeit - l.SeitVerbesserung : zeit);
        zielverlauf.GrenzenAufnehmen(l.Grenzen, Zielliste.Bewiesen(l, bewertet.Bewertung, einteilung, ordnung.B, ausweichgrenze ?? 0), zeit);

        // Nach der Wertung des Meinl-Generators zählt nach der Pflicht alles zusammen; einen Feinschliff gibt es dort nicht.
        IReadOnlyCollection<Kostenkriterium> guete = basisEinteilung.WieMeinl ? einteilung.C.ToHashSet() : vorgaben;
        if (Zielliste.Bilden(l, bewertet.Bewertung, s.Staffel, optionen, einteilung, guete, gewichtet, zielverlauf, zeit) is not { } bild)
        {
            return;
        }

        Kurve = bild.Kurve;
        zielfarben = bild.Farben;
        if (zielstand is not { } alt || !ReferenceEquals(alt.Plan, l.Plan) || alt.Grenzen != zielverlauf.Grenzen.Count)
        {
            zielstand = (l.Plan, zielverlauf.Grenzen.Count);
            Mannschaftskoepfe = bild.Mannschaften;
            Ziele = bild.Gruppen;
        }
    }

    /// <summary>
    /// Der Anfang der Kurve: zufällig verteilte Spiele. Von mehreren solchen Plänen der mittlere, damit nicht der Zufall bestimmt, wie viel
    /// die Suche geschafft hat.
    /// </summary>
    private void AnfangAufnehmen(Plansitzung s, Berechnungsoptionen optionen, Stufeneinteilung einteilung, Stufeneinteilung ordnung, IReadOnlyCollection<Kostenkriterium> vorgaben)
    {
        const int Anzahl = 5;
        Stufeneinteilung? meinl = basisEinteilung.WieMeinl ? hauptfenster.ZumVergleichMitMeinl : null;
        var plaene = Enumerable.Range(1, Anzahl).Select(i =>
        {
            IReadOnlyList<Spiel> plan = Zufallsplan.Bilden(s.Staffel, optionen, i);
            Planbewertung bewertung = s.Bewerten(plan);
            return (Plan: plan, Bewertung: bewertung, Punkte: meinl is null ? Abkuehlsuche.Rangpunkte(optionen, ordnung, vorgaben, bewertung, Ranggewichte.Streng) : Meinlaufteilung(s, meinl, plan));
        });
        (IReadOnlyList<Spiel> mittlerer, Planbewertung b, Planpunkte punkte) = plaene.OrderBy(p => p.Punkte.Summe).ElementAt(Anzahl / 2);
        zielverlauf.Aufnehmen(mittlerer, Planmerkmale.Aus(b, einteilung), einteilung.Zaehlen(b).OhneTermin, punkte, TimeSpan.Zero);
    }

    /// <summary>„Diesen Plan nehmen“: Suche beenden, Plan als besten sichern, Ergebnis zeigen.</summary>
    private async Task NehmenAsync(Plankachel? kachel)
    {
        if (kachel is not { HatPlan: true } || wahlSitzung is not { } s || !ReferenceEquals(s, hauptfenster.Sitzung))
        {
            return;
        }

        WahlBeenden();
        IReadOnlyList<Spiel>? plan = wahlstand?.Lauf.Plan;
        if (plan is not { Count: > 0 })
        {
            return;
        }

        await SichernAsync(s, plan).ConfigureAwait(true);
        VerlaufLeeren();
        ErgebnisAufbauen(s, plan);
        Seite = Normalseite.Ergebnis;
        OnPropertyChanged(nameof(HatAuswahl));
    }
}
