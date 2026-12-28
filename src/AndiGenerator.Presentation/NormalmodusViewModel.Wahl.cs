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
/// Die Seite „Pläne zur Wahl“ (Peter, 16.12.2026): Die <see cref="Schwerpunktsuche"/> rechnet die Schwerpunkte gleichzeitig, die
/// Seite zeigt sie als Kacheln mit Kennzahlen, Zustand und Urteil. Fast gleiche Pläne werden am Ende zusammengelegt; ein Klick in die Tabelle zeigt die Diagramme. Nach zehn
/// Minuten hält die Suche an und fragt – mit einer ehrlichen Einschätzung, ob Weiterrechnen lohnt. Ein Klick zeigt die Erläuterung,
/// „Diesen Plan nehmen“ das Ergebnis mit Terminplan, Diagrammen und Export.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    /// <summary>So viel länger rechnet „weiterrechnen“ bis zur nächsten Rückfrage.</summary>
    private static readonly TimeSpan WeiterDauer = TimeSpan.FromMinutes(5);

    /// <summary>Eine Verbesserung in dieser Zeit zählt bei der Rückfrage als „wird noch besser“.</summary>
    private static readonly TimeSpan NochBesser = TimeSpan.FromMinutes(2);

    private readonly Dictionary<Schwerpunkt, (IReadOnlyList<Spiel> Plan, Planbewertung Bewertung)> wahlbewertungen = [];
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
    private string zusammengelegt = string.Empty;
    private IAsyncRelayCommand<Plankachel?>? nehmenCommand;
    private IRelayCommand? weiterrechnenCommand;
    private IRelayCommand? jetztWaehlenCommand;
    private IRelayCommand? auswahlCommand;

    /// <summary>Holt oder setzt die Zeiten der Suche nach Plänen zur Wahl (Tests: kürzer).</summary>
    public Schwerpunktzeiten Wahlzeiten { get; set; } = Schwerpunktzeiten.Standard;

    /// <summary>
    /// Holt oder setzt einen Wert, der angibt, ob „Plan erstellen“ Pläne zur Wahl sucht (Standard) oder wie bisher einen Plan
    /// (Seite „Rechnen“; bleibt bis zum Rückbau für die Tests der alten Seite).
    /// </summary>
    public bool MitPlanwahl { get; set; } = true;

    /// <summary>Holt einen Wert, der angibt, ob die Seite „Pläne zur Wahl“ angezeigt wird.</summary>
    public bool ZeigtWahl => Seite == Normalseite.Wahl;

    /// <summary>Holt die Pläne – die Spalten der Vergleichstabelle (nur die, die zur Wahl stehen, und die, die noch warten).</summary>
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

    /// <summary>Holt, welche Pläne zusammengelegt wurden, z. B. „„Wünsche zuerst“ erreicht auch „Keine langen Serien“.“, oder leer.</summary>
    public string Zusammengelegt
    {
        get => zusammengelegt;
        private set
        {
            if (SetProperty(ref zusammengelegt, value))
            {
                OnPropertyChanged(nameof(HatZusammengelegt));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob Pläne zusammengelegt wurden.</summary>
    public bool HatZusammengelegt => Zusammengelegt.Length > 0;

    /// <summary>Holt einen Wert, der angibt, ob es zur Seite „Pläne zur Wahl“ zurückgeht (nach dem Wählen auf der Ergebnisseite).</summary>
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

    /// <summary>Der Plan, in dem ein weggefallener aufgeht – über eine Kette bis zu einem, der bleibt.</summary>
    private static Schwerpunkt Bleibender(Schwerpunktstand st, Schwerpunkt s)
    {
        var gesehen = new HashSet<Schwerpunkt>();
        while (gesehen.Add(s) && st.Auswahl.FirstOrDefault(a => a.Schwerpunkt == s) is { Bleibt: false, WieBei: Schwerpunkt weiter })
        {
            s = weiter;
        }

        return s;
    }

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

    private static string Statuszeile(Schwerpunktstand st, bool laeuft, int mitPlan, TimeSpan ruhe, TimeSpan mindestens)
    {
        if (!laeuft)
        {
            int nichtDran = st.Laeufe.Count(l => l.Merkmale is null);
            string fertig = mitPlan switch
            {
                0 => "Kein Plan gefunden.",
                1 when nichtDran > 0 => "Fertig – ein Plan.",
                1 => "Fertig.",
                _ => string.Create(CultureInfo.GetCultureInfo("de-DE"), $"Fertig – {mitPlan} Pläne mit verschiedenen Schwerpunkten. Wählen Sie einen aus."),
            };
            return nichtDran switch
            {
                0 => fertig,
                1 => fertig + " Ein weiterer kam nicht mehr dran (dafür länger rechnen lassen).",
                _ => fertig + string.Create(CultureInfo.GetCultureInfo("de-DE"), $" {nichtDran} weitere kamen nicht mehr dran (dafür länger rechnen lassen)."),
            };
        }

        if (st.Angehalten)
        {
            return $"Angehalten nach {Dauer(st.Zeit)}.";
        }

        // Ein Schwerpunkt endet, wenn er eine Weile nicht besser wurde; solange der Löser noch rechnet, wartet er doppelt so lange. Wartende
        // kommen erst danach dran (so viele gleichzeitig, wie gerade rechnen), jeder mindestens die Mindestzeit.
        int rechnen = st.Laeufe.Count(l => l.Zustand == Schwerpunktzustand.Rechnet);
        int warten = st.GrundplanFertig ? st.Laeufe.Count(l => l.Zustand == Schwerpunktzustand.Wartet) : 0;
        TimeSpan rest = st.Laeufe
            .Where(l => l.Zustand == Schwerpunktzustand.Rechnet)
            .Select(l => (l.LoeserRechnet ? 2 * ruhe : ruhe) - l.SeitVerbesserung)
            .DefaultIfEmpty(TimeSpan.Zero)
            .Max();
        rest += mindestens * Math.Ceiling(warten / (double)Math.Max(1, rechnen));
        rest = TimeSpan.FromTicks(Math.Clamp(rest.Ticks, 0, Math.Max(0, (st.Rueckfrage - st.Zeit).Ticks)));
        string bis = (rest < TimeSpan.FromMinutes(1), warten) switch
        {
            (true, _) => "gleich fertig",
            (_, 0) => $"fertig in {Dauer(rest)}, wenn bis dahin kein besserer Plan kommt",
            _ => $"voraussichtlich noch mindestens {Dauer(rest)}",
        };
        string danach = warten switch
        {
            0 => string.Empty,
            1 => " Ein weiterer Plan kommt danach dran.",
            _ => string.Create(CultureInfo.GetCultureInfo("de-DE"), $" {warten} weitere Pläne kommen danach dran (der Rechner rechnet nur so viele gleichzeitig, wie er schafft)."),
        };
        return $"Rechnet seit {Dauer(st.Zeit)} – {bis}; spätestens nach {Dauer(st.Rueckfrage)} fragt das Programm.{danach}";
    }

    /// <summary>
    /// Die ehrliche Einschätzung bei der Rückfrage: ob noch ein Plan besser wird und welche noch gar nicht dran waren (auf langsamen
    /// Rechnern rechnen weniger gleichzeitig).
    /// </summary>
    private static string Einschaetzung(Schwerpunktstand st, TimeSpan mindestens)
    {
        var besser = st.Laeufe
            .Where(l => l.Zustand is Schwerpunktzustand.Angehalten or Schwerpunktzustand.Rechnet && l.SeitVerbesserung < NochBesser)
            .Select(l => $"„{Schwerpunkte.Name(l.Schwerpunkt)}“ (zuletzt vor {Dauer(l.SeitVerbesserung)} besser)")
            .ToList();
        var offen = st.Laeufe.Where(l => l.Zustand == Schwerpunktzustand.Wartet).Select(l => $"„{Schwerpunkte.Name(l.Schwerpunkt)}“").ToList();
        string wird = besser.Count == 1 ? " wird" : " werden";
        string text = besser.Count == 0
            ? "Die Rechenzeit ist um. Der Plan wird voraussichtlich kaum noch besser – in den letzten zwei Minuten kam kein besserer."
            : "Die Rechenzeit ist um. Weiterrechnen lohnt sich voraussichtlich: " + string.Join(", ", besser) + wird + " noch besser.";
        if (offen.Count > 0)
        {
            int rechnen = Math.Max(1, st.Laeufe.Count(l => l.Zustand is Schwerpunktzustand.Angehalten or Schwerpunktzustand.Rechnet));
            TimeSpan dauer = mindestens * Math.Ceiling(offen.Count / (double)rechnen);
            string war = offen.Count == 1 ? "war" : "waren";
            text += $" Noch nicht dran {war} {string.Join(", ", offen)} – dafür etwa {Dauer(dauer)} weiterrechnen.";
        }

        return text;
    }

    /// <summary>Der Name eines Plans: nach der Wertung des Meinl-Generators steht sie statt des Schwerpunkts.</summary>
    private string Planname(Schwerpunkt s) => basisEinteilung.WieMeinl ? "Wertung wie Meinl" : Schwerpunkte.Name(s);

    /// <summary>
    /// Die Zeile mit den Strafpunkten, die der Meinl-Generator beim Bewerten des Plans ungefähr nennt (Peter, 28.12.2026: „eine Möglichkeit,
    /// Pläne zu erzeugen, die man mit Meinl vergleichen kann“), auch beim guten Plan.
    /// </summary>
    private IEnumerable<Planvergleichszeile> Meinlzeile(IReadOnlyList<Plankachel> liste, Schwerpunktstand st)
    {
        if (liste is not [var k] || wahlSitzung is not { } s || hauptfenster.ZumVergleichMitMeinl is not { } einteilung
            || st.Laeufe.First(l => l.Schwerpunkt == k.Schwerpunkt) is not { Plan: { Count: > 0 } plan })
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
                [new Planvergleichswert(alt.Punkte.ToString("N0", CultureInfo.GetCultureInfo("de-DE")), false, k.Schwerpunkt, null)],
                null),
        ];
    }

    private Plankachel Kachel(Schwerpunktstand st, Schwerpunktlauf l, Planwahl? wahl, bool laeuft, string beschreibung, Planurteil? urteil)
    {
        bool gleicht = l.Zustand == Schwerpunktzustand.Ueberholt || wahl is { Bleibt: false };
        string aehnlich = gleicht && (wahl?.WieBei ?? l.WieBei) is Schwerpunkt wie ? Schwerpunkte.Name(Bleibender(st, wie)) : string.Empty;
        return new Plankachel(
            l.Schwerpunkt,
            Planname(l.Schwerpunkt),
            beschreibung,
            Planfazit.Bilden(l, laeuft, st.GrundplanFertig, aehnlich, urteil?.Spielbar, Wahlzeiten.Ruhe),
            urteil)
        {
            Rechnet = laeuft && l.Zustand == Schwerpunktzustand.Rechnet,
            Fertig = l.Zustand is Schwerpunktzustand.Ausgereizt or Schwerpunktzustand.Beendet || (!laeuft && l.Merkmale is not null),
            HatPlan = l.Merkmale is not null && l.Plan.Count > 0,
            Schlechteste = l.Schlechteste,
        };
    }

    /// <summary>Beginnt die Suche nach Plänen zur Wahl (Seite „Pläne zur Wahl“).</summary>
    private void WahlStarten(Plansitzung s)
    {
        WahlAbbrechen();
        SternBeenden();
        wahlSitzung = s;
        wahlstand = null;
        Kacheln = [];
        Vergleich = [];
        WahlFrage = string.Empty;
        Zusammengelegt = string.Empty;
        DiagrammSchliessen();
        wahlbewertungen.Clear();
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
                    WahlStatus = Statuszeile(wahlstand, true, 0, Wahlzeiten.Ruhe, Wahlzeiten.Mindestens);
                }

                return;
            }

            if (wahlstand.Fertig)
            {
                WahlBeenden();
                return;
            }

            WahlFrage = wahlstand.Angehalten ? Einschaetzung(wahlstand, Wahlzeiten.Mindestens) : string.Empty;
            KachelnBilden();
        }
        finally
        {
            Volatile.Write(ref imWahltakt, 0);
        }
    }

    /// <summary>Kacheln, Stand und Zusammengelegtes aus dem letzten Stand der Suche.</summary>
    private void KachelnBilden()
    {
        if (wahlstand is not { } st)
        {
            return;
        }

        bool laeuft = wahlsuche is not null;
        Berechnungsoptionen optionen = wahlSitzung?.Optionen ?? Berechnungsoptionen.Standard;
        bool koppeln = wahlSitzung is { } sitzung && Schwerpunkte.MitKoppeln(sitzung.Staffel, optionen);
        var liste = new List<Plankachel>();
        var weg = new List<string>();
        foreach (Schwerpunktlauf l in st.Laeufe)
        {
            // Zusammengelegt wird erst am Ende (Peter, 17.12.2026: „Das Zusammenlegen von Varianten passiert dynamisch. Das soll erst
            // am Ende passieren.“) – solange gerechnet wird, steht jeder Plan da, ein überholter mit „ähnlich wie …“.
            Planwahl? wahl = st.Auswahl.FirstOrDefault(a => a.Schwerpunkt == l.Schwerpunkt);
            if (!laeuft && wahl is { Bleibt: false, WieBei: Schwerpunkt wie })
            {
                weg.Add($"„{Schwerpunkte.Name(l.Schwerpunkt)}“ in „{Schwerpunkte.Name(Bleibender(st, wie))}“");
                continue;
            }

            if (!laeuft && l.Merkmale is null)
            {
                continue;
            }

            liste.Add(Kachel(st, l, wahl, laeuft, Schwerpunkte.Beschreibung(l.Schwerpunkt, basisEinteilung, optionen, Schwerpunkte.KoppelnZuerst(l.Schwerpunkt, koppeln, wahlWechselVorKoppeln)), UrteilBilden(l, optionen, st.Laeufe.FirstOrDefault(x => x.Schwerpunkt == Schwerpunkt.Wuensche)?.SchrankeA)));
        }

        Kacheln = liste;
        Vergleich = [.. Vergleichszeilen([.. liste.Select(k => (k.Schwerpunkt, st.Laeufe.First(l => l.Schwerpunkt == k.Schwerpunkt).Merkmale))], hauptfenster.Einteilung), .. Meinlzeile(liste, st)];
        DiagrammBilden();
        Zusammengelegt = weg.Count == 0 ? string.Empty : "Zusammengelegt, weil der andere Plan dasselbe erreicht: " + string.Join(", ", weg) + ".";
        WahlStatus = Statuszeile(st, laeuft, liste.Count(k => k.HatPlan), Wahlzeiten.Ruhe, Wahlzeiten.Mindestens);
        NehmenCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Wie gut der Plan eines Laufs ist; neu bewertet wird nur, wenn sich der Plan geändert hat.</summary>
    private Planurteil? UrteilBilden(Schwerpunktlauf l, Berechnungsoptionen optionen, int? untenPflicht)
    {
        if (l.Merkmale is null || l.Plan.Count == 0 || wahlSitzung is not { } s)
        {
            return null;
        }

        ausweichgrenze ??= Ausweichgrenze.Berechnen(s.Staffel, optionen, hauptfenster.Einteilung);
        if (!wahlbewertungen.TryGetValue(l.Schwerpunkt, out var alt) || !ReferenceEquals(alt.Plan, l.Plan))
        {
            alt = (l.Plan, s.Bewerten(l.Plan));
            wahlbewertungen[l.Schwerpunkt] = alt;
        }

        bool koppeln = Schwerpunkte.KoppelnZuerst(l.Schwerpunkt, Schwerpunkte.MitKoppeln(s.Staffel, optionen), wahlWechselVorKoppeln);
        IReadOnlyList<Kostenkriterium> vorn = Schwerpunkte.Einteilung(l.Schwerpunkt, basisEinteilung, koppeln).B;
        return Planurteil.Bilden(l, alt.Bewertung, hauptfenster.Einteilung, untenPflicht, ausweichgrenze.Value, vorn);
    }

    /// <summary>„Diesen Plan nehmen“: Suche beenden, Plan als besten sichern, Ergebnis zeigen.</summary>
    private async Task NehmenAsync(Plankachel? kachel)
    {
        if (kachel is not { HatPlan: true } k || wahlSitzung is not { } s || !ReferenceEquals(s, hauptfenster.Sitzung))
        {
            return;
        }

        WahlBeenden();
        IReadOnlyList<Spiel>? plan = wahlstand?.Laeufe.FirstOrDefault(l => l.Schwerpunkt == k.Schwerpunkt)?.Plan;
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
