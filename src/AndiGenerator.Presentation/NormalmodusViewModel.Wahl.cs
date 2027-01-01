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
using AndiGenerator.Engine.Schranke;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Seite „Ihr Plan“: Die <see cref="Schwerpunktsuche"/> rechnet einen Plan mit allen Kernen. Oben steht er in einer Liste mit den Plänen
/// früherer Läufe, darunter zeigt die Seite den gewählten: Verlauf, Mannschaften, Saison, Terminplan und Diagramme (Peter, 01.01.2027: alles
/// auf einer Seite). Nach zehn Minuten hält die Suche an und fragt – mit einer ehrlichen Einschätzung, ob Weiterrechnen lohnt.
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
    private Dictionary<IReadOnlyList<Spiel>, Planpunkte> meinlpunkte = new(ReferenceEqualityComparer.Instance);
    private (IReadOnlyList<Spiel> Lauf, IReadOnlyList<Spiel> Gezeigt, int Grenzen, int Allein, int Liste, bool Laeuft)? zielstand;
    private Schwerpunktsuche? wahlsuche;
    private Schwerpunktstand? wahlstand;
    private int? ausweichgrenze;
    private IReadOnlyList<Spiel>? ausgangsplan;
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
    private IRelayCommand? weiterrechnenCommand;
    private IRelayCommand? jetztWaehlenCommand;
    private IReadOnlyList<Zielzeile> zielzeilen = [];
    private string erfuellt = string.Empty;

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
        private set
        {
            if (SetProperty(ref planstand, value))
            {
                OnPropertyChanged(nameof(Plantitel));
                OnPropertyChanged(nameof(PlanIstGut));
                OnPropertyChanged(nameof(Plansatz));
            }
        }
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

    /// <summary>Holt die verfehlten Ziele des gewählten Plans, das wichtigste zuerst; ist eins gewählt, sind die übrigen blass.</summary>
    public IReadOnlyList<Zielzeile> Zielzeilen
    {
        get => zielzeilen;
        private set => SetProperty(ref zielzeilen, value);
    }

    /// <summary>Holt die Ziele, die der gewählte Plan ganz erreicht, in einer Zeile.</summary>
    public string Erfuellt
    {
        get => erfuellt;
        private set
        {
            if (SetProperty(ref erfuellt, value))
            {
                OnPropertyChanged(nameof(HatErfuellte));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es ganz erreichte Ziele gibt.</summary>
    public bool HatErfuellte => Erfuellt.Length > 0;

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
        private set
        {
            if (SetProperty(ref kurve, value))
            {
                OnPropertyChanged(nameof(HatKurve));
                AnsichtGeaendert();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es eine Kurve gibt.</summary>
    public bool HatKurve => Kurve is not null;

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

    /// <summary>Holt die Farben der Ziele, wie in der Kurve.</summary>
    public IReadOnlyDictionary<Kostenkriterium, Zielfarbe> Zielfarbtafel
    {
        get => zielfarben;
        private set => SetProperty(ref zielfarben, value);
    }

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

    /// <summary>Holt den Befehl „Weiterrechnen“ nach der Rückfrage.</summary>
    public IRelayCommand WeiterrechnenCommand => weiterrechnenCommand ??= new RelayCommand(() =>
    {
        wahlsuche?.Weiterrechnen(WeiterDauer);
        WahlFrage = string.Empty;
    });

    /// <summary>Holt den Befehl „Jetzt wählen“: Die Suche endet, der Plan bleibt.</summary>
    public IRelayCommand JetztWaehlenCommand => jetztWaehlenCommand ??= new RelayCommand(WahlBeenden);

    private static string Statuszeile(Schwerpunktstand st, bool laeuft, TimeSpan ruhe)
    {
        if (!laeuft)
        {
            return st.Lauf.Merkmale is null ? "Kein Plan gefunden." : $"Fertig nach {Dauer(st.Zeit)}.";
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

        if (!meinlpunkte.TryGetValue(plan, out Planpunkte? punkte))
        {
            punkte = Meinlaufteilung(s, einteilung, plan);
            meinlpunkte[plan] = punkte;
        }

        return punkte;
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
        Zielzeilen = [];
        Erfuellt = string.Empty;
        Kurve = null;
        Suchspurbild = null;
        Meinltext = string.Empty;
        Laufvergleich = null;
        zielverlauf = new Zielverlauf();
        zielstand = null;
        gezeigterLauf = null;
        AnsichtLeeren();
        meinlpunkte = new Dictionary<IReadOnlyList<Spiel>, Planpunkte>(ReferenceEqualityComparer.Instance);
    }

    /// <summary>Beginnt die Suche (Seite „Ihr Plan“).</summary>
    /// <param name="s">Die Sitzung.</param>
    /// <param name="start">Der Plan, von dem aus sie weiterrechnet, oder <c>null</c> für einen Lauf von vorn.</param>
    private void WahlStarten(Plansitzung s, IReadOnlyList<Spiel>? start = null)
    {
        SeiteVorbereiten(s);
        ausgangsplan = start;
        WahlStatus = "Das Programm rechnet den Plan …";
        Staffel staffel = s.Staffel with { Kriterienstufen = basisEinteilung.Text(), Kriteriengrenzen = Kriteriengrenzen.Text(eigeneGrenzen) };
        wahlsuche = Schwerpunktsuche.Starten(staffel, s.Optionen, Wahlzeiten, wechselVorKoppeln: wahlWechselVorKoppeln, gedaechtnis: gedaechtnis, start: start);
        hauptfenster.Oberflaeche.WachHalten(true);
        TaktStarten();
        Seite = Normalseite.Wahl;
        Ansicht = Planansicht.Verlauf;
        LaufGeaendert();
    }

    private void TaktStarten()
    {
        wahltakt?.Dispose();
        wahltakt = new Timer(_ => hauptfenster.Oberflaeche.AufOberflaeche(WahlTakt), null, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(250));
    }

    /// <summary>Räumt die Seite „Ihr Plan“ auf und holt die Pläne früherer Läufe.</summary>
    private void SeiteVorbereiten(Plansitzung s)
    {
        WahlAbbrechen();
        SternBeenden();
        wahlSitzung = s;
        WahlFrage = string.Empty;
        wahlbewertung = null;
        ausweichgrenze = null;
        basisEinteilung = eigeneEinteilung ?? Normaleinteilung(s.Staffel);
        wahlWechselVorKoppeln = hauptfenster.WechselVorKoppeln;
        allePlaene = false;
        OnPropertyChanged(nameof(Zielname));
        WissenLaden(s);
        FruehereLaden(s);
    }

    /// <summary>Beendet die Suche; der letzte Stand bleibt.</summary>
    private void WahlBeenden()
    {
        wahltakt?.Dispose();
        wahltakt = null;
        if (wahlSitzung is { } n)
        {
            NachEnden(n, auchKurz: true);
        }

        if (wahlsuche is { } alt)
        {
            wahlstand = MitWissen(alt.Stand());
            wahlsuche = null;
            hauptfenster.Oberflaeche.WachHalten(false);
            _ = Task.Run(alt.Dispose, CancellationToken.None);
            LaufAufheben(wahlstand);
            if (wahlSitzung is { } s)
            {
                WissenAufheben(s, wahlstand.Lauf);
            }
        }

        WahlFrage = string.Empty;
        KachelnBilden();
        LaufGeaendert();
    }

    /// <summary>Bricht die Suche ab und vergisst den Stand (neue Planung, andere Staffel).</summary>
    private void WahlAbbrechen()
    {
        WahlBeenden();
        NachLeeren();
        wahlstand = null;
        gewaehlt = null;
        dieserLauf = null;
        fruehere = [];
        ZieleLeeren();
        zielwahl = [];
        Planbild = null;
        diagrammStand = null;
        OnPropertyChanged(nameof(HatZielwahl));
    }

    private void WahlTakt()
    {
        if (Interlocked.Exchange(ref imWahltakt, 1) == 1)
        {
            return;
        }

        try
        {
            if (Laeuft && !ReferenceEquals(hauptfenster.Sitzung, wahlSitzung))
            {
                WahlAbbrechen();
                return;
            }

            if (nachsuche is { } nach)
            {
                NachTakt(wahlSitzung!, nach);
                return;
            }

            if (wahlsuche is not { } laufend)
            {
                return;
            }

            // Die Zeit läuft jede Sekunde weiter, die Zielliste wird nur alle zwei Sekunden neu gebildet (Peter, 23.12.2026).
            wahlstand = MitWissen(laufend.Stand());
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

    /// <summary>Fortschritt, Ziele und Status aus dem letzten Stand der Suche; zu sehen ist ihr Plan oder der eines früheren Laufs.</summary>
    private void KachelnBilden()
    {
        if (wahlSitzung is not { } s || (wahlstand is null && gewaehlt is null))
        {
            return;
        }

        bool laeuft = wahlsuche is not null || nachsuche is not null;
        Berechnungsoptionen optionen = s.Optionen;
        Schwerpunktlauf? jetzt = wahlstand?.Lauf;
        Planbewertung? bewertung = jetzt is null ? null : LaufBewerten(s, jetzt);
        Schwerpunktlauf l = gewaehlt is { } frueher ? LaufVon(s, frueher, jetzt) : jetzt!;
        Planbewertung? gezeigte = gewaehlt?.Bewertung ?? bewertung;
        gezeigterLauf = gezeigte is null ? null : (l, gezeigte);
        string beschreibung = Schwerpunkte.Beschreibung(l.Schwerpunkt, basisEinteilung, optionen, Schwerpunkte.KoppelnZuerst(l.Schwerpunkt, Schwerpunkte.MitKoppeln(s.Staffel, optionen), wahlWechselVorKoppeln));
        Planurteil? guete = gezeigte is null ? null : UrteilBilden(s, l, gezeigte, optionen);
        Planstand = (gewaehlt, laeuft || l.Merkmale is not null) switch
        {
            ({ } f, _) => Kachel(l, laeuft: false, beschreibung, guete) with { Fazit = Planfazit.Frueher(FruehererPlan.Bezeichnung(f.Datei, Heute), guete?.Spielbar ?? false) },
            (_, true) => Kachel(l, laeuft, beschreibung, guete),
            _ => null,
        };
        ZieleBilden(s, optionen, jetzt is not null && bewertung is not null ? (jetzt, bewertung) : gezeigterLauf, laeuft);
        string vergleich = basisEinteilung.WieMeinl ? string.Empty : " (nur zum Vergleich, danach wird hier nicht gerechnet)";
        Meinltext = Meinlpunkte(l) is { } m ? $"Strafpunkte im Meinl-Generator: etwa {m.Summe.ToString("N0", CultureInfo.GetCultureInfo("de-DE"))}{vergleich}" : string.Empty;
        Suchspurbild = laeuft && wahlstand is { Bewegung: { } bewegung } ? Suchspur.Bilden(bewegung, wahlstand.Lauf.LoeserRechnet) : null;
        DiagrammBilden();
        WahlStatus = wahlstand switch
        {
            null => "Pläne früherer Läufe, bewertet nach den jetzigen Daten und Einstellungen.",
            { } st when nachlauf => Nachstatus(st, laeuft),
            { } st => Statuszeile(st, laeuft, Wahlzeiten.Ruhe),
        };
        AnsichtBilden();
        OnPropertyChanged(nameof(HatVerlauf));
        OnPropertyChanged(nameof(ZeigtVerlauf));
        PlanbefehleMelden();
    }

    /// <summary>Die Bewertung des Plans eines Laufs; neu bewertet wird nur, wenn sich der Plan geändert hat.</summary>
    private Planbewertung? LaufBewerten(Plansitzung s, Schwerpunktlauf l)
    {
        if (l.Merkmale is null || l.Plan.Count == 0)
        {
            return null;
        }

        if (wahlbewertung is not { } alt || !ReferenceEquals(alt.Plan, l.Plan))
        {
            alt = (l.Plan, s.Bewerten(l.Plan));
            wahlbewertung = alt;
        }

        return alt.Bewertung;
    }

    /// <summary>Wie gut ein Plan ist.</summary>
    private Planurteil UrteilBilden(Plansitzung s, Schwerpunktlauf l, Planbewertung bewertung, Berechnungsoptionen optionen)
    {
        ausweichgrenze ??= Ausweichgrenze.Berechnen(s.Staffel, optionen, hauptfenster.Einteilung);
        return Planurteil.Bilden(l, bewertung, hauptfenster.Einteilung, l.SchrankeA, ausweichgrenze.Value, Sucheinteilung(s, l, optionen).Einteilung.B);
    }

    /// <summary>Wie die Suche die Ziele einteilt (Stufe B: was sie gleich nach der Pflicht senkt) und was sie danach, vor dem Feinschliff, senkt.</summary>
    private (Stufeneinteilung Einteilung, IReadOnlyCollection<Kostenkriterium> Vorgaben) Sucheinteilung(Plansitzung s, Schwerpunktlauf l, Berechnungsoptionen optionen)
    {
        bool koppeln = Schwerpunkte.KoppelnZuerst(l.Schwerpunkt, Schwerpunkte.MitKoppeln(s.Staffel, optionen), wahlWechselVorKoppeln);
        return (Schwerpunkte.Einteilung(l.Schwerpunkt, basisEinteilung, koppeln), [.. Schwerpunkte.Vorgaben(l.Schwerpunkt, basisEinteilung, koppeln).Keys]);
    }

    /// <summary>
    /// Ziele, Mannschaften und Kurve; der Verlauf wächst mit jedem neuen Plan des Laufs, Ziele und Mannschaften gehören zum gezeigten Plan. Die
    /// Tabelle wird nur neu gebildet, wenn sich der Plan oder ein Beweis geändert hat, sonst flackerte der Hinweis der Maus.
    /// </summary>
    private void ZieleBilden(Plansitzung s, Berechnungsoptionen optionen, (Schwerpunktlauf Lauf, Planbewertung Bewertung)? neuer, bool laeuft)
    {
        if (neuer is not { Lauf: { Merkmale: { } merkmale } l } n || gezeigterLauf is not { } zeigt)
        {
            return;
        }

        // Wer wie der Meinl-Generator wertet, sieht dessen geschätzte Strafpunkte (Peter, 29.12.2026).
        TimeSpan zeit = wahlstand?.Zeit ?? TimeSpan.Zero;
        Stufeneinteilung einteilung = hauptfenster.Einteilung;
        (Stufeneinteilung ordnung, IReadOnlyCollection<Kostenkriterium> vorgaben) = Sucheinteilung(s, l, optionen);
        Planpunkte Gewichtet(Schwerpunktlauf lauf, Planbewertung bewertung, Ranggewichte je) =>
            (basisEinteilung.WieMeinl ? Meinlpunkte(lauf) : null) ?? Abkuehlsuche.Rangpunkte(optionen, ordnung, vorgaben, bewertung, je);
        IReadOnlyDictionary<Kostenkriterium, int> Bewiesen(Schwerpunktlauf lauf, Planbewertung bewertung) => Zielliste.Bewiesen(lauf, bewertung, einteilung, ordnung.B, ausweichgrenze ?? 0);
        if (zielverlauf.Erster is null)
        {
            AnfangAufnehmen(s, optionen, einteilung, ordnung, vorgaben);
        }

        zielverlauf.Aufnehmen(l.Plan, merkmale, einteilung.Zaehlen(n.Bewertung).OhneTermin, Gewichtet(l, n.Bewertung, Ranggewichte.Streng), laeuft ? zeit - l.SeitVerbesserung : zeit);
        zielverlauf.GrenzenAufnehmen([.. l.Grenzen.Where(g => g.Art != Grenzart.Allein)], Bewiesen(l, n.Bewertung), zeit);

        // Nach der Wertung des Meinl-Generators zählt nach der Pflicht alles zusammen; einen Feinschliff gibt es dort nicht.
        IReadOnlyCollection<Kostenkriterium> guete = basisEinteilung.WieMeinl ? einteilung.C.ToHashSet() : vorgaben;
        Zielbild? bild = Zielliste.Bilden(
            zeigt.Lauf,
            zeigt.Bewertung,
            s.Staffel,
            optionen,
            einteilung,
            guete,
            Gewichtet(zeigt.Lauf, zeigt.Bewertung, Ranggewichte.Belastung),
            Bewiesen(zeigt.Lauf, zeigt.Bewertung),
            zielverlauf,
            zeit);
        if (bild is null)
        {
            return;
        }

        Kurve = wahlstand is null || nachlauf ? null : bild.Kurve;
        Zielfarbtafel = bild.Farben;
        (IReadOnlyList<Spiel>, IReadOnlyList<Spiel>, int, int, int, bool) stand = (l.Plan, zeigt.Lauf.Plan, zielverlauf.Grenzen.Count, l.Grenzen.Where(g => g.Art == Grenzart.Allein).Sum(g => g.Wert + 1) + (l.SchrankeB ?? 0), listenstand, laeuft);
        if (zielstand != stand)
        {
            zielstand = stand;
            NachsatzBilden(laeuft, bild.Reihenfolge);
            Dictionary<Kostenkriterium, int> mindestens = FuerAllePlaene(l.Grenzen);
            Mannschaftskoepfe = bild.Mannschaften;
            Ziele = bild.Gruppen;
            Zielzeilen = [.. bild.Gruppen.SelectMany(g => g.Offene).OrderBy(z => z.Kriterien.Count == 0 ? -1 : bild.Reihenfolge.ToList().IndexOf(z.Kriterien[0])).Select(z => MitWunsch(z, mindestens) with { Blass = zielwahl.Count > 0 && !z.Kriterien.Any(zielwahl.Contains) })];
            Erfuellt = string.Join(" · ", bild.Gruppen.SelectMany(g => g.Erreichte));
            VergleichBilden(s, bild, laeuft);
        }
    }

    /// <summary>
    /// Der Anfang der Kurve: zufällig verteilte Spiele. Von mehreren solchen Plänen der mittlere, damit nicht der Zufall bestimmt, wie viel
    /// die Suche geschafft hat.
    /// </summary>
    private void AnfangAufnehmen(Plansitzung s, Berechnungsoptionen optionen, Stufeneinteilung einteilung, Stufeneinteilung ordnung, IReadOnlyCollection<Kostenkriterium> vorgaben)
    {
        // Beim Weiterrechnen ist der Anfang der Plan, von dem es ausgeht.
        IReadOnlyList<Spiel>[] anfang = ausgangsplan is not null ? [ausgangsplan] : [.. Enumerable.Range(1, 5).Select(i => Zufallsplan.Bilden(s.Staffel, optionen, i))];
        Stufeneinteilung? meinl = basisEinteilung.WieMeinl ? hauptfenster.ZumVergleichMitMeinl : null;
        var plaene = anfang.Select(plan =>
        {
            Planbewertung bewertung = s.Bewerten(plan);
            return (Plan: plan, Bewertung: bewertung, Punkte: meinl is null ? Abkuehlsuche.Rangpunkte(optionen, ordnung, vorgaben, bewertung, Ranggewichte.Streng) : Meinlaufteilung(s, meinl, plan));
        });
        (IReadOnlyList<Spiel> mittlerer, Planbewertung b, Planpunkte punkte) = plaene.OrderBy(p => p.Punkte.Summe).ElementAt(anfang.Length / 2);
        zielverlauf.Aufnehmen(mittlerer, Planmerkmale.Aus(b, einteilung), einteilung.Zaehlen(b).OhneTermin, punkte, TimeSpan.Zero);
    }
}
