// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Einfach;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Der normale Modus (Peter, 10.11.2026): eine vom Experten geführte Planung für den Klassenleiter, der nur einmal im Jahr
/// plant. Nach dem Öffnen der Dateien gibt es keine Einrichtung: Offene Punkte übernimmt das Programm mit seinen Vorschlägen,
/// eine Zeile nennt, was gewählt wurde, und „Einstellungen durchgehen“ führt doch hindurch. Dann beginnt sofort der Automodus
/// (mit HiGHS, Teilneuplanung und Grenzen je Kriterium) unter einer einfachen Oberfläche: Schritte (erster Plan, Pflicht,
/// Wünsche, Feinschliff), ein Ratgeber in Sätzen, je Kriterium ein Balken mit dem, was bewiesen unvermeidbar ist, und
/// „Verbessern“ – das setzt ein Ziel (Grenze je Kriterium), und der Strich im Balken zeigt, was es bei den anderen kostet.
/// Rechts erklärt ein Feld das gewählte Kriterium mit den betroffenen Spielen und dem passenden Diagramm. „Fertig“ behält
/// den besten Plan („Bester Plan (normaler Modus)“; ein bisher besserer bleibt) und zeigt das Ergebnis mit den Belegen.
/// </summary>
public sealed partial class NormalmodusViewModel : ObservableObject, IDisposable
{
    /// <summary>Ohne Verbesserung seit so vielen Sekunden empfiehlt der Ratgeber, den Plan zu übernehmen.</summary>
    public const int StillstandHinweisSekunden = 45;

    /// <summary>So lange wartet der Ratgeber auf ein Ziel, bevor er rät, es zu lockern.</summary>
    public const int ZielWartenSekunden = 60;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private readonly HauptfensterViewModel hauptfenster;
    private readonly Stopwatch laufuhr = new();
    private Normalseite seite = Normalseite.Start;
    private IReadOnlyList<Normaldatei> dateien = [];
    private string pruefung = string.Empty;
    private string info = string.Empty;
    private string hinderung = string.Empty;
    private string vorhanden = string.Empty;
    private bool einrichtungAnzeigen;
    private bool einstellungenOffen;
    private bool angemeldet;
    private bool beendet;
    private bool startet;
    private Plansitzung? laufSitzung;
    private (string? Mannschaftsmeldung, string? Terminwuensche, IReadOnlyList<string> Hinweise) geoeffnet = (null, null, []);
    private string fazitTitel = string.Empty;
    private string fazitText = string.Empty;
    private bool fazitGut;
    private string fazitVergleich = string.Empty;
    private IReadOnlyList<string> belege = [];
    private IReadOnlyList<Normalproblem> vereinshinweise = [];
    private IReadOnlyList<Normalproblem> feinschliffhinweise = [];
    private PlanQuelle? ergebnisQuelle;
    private TerminplanAnsichtViewModel? terminplan;
    private DiagrammAnsichtViewModel? diagramme;
    private int reiter;

    /// <summary>Initialisiert den normalen Modus.</summary>
    /// <param name="hauptfenster">Das Hauptfenster (Staffel, Automodus, Öffnen, Export).</param>
    internal NormalmodusViewModel(HauptfensterViewModel hauptfenster)
    {
        this.hauptfenster = hauptfenster;
        Pflicht = new Normalstufe(Stufe.A, "Pflicht", "Regeln, die ein Plan einhalten muss: Hallen, Pflichtspieltage, Auswärtskoppel, vereinsinterne Spiele.", "Alle Pflichtregeln sind eingehalten.");
        Wuensche = new Normalstufe(Stufe.B, "Wünsche der Vereine", "Was die Vereine gemeldet haben: Sperr- und Ausweichtermine, Heimkoppel, Nachbarmannschaften.", "Alle Wünsche der Vereine sind erfüllt.");
        Feinschliff = new Normalstufe(Stufe.C, "Feinschliff", "Was einen Plan angenehm macht: Wechsel Heim/Auswärts, Abstände, Pausen, Spieltage.", "Keine Schönheitsfehler.");
        Stufen = [Pflicht, Wuensche, Feinschliff];
        OeffnenCommand = new AsyncRelayCommand(() => hauptfenster.OeffnenCommand.ExecuteAsync(null));
        PlanErstellenCommand = new AsyncRelayCommand(PlanungStartenAsync, () => hauptfenster.IstGeoeffnet && !Laeuft && hinderung.Length == 0);
        EinstellungenCommand = new AsyncRelayCommand(EinstellungenAsync, () => hauptfenster.IstGeoeffnet);
        FertigCommand = new AsyncRelayCommand(FertigAsync, () => Laeuft);
        PauseCommand = new RelayCommand(PauseUmschalten, () => Laeuft);
        ErgebnisZeigenCommand = new RelayCommand(VorhandenenPlanZeigen, () => vorhanden.Length > 0 && !Laeuft);
        ExportierenCommand = new AsyncRelayCommand(() => ergebnisQuelle is PlanQuelle q ? hauptfenster.PlanExportierenAsync(q) : Task.CompletedTask, () => ergebnisQuelle is not null);
        DruckenCommand = new AsyncRelayCommand(() => hauptfenster.PlanDruckenAsync(ergebnisQuelle), () => ergebnisQuelle is not null);
        DatenCommand = new AsyncRelayCommand(DatenAendernAsync, () => hauptfenster.IstGeoeffnet);
        ZurueckCommand = new RelayCommand(() => Seite = Normalseite.Start, () => !Laeuft);
        ReiterCommand = new RelayCommand<string>(r => Reiter = int.Parse(r ?? "0", CultureInfo.InvariantCulture));
        hauptfenster.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(HauptfensterViewModel.ZeigtEinrichtung) or nameof(HauptfensterViewModel.Einrichtung))
            {
                hauptfenster.NormalAnsichtGeaendert();
            }
            else if (e.PropertyName is nameof(HauptfensterViewModel.Pausiert) or nameof(HauptfensterViewModel.Laeuft))
            {
                LaufGeaendert();
            }
        };
        Aktualisieren();
    }

    /// <summary>Holt die angezeigte Seite.</summary>
    public Normalseite Seite
    {
        get => seite;
        private set
        {
            if (SetProperty(ref seite, value))
            {
                OnPropertyChanged(nameof(ZeigtStart));
                OnPropertyChanged(nameof(ZeigtPlanung));
                OnPropertyChanged(nameof(ZeigtErgebnis));
                OnPropertyChanged(nameof(PlanungOhneAnsicht));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob die Seite „Dateien“ angezeigt wird.</summary>
    public bool ZeigtStart => Seite == Normalseite.Start;

    /// <summary>Holt einen Wert, der angibt, ob die Seite „Planung“ angezeigt wird.</summary>
    public bool ZeigtPlanung => Seite == Normalseite.Planung;

    /// <summary>Holt einen Wert, der angibt, ob die Seite „Ergebnis“ angezeigt wird.</summary>
    public bool ZeigtErgebnis => Seite == Normalseite.Ergebnis;

    /// <summary>Holt einen Wert, der angibt, ob eine Staffel geöffnet ist.</summary>
    public bool IstGeoeffnet => hauptfenster.IstGeoeffnet;

    /// <summary>Holt die Dateien aus click-TT (erste Seite).</summary>
    public IReadOnlyList<Normaldatei> Dateien
    {
        get => dateien;
        private set => SetProperty(ref dateien, value);
    }

    /// <summary>Holt das Ergebnis der Prüfung (erste Seite), z. B. „Geprüft: Vor- und Rückrunde …“.</summary>
    public string Pruefung
    {
        get => pruefung;
        private set => SetProperty(ref pruefung, value);
    }

    /// <summary>Holt in einer Zeile, was gewählt wurde (Seite „Planung“), z. B. „Vor- und Rückrunde · 10 Mannschaften · …“.</summary>
    public string Info
    {
        get => info;
        private set => SetProperty(ref info, value);
    }

    /// <summary>Holt, warum der normale Modus diese Staffel nicht planen kann (leer, wenn er es kann).</summary>
    public string Hinderung
    {
        get => hinderung;
        private set
        {
            if (SetProperty(ref hinderung, value))
            {
                OnPropertyChanged(nameof(HatHinderung));
                PlanErstellenCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es eine <see cref="Hinderung"/> gibt.</summary>
    public bool HatHinderung => Hinderung.Length > 0;

    /// <summary>Holt den Hinweis auf einen schon vorhandenen besten Plan (leer, wenn es keinen gibt).</summary>
    public string Vorhanden
    {
        get => vorhanden;
        private set
        {
            if (SetProperty(ref vorhanden, value))
            {
                OnPropertyChanged(nameof(HatVorhanden));
                ErgebnisZeigenCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es einen <see cref="Vorhanden"/>en Plan gibt.</summary>
    public bool HatVorhanden => Vorhanden.Length > 0;

    /// <summary>Holt einen Wert, der angibt, ob die Einrichtung gerade durchgegangen wird (dann liegt sie über den Seiten).</summary>
    public bool EinrichtungAnzeigen
    {
        get => einrichtungAnzeigen;
        private set
        {
            if (SetProperty(ref einrichtungAnzeigen, value))
            {
                hauptfenster.NormalAnsichtGeaendert();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob der normale Modus eine Planung führt (auch angehalten).</summary>
    public bool Laeuft => angemeldet;

    /// <summary>Holt einen Wert, der angibt, ob gerade gerechnet wird.</summary>
    public bool Rechnet => angemeldet && !hauptfenster.Pausiert;

    /// <summary>Holt einen Wert, der angibt, ob die Planung angehalten ist.</summary>
    public bool Pausiert => angemeldet && hauptfenster.Pausiert;

    /// <summary>Holt die Beschriftung des Knopfs „Pause“ bzw. „Weiter“.</summary>
    public string PauseText => Pausiert ? "Weiter" : "Pause";

    /// <summary>Holt die Überschrift des Kurz-Fazits (Seite „Ergebnis“).</summary>
    public string FazitTitel
    {
        get => fazitTitel;
        private set => SetProperty(ref fazitTitel, value);
    }

    /// <summary>Holt das Kurz-Fazit in einer Zeile.</summary>
    public string FazitText
    {
        get => fazitText;
        private set => SetProperty(ref fazitText, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob das Fazit gut ist.</summary>
    public bool FazitGut
    {
        get => fazitGut;
        private set => SetProperty(ref fazitGut, value);
    }

    /// <summary>Holt den Vergleich mit dem bisher besten Plan (leer, wenn es keinen gab).</summary>
    public string FazitVergleich
    {
        get => fazitVergleich;
        private set
        {
            if (SetProperty(ref fazitVergleich, value))
            {
                OnPropertyChanged(nameof(HatFazitVergleich));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es einen <see cref="FazitVergleich"/> gibt.</summary>
    public bool HatFazitVergleich => FazitVergleich.Length > 0;

    /// <summary>Holt, warum der Plan gut ist (Seite „Ergebnis“): je Stufe, was bewiesen ist, und die Ziele des Klassenleiters.</summary>
    public IReadOnlyList<string> Belege
    {
        get => belege;
        private set => SetProperty(ref belege, value);
    }

    /// <summary>Holt, was man den Vereinen sagen sollte (Muss und Soll).</summary>
    public IReadOnlyList<Normalproblem> Vereinshinweise
    {
        get => vereinshinweise;
        private set
        {
            if (SetProperty(ref vereinshinweise, value))
            {
                OnPropertyChanged(nameof(HatVereinshinweise));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es <see cref="Vereinshinweise"/> gibt.</summary>
    public bool HatVereinshinweise => Vereinshinweise.Count > 0;

    /// <summary>Holt die größten Punkte des Feinschliffs (Seite „Ergebnis“).</summary>
    public IReadOnlyList<Normalproblem> Feinschliffhinweise
    {
        get => feinschliffhinweise;
        private set => SetProperty(ref feinschliffhinweise, value);
    }

    /// <summary>Holt den Terminplan (während der Planung der beste Plan bis jetzt, danach das Ergebnis).</summary>
    public TerminplanAnsichtViewModel? Terminplan
    {
        get => terminplan;
        private set
        {
            if (SetProperty(ref terminplan, value))
            {
                OnPropertyChanged(nameof(PlanungOhneAnsicht));
            }
        }
    }

    /// <summary>Holt die Diagramme (während der Planung des besten Plans bis jetzt, danach des Ergebnisses).</summary>
    public DiagrammAnsichtViewModel? Diagramme
    {
        get => diagramme;
        private set => SetProperty(ref diagramme, value);
    }

    /// <summary>Holt oder setzt den Reiter: 0 Übersicht, 1 Terminplan, 2 Diagramme.</summary>
    public int Reiter
    {
        get => reiter;
        set
        {
            if (SetProperty(ref reiter, value))
            {
                OnPropertyChanged(nameof(ZeigtUebersicht));
                OnPropertyChanged(nameof(ZeigtTerminplan));
                OnPropertyChanged(nameof(ZeigtDiagramme));
                OnPropertyChanged(nameof(PlanungOhneAnsicht));
                PlanungsansichtNachziehen(erzwingen: true);
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob der Reiter „Übersicht“ gewählt ist.</summary>
    public bool ZeigtUebersicht => Reiter == 0;

    /// <summary>Holt einen Wert, der angibt, ob der Reiter „Terminplan“ gewählt ist.</summary>
    public bool ZeigtTerminplan => Reiter == 1;

    /// <summary>Holt einen Wert, der angibt, ob der Reiter „Diagramme“ gewählt ist.</summary>
    public bool ZeigtDiagramme => Reiter == 2;

    /// <summary>Holt einen Wert, der angibt, ob während der Planung Terminplan bzw. Diagramme gewählt sind, es aber noch keinen Plan gibt.</summary>
    public bool PlanungOhneAnsicht => ZeigtPlanung && !ZeigtUebersicht && Terminplan is null;

    /// <summary>Holt den Befehl „Dateien auswählen …“.</summary>
    public IAsyncRelayCommand OeffnenCommand { get; }

    /// <summary>Holt den Befehl „Plan erstellen“ bzw. „Weiter planen“.</summary>
    public IAsyncRelayCommand PlanErstellenCommand { get; }

    /// <summary>Holt den Befehl „Einstellungen durchgehen“: hält an, führt durch die Einrichtung und plant danach weiter.</summary>
    public IAsyncRelayCommand EinstellungenCommand { get; }

    /// <summary>Holt den Befehl „Fertig – Plan übernehmen“.</summary>
    public IAsyncRelayCommand FertigCommand { get; }

    /// <summary>Holt den Befehl „Pause“ bzw. „Weiter“.</summary>
    public IRelayCommand PauseCommand { get; }

    /// <summary>Holt den Befehl „Vorhandenen Plan ansehen“.</summary>
    public IRelayCommand ErgebnisZeigenCommand { get; }

    /// <summary>Holt den Befehl „Für click-TT exportieren“.</summary>
    public IAsyncRelayCommand ExportierenCommand { get; }

    /// <summary>Holt den Befehl „Für die Vereine drucken (PDF)“.</summary>
    public IAsyncRelayCommand DruckenCommand { get; }

    /// <summary>Holt den Befehl „Wünsche der Vereine ändern“ (Spielplandaten; danach wird neu geplant).</summary>
    public IAsyncRelayCommand DatenCommand { get; }

    /// <summary>Holt den Befehl „Zurück zu den Dateien“.</summary>
    public IRelayCommand ZurueckCommand { get; }

    /// <summary>Holt den Befehl, der einen Reiter wählt (Parameter „0“, „1“, „2“).</summary>
    public IRelayCommand<string> ReiterCommand { get; }

    /// <summary>Öffnet die Staffel aus Dateien, die auf die Ablage gezogen wurden.</summary>
    /// <param name="pfade">Die Dateien.</param>
    /// <returns>Erledigt, wenn die Staffel geöffnet ist (oder ein Hinweis kam).</returns>
    public Task AblegenAsync(IReadOnlyList<string> pfade) => hauptfenster.DateienOeffnenAsync(pfade);

    /// <summary>
    /// Stellt die Seiten nach dem Stand des Hauptfensters ein (nach dem Wechsel in den normalen Modus): Läuft dort eine
    /// Generierung, übernimmt der normale Modus sie (im Automodus).
    /// </summary>
    public void Aktualisieren()
    {
        if (hauptfenster.Laeuft && hauptfenster.IstGeoeffnet && !hauptfenster.KompaktAktiv)
        {
            if (!hauptfenster.Automodus)
            {
                hauptfenster.AutomodusCommand.Execute(null);
            }

            Anmelden(neu: !angemeldet);
            return;
        }

        if (angemeldet)
        {
            Abmelden();
        }

        StartAufbauen();
        if (Seite != Normalseite.Ergebnis || !hauptfenster.IstGeoeffnet)
        {
            Seite = Normalseite.Start;
        }
    }

    /// <summary>Beendet die Planung, behält den besten Plan und zeigt das Ergebnis.</summary>
    /// <returns>Erledigt, wenn das Ergebnis angezeigt wird.</returns>
    public async Task FertigAsync()
    {
        if (beendet || !angemeldet)
        {
            return;
        }

        beendet = true;
        Planstand? stand = hauptfenster.LaufenderStand;
        Abmelden();
        hauptfenster.NormalBeenden();
        if (hauptfenster.Sitzung is not Plansitzung s)
        {
            Seite = Normalseite.Start;
            return;
        }

        bool neu = stand is { Spiele.Count: > 0 } && await SichernAsync(s, stand).ConfigureAwait(true);
        if (Normalplanung.BesterPlan(s) is not { } bester)
        {
            StartAufbauen();
            Seite = Normalseite.Start;
            return;
        }

        ErgebnisAufbauen(s, bester.Plan, stand is not null && !neu);
        Seite = Normalseite.Ergebnis;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        takt?.Dispose();
        takt = null;
    }

    /// <summary>Nach dem Öffnen einer Staffel: im normalen Modus sofort planen (ohne Einrichtung), sonst die erste Seite.</summary>
    /// <param name="mannschaftsmeldung">Die mit geöffnete Mannschaftsmeldung (CSV), oder <c>null</c>.</param>
    /// <param name="terminwuensche">Der mit geöffnete Bericht „Terminwünsche“ (PDF), oder <c>null</c>.</param>
    /// <param name="hinweise">Hinweise zu Dateien, die nicht passten.</param>
    internal void StaffelGeoeffnet(string? mannschaftsmeldung, string? terminwuensche, IReadOnlyList<string> hinweise)
    {
        Abmelden();
        geoeffnet = (mannschaftsmeldung, terminwuensche, hinweise);
        StartAufbauen();
        Seite = Normalseite.Start;
        if (hauptfenster.IstNormal && !HatHinderung)
        {
            _ = PlanungStartenAsync();
        }
    }

    /// <summary>Nach dem Schließen der Staffel: zurück zur ersten Seite.</summary>
    internal void StaffelGeschlossen()
    {
        Abmelden();
        geoeffnet = (null, null, []);
        StartAufbauen();
        Seite = Normalseite.Start;
    }

    /// <summary>Die Einrichtung ist abgeschlossen: wieder die Seiten des normalen Modus; nach „Einstellungen durchgehen“ weiter planen.</summary>
    internal void EinrichtungBeendet()
    {
        bool weiter = einstellungenOffen;
        einstellungenOffen = false;
        EinrichtungAnzeigen = false;
        StartAufbauen();
        if (weiter && hauptfenster.IstNormal && !HatHinderung)
        {
            _ = PlanungStartenAsync();
        }
    }

    /// <summary>
    /// Vor dem Öffnen einer anderen Staffel, dem Schließen oder dem Beenden des Programms: Der beste Plan des laufenden Laufs
    /// wird behalten (wenn er besser ist), statt nach dem Sichern zu fragen.
    /// </summary>
    /// <returns><c>true</c>, wenn der normale Modus eine Planung führte (dann ist nichts weiter zu sichern).</returns>
    internal async Task<bool> LaufSichernAsync()
    {
        if (!angemeldet || hauptfenster.Sitzung is not Plansitzung s || hauptfenster.LaufenderStand is not Planstand stand)
        {
            return false;
        }

        await SichernAsync(s, stand).ConfigureAwait(true);
        hauptfenster.SicherungErledigt();
        return true;
    }

    private static string Zahl(int n, string einzahl, string mehrzahl) => string.Create(Deutsch, $"{n} {(n == 1 ? einzahl : mehrzahl)}");

    private static string Dauer(TimeSpan zeit) => zeit.TotalSeconds < 60
        ? string.Create(Deutsch, $"{zeit.TotalSeconds:0} s")
        : string.Create(Deutsch, $"{(int)zeit.TotalMinutes}:{zeit.Seconds:00} min");

    private static string Kurz(Planguete g) => string.Join(", ", new[]
    {
        g.Harte > 0 ? Zahl(g.Harte, "Spiel ohne Termin", "Spiele ohne Termin") : null,
        g.A > 0 ? Zahl(g.A, "Pflichtverstoß", "Pflichtverstöße") : "Pflicht erfüllt",
        g.Wuensche > 0 ? Zahl(g.Wuensche, "Wunsch offen", "Wünsche offen") : "alle Wünsche erfüllt",
    }.OfType<string>());

    private static string Marke(Stufe stufe) => stufe switch
    {
        Stufe.A => "MUSS",
        Stufe.B => "SOLL",
        _ => "GÜTE",
    };

    /// <summary>Die Probleme als Zeilen (Muss, Soll, Feinschliff).</summary>
    private static List<Normalproblem> Zeilen(IEnumerable<Planproblem> liste) =>
        [.. liste.Select(p => new Normalproblem(Marke(p.Stufe), p.Stufe, p.Wer, p.Was))];

    private static string Rundentext(Domain.Optionen.Rundenplanung runde) => runde switch
    {
        Domain.Optionen.Rundenplanung.Beide => "Vor- und Rückrunde",
        Domain.Optionen.Rundenplanung.Halbrunde => "Halbrunde",
        Domain.Optionen.Rundenplanung.NurVorrunde => "nur Vorrunde",
        Domain.Optionen.Rundenplanung.NurRueckrunde => "nur Rückrunde (die Vorrunde bleibt)",
        _ => "Corona-Rückrunde",
    };

    private static string StufenBeleg(string name, int summe, bool best, int? unten, string einzahl, string mehrzahl)
    {
        if (summe == 0)
        {
            return name + ": alles erfüllt.";
        }

        if (best)
        {
            return $"{name}: {Zahl(summe, einzahl, mehrzahl)} – weniger hat kein möglicher Plan (von HiGHS bewiesen).";
        }

        return unten is int u && u > 0
            ? $"{name}: {Zahl(summe, einzahl, mehrzahl)}, mindestens {u} sind unvermeidbar (von HiGHS bewiesen)."
            : $"{name}: {Zahl(summe, einzahl, mehrzahl)}.";
    }

    /// <summary>Baut die erste Seite (Dateien, Prüfung, Hinderung, vorhandener Plan) und die Infozeile der Planung.</summary>
    private void StartAufbauen()
    {
        OnPropertyChanged(nameof(IstGeoeffnet));
        PlanErstellenCommand.NotifyCanExecuteChanged();
        DatenCommand.NotifyCanExecuteChanged();
        EinstellungenCommand.NotifyCanExecuteChanged();
        if (hauptfenster.Sitzung is not Plansitzung s)
        {
            Dateien = [];
            Pruefung = string.Empty;
            Info = string.Empty;
            Hinderung = string.Empty;
            Vorhanden = string.Empty;
            return;
        }

        Staffel staffel = s.Staffel;
        Datenbearbeitung daten = s.DatenBearbeiten();
        bool wuensche = geoeffnet.Terminwuensche is not null || daten.TerminwunschVermerk.Length > 0;
        bool setzliste = staffel.Setzliste is not null || geoeffnet.Mannschaftsmeldung is not null || daten.MannschaftsmeldungVermerk.Length > 0;
        string runde = Rundentext(s.Optionen.Rundenplanung);
        Dateien =
        [
            new("Terminwünsche (XML)", "notwendig", $"{staffel.Name} · {staffel.Mannschaften.Count} Mannschaften", true),
            new("Terminmeldungen (PDF)", "empfohlen", "Hallen und Adressen für die 60-km-Regel, Bemerkungen der Vereine", wuensche),
            new("Mannschaftsmeldung (CSV)", "freiwillig", "Setzliste nach Spielstärke – starke Mannschaften treffen sich nicht zu früh", setzliste),
        ];
        var pruef = new List<string> { "Geprüft: " + runde };
        pruef.AddRange(geoeffnet.Hinweise);
        Pruefung = string.Join(" · ", pruef) + ".";
        Info = string.Join(
            " · ",
            runde,
            Zahl(staffel.Mannschaften.Count, "Mannschaft", "Mannschaften"),
            wuensche ? "Terminmeldungen geladen" : "ohne Terminmeldungen (PDF)",
            setzliste ? "mit Setzliste" : "ohne Setzliste");
        Hinderung = (hauptfenster.KompaktAktiv, staffel.Mannschaften.Count < 2) switch
        {
            (true, _) => "Diese Klasse spielt in Kompaktspieltagen – sie wird im Expertenmodus geplant.",
            (_, true) => "Die Staffel hat weniger als zwei Mannschaften. Bitte unter „Wünsche der Vereine ändern“ die Mannschaften eintragen.",
            _ => string.Empty,
        };
        Vorhanden = Normalplanung.BesterPlan(s) is { } bester
            ? string.Create(Deutsch, $"Es gibt schon einen Plan vom {bester.Zeit:ddd dd.MM., HH:mm} Uhr: {Kurz(bester.Guete)}.")
            : string.Empty;
    }

    /// <summary>
    /// Startet die Planung: offene Punkte der Einrichtung mit den Vorschlägen übernehmen, dann den Automodus des Hauptfensters
    /// starten (ohne Rückfrage zum Sichern – der beste Plan des normalen Modus bleibt ohnehin erhalten).
    /// </summary>
    private async Task PlanungStartenAsync()
    {
        if (hauptfenster.Laeuft || startet)
        {
            return;
        }

        startet = true;
        try
        {
            await hauptfenster.EinrichtungUebernehmenAsync().ConfigureAwait(true);
            StartAufbauen();
            if (hauptfenster.Sitzung is null || HatHinderung)
            {
                Seite = Normalseite.Start;
                return;
            }

            hauptfenster.NormalStarten();
            if (!hauptfenster.Laeuft)
            {
                Seite = Normalseite.Start;
                return;
            }

            Anmelden(neu: true);
        }
        finally
        {
            startet = false;
        }
    }

    /// <summary>Hält an und sichert den besten Plan, ohne das Ergebnis zu zeigen (vor Einstellungen und Datenänderungen).</summary>
    private async Task UnterbrechenAsync()
    {
        if (!angemeldet)
        {
            return;
        }

        Planstand? stand = hauptfenster.LaufenderStand;
        Abmelden();
        hauptfenster.NormalBeenden();
        if (hauptfenster.Sitzung is Plansitzung s && stand is { Spiele.Count: > 0 })
        {
            await SichernAsync(s, stand).ConfigureAwait(true);
        }
    }

    /// <summary>„Einstellungen durchgehen“: die Einrichtung (oder, wenn es nichts zu klären gibt, die Spielplandaten), danach weiter planen.</summary>
    private async Task EinstellungenAsync()
    {
        await UnterbrechenAsync().ConfigureAwait(true);
        if (hauptfenster.EinrichtungNeuAnzeigen())
        {
            einstellungenOffen = true;
            EinrichtungAnzeigen = true;
            return;
        }

        await DatenAendernAsync().ConfigureAwait(true);
    }

    /// <summary>„Wünsche der Vereine ändern“: hält an, öffnet die Spielplandaten und plant danach neu.</summary>
    private async Task DatenAendernAsync()
    {
        await UnterbrechenAsync().ConfigureAwait(true);
        await hauptfenster.DatenCommand.ExecuteAsync(null).ConfigureAwait(true);
        StartAufbauen();
        if (hauptfenster.IstNormal && !HatHinderung)
        {
            await PlanungStartenAsync().ConfigureAwait(true);
        }
    }

    /// <summary>
    /// Behält den Plan als „Bester Plan (normaler Modus)“, wenn es noch keinen gibt oder er besser ist – in der Rangfolge des
    /// Automodus: Spiele ohne Termin und Überschreitungen der Ziele, dann Pflicht, Wünsche und die Zahl der Schönheitsfehler.
    /// </summary>
    /// <returns><c>true</c>, wenn der Plan gespeichert wurde.</returns>
    private async Task<bool> SichernAsync(Plansitzung s, Planstand stand)
    {
        try
        {
            if (Normalplanung.BesterPlan(s) is { } bisher && !Besser(Rang(stand.Bewertung), Rang(s.Bewerten(bisher.Plan))))
            {
                return false;
            }

            s.PlanMerken(Normalplanung.BesterPlanName, stand.Spiele);
            return true;
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            await hauptfenster.Oberflaeche.MeldenAsync("Plan speichern", "Der Plan ließ sich nicht speichern: " + fehler.Message).ConfigureAwait(true);
            return false;
        }
    }

    private void PauseUmschalten()
    {
        if (!angemeldet)
        {
            return;
        }

        hauptfenster.PauseCommand.Execute(null);
        if (hauptfenster.Pausiert)
        {
            laufuhr.Stop();
        }
        else
        {
            laufuhr.Start();
        }

        LaufGeaendert();
    }

    private void VorhandenenPlanZeigen()
    {
        if (hauptfenster.Sitzung is Plansitzung s && Normalplanung.BesterPlan(s) is { } bester)
        {
            ErgebnisAufbauen(s, bester.Plan, false);
            Seite = Normalseite.Ergebnis;
        }
    }

    private void LaufGeaendert()
    {
        OnPropertyChanged(nameof(Laeuft));
        OnPropertyChanged(nameof(Rechnet));
        OnPropertyChanged(nameof(Pausiert));
        OnPropertyChanged(nameof(PauseText));
        PlanErstellenCommand.NotifyCanExecuteChanged();
        FertigCommand.NotifyCanExecuteChanged();
        PauseCommand.NotifyCanExecuteChanged();
        ErgebnisZeigenCommand.NotifyCanExecuteChanged();
        ZurueckCommand.NotifyCanExecuteChanged();
        hauptfenster.NormalAnsichtGeaendert();
    }

    /// <summary>Das Ergebnis: Fazit, Belege (was bewiesen ist), was den Vereinen zu sagen ist, Terminplan und Diagramme.</summary>
    private void ErgebnisAufbauen(Plansitzung s, IReadOnlyList<Spiel> plan, bool neuNichtBesser)
    {
        Planbewertung bewertung = s.Bewerten(plan);
        List<Planproblem> alle = [.. Planprobleme.Erstellen(bewertung)];
        Vereinshinweise = Zeilen(alle.Where(p => p.Stufe != Stufe.C));
        Feinschliffhinweise = Zeilen(alle.Where(p => p.Stufe == Stufe.C).Take(5));
        Stand st = Auswertung(bewertung, hauptfenster.SchrankeHolen());
        (FazitTitel, FazitGut) = (st.Harte, st.ABest, st.BBest) switch
        {
            (> 0, _, _) => ("Der Plan hat noch Fehler", false),
            (_, true, true) => ("Der Plan ist fertig – Pflicht und Wünsche bestmöglich", true),
            (_, true, false) => ("Der Plan ist fertig", true),
            _ => ("Der Plan ist fertig – mit Pflichtverstößen", st.SummeA == 0),
        };
        var teile = new List<string>();
        if (st.Harte > 0)
        {
            teile.Add(Zahl(st.Harte, "Spiel ohne gültigen Termin", "Spiele ohne gültigen Termin"));
        }

        teile.Add(st.SummeA == 0 ? "alle Pflichtregeln eingehalten" : Zahl(st.SummeA, "Pflichtverstoß", "Pflichtverstöße"));
        teile.Add(st.SummeB == 0 ? "alle Wünsche der Vereine erfüllt" : Zahl(st.SummeB, "Wunsch", "Wünsche") + " nicht erfüllt");
        teile.Add(Zahl(st.SummeC, "Schönheitsfehler", "Schönheitsfehler") + " im Feinschliff");
        FazitText = string.Join(" · ", teile);
        Belege = BelegeBilden(st);
        FazitVergleich = neuNichtBesser && Normalplanung.BesterPlan(s) is { } bisher
            ? string.Create(Deutsch, $"Der neue Lauf war nicht besser – der bisher beste Plan vom {bisher.Zeit:ddd dd.MM., HH:mm} Uhr bleibt.")
            : string.Empty;
        GemerkterPlanEintragSuchen(s);
        Reiter = 0;
    }

    /// <summary>Die Belege des Ergebnisses: je Stufe, was bewiesen ist, dazu die Ziele des Klassenleiters.</summary>
    private List<string> BelegeBilden(Stand st)
    {
        var liste = new List<string>();
        if (st.Harte > 0)
        {
            liste.Add(Zahl(st.Harte, "Spiel hat", "Spiele haben") + " keinen gültigen Termin – bitte im Terminplan prüfen.");
        }

        liste.Add(StufenBeleg("Pflicht", st.SummeA, st.ABest, st.Harte == 0 ? st.UntenA : null, "Verstoß", "Verstöße"));
        liste.Add(StufenBeleg("Wünsche der Vereine", st.SummeB, st.BBest, st.ABest ? st.UntenB : null, "Wunsch offen", "Wünsche offen"));
        liste.Add($"Feinschliff: {Zahl(st.SummeC, "Schönheitsfehler", "Schönheitsfehler")} – Einzelheiten zeigen die Diagramme.");
        foreach ((Kostenkriterium k, int g) in hauptfenster.Grenzen.OrderBy(e => e.Key))
        {
            int n = st.Kriterien.FirstOrDefault(q => q.Kriterium == k)?.Anzahl ?? 0;
            liste.Add(n <= g
                ? string.Create(Deutsch, $"Ihr Ziel „{Planqualitaet.Name(k)}: höchstens {g}“ ist eingehalten ({n}).")
                : string.Create(Deutsch, $"Ihr Ziel „{Planqualitaet.Name(k)}: höchstens {g}“ ist nicht ganz erreicht ({n})."));
        }

        return liste;
    }

    private void GemerkterPlanEintragSuchen(Plansitzung s)
    {
        if (s.GemerktePlaene().FirstOrDefault(e => e.Name == Normalplanung.BesterPlanName) is not { } eintrag)
        {
            ergebnisQuelle = null;
            Terminplan = null;
            Diagramme = null;
        }
        else
        {
            ergebnisQuelle = hauptfenster.GemerktenPlanNeuLesen(eintrag);
            AnsichtenZeigen(ergebnisQuelle);
        }

        ExportierenCommand.NotifyCanExecuteChanged();
        DruckenCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Terminplan und Diagramme für eine Planquelle (anlegen oder umstellen).</summary>
    private void AnsichtenZeigen(PlanQuelle quelle)
    {
        if (Terminplan is null || Diagramme is null)
        {
            Terminplan = new TerminplanAnsichtViewModel(hauptfenster, hauptfenster.AnsichtsId()) { Quelle = quelle };
            Diagramme = new DiagrammAnsichtViewModel(hauptfenster, hauptfenster.AnsichtsId()) { Quelle = quelle };
        }
        else
        {
            Terminplan.Quelle = quelle;
            Terminplan.Aktualisieren();
            Diagramme.Quelle = quelle;
            Diagramme.Aktualisieren();
        }
    }
}
