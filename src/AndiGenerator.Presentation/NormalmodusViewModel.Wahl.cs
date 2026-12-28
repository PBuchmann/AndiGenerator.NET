// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Seite „Ihr Plan“ (Peter, 28.12.2026, statt der „Pläne zur Wahl“): Die <see cref="Schwerpunktsuche"/> rechnet einen Plan mit allen
/// Kernen, die Seite zeigt Fortschritt, Urteil und Kennzahlen; ein Klick auf eine Zahl zeigt das Diagramm dazu. Nach zehn Minuten hält die
/// Suche an und fragt – mit einer ehrlichen Einschätzung, ob Weiterrechnen lohnt. „Diesen Plan nehmen“ zeigt das Ergebnis mit Terminplan,
/// Diagrammen und Export. Die Tabelle kann mehrere Pläne nebeneinander zeigen (für Planalternativen im Expertenmodus).
/// </summary>
public sealed partial class NormalmodusViewModel
{
    /// <summary>So viel länger rechnet „weiterrechnen“ bis zur nächsten Rückfrage.</summary>
    private static readonly TimeSpan WeiterDauer = TimeSpan.FromMinutes(5);

    /// <summary>Eine Verbesserung in dieser Zeit zählt bei der Rückfrage als „wird noch besser“.</summary>
    private static readonly TimeSpan NochBesser = TimeSpan.FromMinutes(2);

    private (IReadOnlyList<Spiel> Plan, Planbewertung Bewertung)? wahlbewertung;
    private (IReadOnlyList<Spiel> Plan, int Punkte)? meinlpunkte;
    private Schwerpunktsuche? wahlsuche;
    private Schwerpunktstand? wahlstand;
    private int? ausweichgrenze;
    private Plansitzung? wahlSitzung;
    private bool wahlWechselVorKoppeln;
    private Timer? wahltakt;
    private int imWahltakt;
    private int wahltakte;
    private IReadOnlyList<Plankachel> kacheln = [];
    private IReadOnlyList<Planvergleichszeile> vergleich = [];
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

    /// <summary>Holt die Pläne – die Spalten der Tabelle.</summary>
    public IReadOnlyList<Plankachel> Kacheln
    {
        get => kacheln;
        private set => SetProperty(ref kacheln, value);
    }

    /// <summary>Holt die Zeilen der Vergleichstabelle: je Kriterium der Wert jedes Plans.</summary>
    public IReadOnlyList<Planvergleichszeile> Vergleich
    {
        get => vergleich;
        private set => SetProperty(ref vergleich, value);
    }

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

    /// <summary>Holt den Befehl „Diesen Plan nehmen“ einer Spalte: Suche beenden, Plan sichern, Ergebnis zeigen.</summary>
    public IAsyncRelayCommand<Plankachel?> NehmenCommand => nehmenCommand ??= new AsyncRelayCommand<Plankachel?>(NehmenAsync, k => k is { HatPlan: true });

    /// <summary>Holt den Befehl „Weiterrechnen“ nach der Rückfrage.</summary>
    public IRelayCommand WeiterrechnenCommand => weiterrechnenCommand ??= new RelayCommand(() =>
    {
        wahlsuche?.Weiterrechnen(WeiterDauer);
        WahlFrage = string.Empty;
    });

    /// <summary>Holt den Befehl „Jetzt wählen“: Die Suche endet, die Kacheln bleiben.</summary>
    public IRelayCommand JetztWaehlenCommand => jetztWaehlenCommand ??= new RelayCommand(WahlBeenden);

    /// <summary>Holt den Befehl „Andere Pläne“ auf der Ergebnisseite: zurück zu den Kacheln.</summary>
    public IRelayCommand AuswahlCommand => auswahlCommand ??= new RelayCommand(() =>
    {
        if (wahlstand is not null)
        {
            Seite = Normalseite.Wahl;
            OnPropertyChanged(nameof(HatAuswahl));
        }
    });

    /// <summary>
    /// Die Vergleichstabelle (Peter, 17.12.2026: „die Vergleichsmöglichkeiten direkt auf der ersten Seite, am besten tabellarisch“,
    /// mit den Namen der Kriterien wie im Programm): Pflicht, Wünsche der Vereine mit ihren Teilen, Heim-/Auswärtswechsel, lange
    /// Serien, Mindestabstand, 2 Spiele pro Woche, Heim/Auswärts ausgeglichen – Teile und Seltenes nur, wenn ein Plan sie hat.
    /// </summary>
    /// <param name="plaene">Je Spalte der Plan und seine Kennzahlen, oder <c>null</c>, solange er keinen hat.</param>
    /// <param name="einteilung">
    /// Die Einteilung der Staffel (Peter, 21.12.2026: nach dem Verband): Pflicht ist Stufe A, die Wünsche der Vereine sind Stufe
    /// B, und die Teile darunter sind genau die Kriterien von B – so stimmt die Summe.
    /// </param>
    private static List<Planvergleichszeile> Vergleichszeilen(IReadOnlyList<(Schwerpunkt Schwerpunkt, Planmerkmale? Merkmale)> plaene, Stufeneinteilung einteilung)
    {
        var zeilen = new List<Planvergleichszeile>();
        if (plaene.All(p => p.Merkmale is null))
        {
            return zeilen;
        }

        void Zeile(string name, string erklaerung, Kostenkriterium? k, Func<Planmerkmale, int> wert, IReadOnlyList<Kostenkriterium> teile, bool unter = false, bool nurWennVorhanden = false)
        {
            int[] werte = [.. plaene.Select(p => p.Merkmale is null ? -1 : wert(p.Merkmale))];
            if (nurWennVorhanden && werte.All(w => w <= 0))
            {
                return;
            }

            int[] da = [.. werte.Where(w => w >= 0)];
            bool unterschiedlich = da.Distinct().Count() > 1;
            int beste = da.Length > 0 ? da.Min() : -1;
            zeilen.Add(new Planvergleichszeile(
                name,
                erklaerung,
                unter,
                [.. werte.Select((w, i) => new Planvergleichswert(w < 0 ? "–" : w.ToString(CultureInfo.GetCultureInfo("de-DE")), unterschiedlich && w == beste, plaene[i].Schwerpunkt, k) { HatDiagramm = w >= 0, Kriterien = teile, Zeile = name })],
                k));
        }

        static int Je(Planmerkmale m, Kostenkriterium k) => m.Anzahl.GetValueOrDefault(k);
        Kostenkriterium[] wechsel = [Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie];
        Kostenkriterium[] pflicht = [.. einteilung.A.Except(wechsel).Where(Stufeneinteilung.HatAnzahl)];
        Kostenkriterium[] wuensche = [.. einteilung.B.Except(wechsel).Where(Stufeneinteilung.HatAnzahl)];
        Zeile("Pflicht verletzt", string.Join(", ", pflicht.Select(Planqualitaet.Name)) + " – das muss eingehalten werden. Dazu Spiele ohne gültigen Termin.", null, m => m.Pflicht, pflicht);
        Zeile("Wünsche der Vereine offen", "Wünsche, die der Plan nicht erfüllt (Stufe B nach dem Verband; die Teile stehen darunter).", null, m => m.Wuensche, wuensche);
        foreach (Kostenkriterium k in wuensche)
        {
            Zeile(Planqualitaet.Name(k), Kriteriumserklaerung.Text(k), k, m => Je(m, k), [k], unter: true, nurWennVorhanden: true);
        }

        // Die übrigen Zeilen nur, wenn sie nicht schon als Teil der Pflicht oder der Wünsche zählen.
        bool Eigen(Kostenkriterium k) => !pflicht.Contains(k) && !wuensche.Contains(k);

        if (Eigen(Kostenkriterium.WechselFenster))
        {
            Zeile(Planqualitaet.Name(Kostenkriterium.WechselFenster), Kriteriumserklaerung.Text(Kostenkriterium.WechselFenster), Kostenkriterium.WechselFenster, m => Je(m, Kostenkriterium.WechselFenster), [Kostenkriterium.WechselFenster]);
        }

        if (Eigen(Kostenkriterium.WechselSerie))
        {
            Zeile(Planqualitaet.Name(Kostenkriterium.WechselSerie), Kriteriumserklaerung.Text(Kostenkriterium.WechselSerie), Kostenkriterium.WechselSerie, m => Je(m, Kostenkriterium.WechselSerie), [Kostenkriterium.WechselSerie], nurWennVorhanden: true);
        }

        if (Eigen(Kostenkriterium.DreiTageAbstand))
        {
            Zeile(Planqualitaet.Name(Kostenkriterium.DreiTageAbstand), Kriteriumserklaerung.Text(Kostenkriterium.DreiTageAbstand), Kostenkriterium.DreiTageAbstand, m => Je(m, Kostenkriterium.DreiTageAbstand), [Kostenkriterium.DreiTageAbstand]);
        }

        if (Eigen(Kostenkriterium.ZweiSpieleProWoche))
        {
            Zeile(Planqualitaet.Name(Kostenkriterium.ZweiSpieleProWoche), Kriteriumserklaerung.Text(Kostenkriterium.ZweiSpieleProWoche), Kostenkriterium.ZweiSpieleProWoche, m => Je(m, Kostenkriterium.ZweiSpieleProWoche), [Kostenkriterium.ZweiSpieleProWoche]);
        }

        if (Eigen(Kostenkriterium.UngleichHeimAuswaerts))
        {
            Zeile(Planqualitaet.Name(Kostenkriterium.UngleichHeimAuswaerts), Kriteriumserklaerung.Text(Kostenkriterium.UngleichHeimAuswaerts), Kostenkriterium.UngleichHeimAuswaerts, m => Je(m, Kostenkriterium.UngleichHeimAuswaerts), [Kostenkriterium.UngleichHeimAuswaerts], nurWennVorhanden: true);
        }

        // Peter, 23.12.2026: Diese beiden zählt auch der Meinl-Generator, und in einfachen Klassen entscheiden sie.
        if (Eigen(Kostenkriterium.Spielverteilung))
        {
            Zeile("Lange Spielpausen (Tage)", Kriteriumserklaerung.Text(Kostenkriterium.Spielverteilung), Kostenkriterium.Spielverteilung, m => Je(m, Kostenkriterium.Spielverteilung), [Kostenkriterium.Spielverteilung], nurWennVorhanden: true);
        }

        if (Eigen(Kostenkriterium.AbstandHeimAuswaerts))
        {
            Zeile("Abstand Hin-/Rückspiel", Kriteriumserklaerung.Text(Kostenkriterium.AbstandHeimAuswaerts), Kostenkriterium.AbstandHeimAuswaerts, m => Je(m, Kostenkriterium.AbstandHeimAuswaerts), [Kostenkriterium.AbstandHeimAuswaerts], nurWennVorhanden: true);
        }

        return zeilen;
    }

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
    /// Die Zeile mit den Strafpunkten, die der Meinl-Generator beim Bewerten des Plans ungefähr nennt (Peter, 28.12.2026: „eine Möglichkeit,
    /// Pläne zu erzeugen, die man mit Meinl vergleichen kann“), auch beim guten Plan.
    /// </summary>
    private IEnumerable<Planvergleichszeile> Meinlzeile(Schwerpunktlauf lauf)
    {
        if (wahlSitzung is not { } s || hauptfenster.ZumVergleichMitMeinl is not { } einteilung || lauf is not { Plan: { Count: > 0 } plan })
        {
            return [];
        }

        if (meinlpunkte is not { } alt || !ReferenceEquals(alt.Plan, plan))
        {
            alt = (plan, Meinlwertung.Strafpunkte(Referenzbewertung.Bewerten(s.Staffel with { BestehenderSpielplan = plan, Kriterienstufen = einteilung.Text() }, s.Optionen), hauptfenster.Meinlmassstab).Punkte);
            meinlpunkte = alt;
        }

        return
        [
            new Planvergleichszeile(
                "Strafpunkte in Meinl (etwa)",
                "So viele Strafpunkte nennt der Meinl-Generator ungefähr, wenn er diesen Plan bewertet (vorhandenen Spielplan bewerten).",
                false,
                [new Planvergleichswert(alt.Punkte.ToString("N0", CultureInfo.GetCultureInfo("de-DE")), false, lauf.Schwerpunkt, null)],
                null),
        ];
    }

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

    /// <summary>Beginnt die Suche (Seite „Ihr Plan“).</summary>
    private void WahlStarten(Plansitzung s)
    {
        WahlAbbrechen();
        SternBeenden();
        wahlSitzung = s;
        wahlstand = null;
        Kacheln = [];
        Vergleich = [];
        WahlFrage = string.Empty;
        DiagrammSchliessen();
        wahlbewertung = null;
        ausweichgrenze = null;
        WahlStatus = "Das Programm rechnet den Plan …";
        basisEinteilung = eigeneEinteilung ?? Normaleinteilung(s.Staffel);
        Staffel staffel = s.Staffel with { Kriterienstufen = basisEinteilung.Text(), Kriteriengrenzen = Kriteriengrenzen.Text(eigeneGrenzen) };
        wahlWechselVorKoppeln = hauptfenster.WechselVorKoppeln;
        wahlsuche = Schwerpunktsuche.Starten(staffel, s.Optionen, Wahlzeiten, wechselVorKoppeln: wahlWechselVorKoppeln);
        hauptfenster.Oberflaeche.WachHalten(true);
        wahltakt?.Dispose();
        wahltakt = new Timer(_ => hauptfenster.Oberflaeche.AufOberflaeche(WahlTakt), null, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(250));
        Seite = Normalseite.Wahl;
        LaufGeaendert();
    }

    /// <summary>Beendet die Suche; der letzte Stand bleibt (die Kacheln zeigen die fertigen Pläne).</summary>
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

    /// <summary>Bricht die Suche ab und vergisst die Kacheln (neue Planung, andere Staffel).</summary>
    private void WahlAbbrechen()
    {
        WahlBeenden();
        wahlstand = null;
        Kacheln = [];
        Vergleich = [];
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

            // Die Zeit läuft jede Sekunde weiter, die Tabelle wird nur alle zwei Sekunden neu gebildet (Peter, 23.12.2026).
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

    /// <summary>Kachel, Kennzahlen und Status aus dem letzten Stand der Suche.</summary>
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
        Kacheln = laeuft || l.Merkmale is not null ? [Kachel(l, laeuft, beschreibung, UrteilBilden(l, optionen))] : [];
        Vergleich = [.. Vergleichszeilen([(l.Schwerpunkt, l.Merkmale)], hauptfenster.Einteilung), .. Meinlzeile(l)];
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

        bool koppeln = Schwerpunkte.KoppelnZuerst(l.Schwerpunkt, Schwerpunkte.MitKoppeln(s.Staffel, optionen), wahlWechselVorKoppeln);
        IReadOnlyList<Kostenkriterium> vorn = Schwerpunkte.Einteilung(l.Schwerpunkt, basisEinteilung, koppeln).B;
        return Planurteil.Bilden(l, alt.Bewertung, hauptfenster.Einteilung, l.SchrankeA, ausweichgrenze.Value, vorn);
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
