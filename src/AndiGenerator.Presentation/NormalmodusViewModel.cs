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
        OeffnenCommand = new AsyncRelayCommand(() => hauptfenster.OeffnenCommand.ExecuteAsync(null));
        PlanErstellenCommand = new AsyncRelayCommand(PlanungStartenAsync, () => hauptfenster.IstGeoeffnet && !Laeuft && hinderung.Length == 0);
        EinstellungenCommand = new AsyncRelayCommand(EinstellungenAsync, () => hauptfenster.IstGeoeffnet);
        OptionenCommand = new AsyncRelayCommand(OptionenAsync, () => hauptfenster.IstGeoeffnet);
        FertigCommand = new AsyncRelayCommand(FertigAsync, () => Laeuft && GewaehlterPlan() is not null);
        PauseCommand = new RelayCommand(PauseUmschalten, () => suche is not null);
        PlanungsbefehleAnlegen();
        ExportierenCommand = new AsyncRelayCommand(ExportierenAsync, () => Ausgabequelle() is not null);
        XmlExportierenCommand = new AsyncRelayCommand(() => Ausgabequelle() is { } q ? hauptfenster.PlanXmlExportierenAsync(q) : Task.CompletedTask, () => Ausgabequelle() is not null && hauptfenster.Sitzung is { IstClickTtDatei: true });
        DruckenCommand = new AsyncRelayCommand(() => hauptfenster.PlanDruckenAsync(Ausgabequelle()), () => Ausgabequelle() is not null);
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
                OnPropertyChanged(nameof(ZeigtWahl));
                AnsichtBilden();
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
    public bool Laeuft => angemeldet || wahlsuche is not null || nachsuche is not null;

    /// <summary>Holt einen Wert, der angibt, ob gerade gerechnet wird.</summary>
    public bool Rechnet => suche is { Pausiert: false };

    /// <summary>Holt einen Wert, der angibt, ob die Planung angehalten ist.</summary>
    public bool Pausiert => suche is { Pausiert: true };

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

    /// <summary>
    /// Holt den Befehl „Einstellungen“ (Peter, 20.12.2026): die Ansicht „Einstellungen“ des Expertenmodus in einem Fenster
    /// (Verband, Abstände, Runden, Gewichtungen); eine laufende Planung hält dafür an und plant danach weiter.
    /// </summary>
    public IAsyncRelayCommand OptionenCommand { get; }

    /// <summary>Holt den Befehl „Fertig – Plan übernehmen“.</summary>
    public IAsyncRelayCommand FertigCommand { get; }

    /// <summary>Holt den Befehl „Pause“ bzw. „Weiter“.</summary>
    public IRelayCommand PauseCommand { get; }

    /// <summary>Holt den Befehl „Für click-TT exportieren“.</summary>
    public IAsyncRelayCommand ExportierenCommand { get; }

    /// <summary>
    /// Holt den Befehl „Als click-TT-Datei“ (Peter, 22.12.2026): die click-TT-Datei mit dem Plan als bestehendem Spielplan, etwa zur
    /// Bewertung im Meinl-Generator.
    /// </summary>
    public IAsyncRelayCommand XmlExportierenCommand { get; }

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
        if (angemeldet)
        {
            return;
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
        IReadOnlyList<Spiel>? plan = GewaehlterPlan();

        // Was die Kette beim Rechnen versucht hat, zählt für die Begründung der Kriterien.
        ErgebniswissenUebernehmen();

        Plansitzung? s = laufSitzung;
        Abmelden();
        if (s is null || !ReferenceEquals(s, hauptfenster.Sitzung))
        {
            Seite = Normalseite.Start;
            return;
        }

        if (plan is { Count: > 0 })
        {
            await SichernAsync(s, plan).ConfigureAwait(true);
        }

        if (Normalplanung.BesterPlan(s) is not { } bester)
        {
            StartAufbauen();
            Seite = Normalseite.Start;
            return;
        }

        VerlaufLeeren();
        ErgebnisAufbauen(s, bester.Plan);
        Seite = Normalseite.Ergebnis;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        takt?.Dispose();
        takt = null;
        wahltakt?.Dispose();
        wahltakt = null;
        wahlsuche?.Dispose();
        wahlsuche = null;
        nachsuche?.Dispose();
        nachsuche = null;
        suche?.Dispose();
        suche = null;
    }

    /// <summary>
    /// Nach dem Öffnen einer Staffel (Peter, 19.12.2026; bis dahin startete die Planung sofort): Es geht immer zuerst durch die
    /// Einrichtung (im normalen Modus gibt es sie immer), danach wird geplant. Nur bei einer <see cref="Hinderung"/> bleibt die
    /// erste Seite mit den Dateien und der Prüfung.
    /// </summary>
    /// <param name="mannschaftsmeldung">Die mit geöffnete Mannschaftsmeldung (CSV), oder <c>null</c>.</param>
    /// <param name="terminwuensche">Der mit geöffnete Bericht „Terminwünsche“ (PDF), oder <c>null</c>.</param>
    /// <param name="hinweise">Hinweise zu Dateien, die nicht passten.</param>
    internal void StaffelGeoeffnet(string? mannschaftsmeldung, string? terminwuensche, IReadOnlyList<string> hinweise)
    {
        Abmelden();
        SternBeenden();
        SaisonLeeren();
        EinteilungVergessen();
        VerlaufLeeren();
        geoeffnet = (mannschaftsmeldung, terminwuensche, hinweise);
        StartAufbauen();
        Seite = Normalseite.Start;
        if (hauptfenster.IstNormal && hauptfenster.ZeigtEinrichtung && !HatHinderung)
        {
            einstellungenOffen = true;
            EinrichtungAnzeigen = true;
        }
    }

    /// <summary>Nach dem Schließen der Staffel: zurück zur ersten Seite.</summary>
    internal void StaffelGeschlossen()
    {
        Abmelden();
        SternBeenden();
        SaisonLeeren();
        EinteilungVergessen();
        VerlaufLeeren();
        geoeffnet = (null, null, []);
        StartAufbauen();
        Seite = Normalseite.Start;
    }

    /// <summary>Die Einrichtung ist abgeschlossen: wieder die Seiten des normalen Modus; nach „Einstellungen durchgehen“ weiter planen.</summary>
    /// <param name="nurFruehere">Ob statt zu planen die Pläne früherer Läufe zu zeigen sind.</param>
    internal void EinrichtungBeendet(bool nurFruehere)
    {
        bool weiter = einstellungenOffen;
        einstellungenOffen = false;
        EinrichtungAnzeigen = false;
        StartAufbauen();
        if (nurFruehere)
        {
            FruehereZeigen();
        }
        else if (weiter && hauptfenster.IstNormal && !HatHinderung)
        {
            _ = PlanungStartenAsync();
        }
    }

    /// <summary>
    /// Vor dem Öffnen einer anderen Staffel, dem Schließen oder dem Beenden des Programms: Die Planung endet ohne Rückfrage;
    /// gespeichert ist nur, was mit „Fertig“ übernommen wurde.
    /// </summary>
    /// <returns><c>true</c>, wenn der normale Modus eine Planung führte (dann ist nichts weiter zu sichern).</returns>
    internal Task<bool> LaufSichernAsync()
    {
        // Keine Vorgeschichte (Peter, 17.11.2026): Ohne „Fertig“ bleibt nichts gespeichert.
        bool lief = Laeuft;
        Abmelden();
        WahlBeenden();
        return Task.FromResult(lief);
    }

    /// <summary>Beim Wechsel in den Expertenmodus: Die Planung endet, der beste Plan bleibt (wenn er besser ist).</summary>
    /// <returns>Erledigt.</returns>
    internal Task VerlassenAsync() => UnterbrechenAsync();

    private static string Zahl(int n, string einzahl, string mehrzahl) => string.Create(Deutsch, $"{n} {(n == 1 ? einzahl : mehrzahl)}");

    private static string Dauer(TimeSpan zeit) => Planfazit.Dauer(zeit);

    private static string Marke(Stufe stufe) => stufe switch
    {
        Stufe.A => "MUSS",
        Stufe.B => "SOLL",
        _ => "KANN",
    };

    /// <summary>Die Probleme als Zeilen (Muss, Soll, Kann).</summary>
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
            return name + ": alle erfüllt.";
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
        OptionenCommand.NotifyCanExecuteChanged();
        FruehereZaehlen();
        if (hauptfenster.Sitzung is not Plansitzung s)
        {
            Dateien = [];
            Pruefung = string.Empty;
            Info = string.Empty;
            Hinderung = string.Empty;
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
        if (s.Korrekturhinweis.Length > 0)
        {
            pruef.Add(s.Korrekturhinweis);
        }

        Pruefung = string.Join(" · ", pruef) + ".";
        Info = string.Join(
            " · ",
            new[]
            {
                runde,
                Zahl(staffel.Mannschaften.Count, "Mannschaft", "Mannschaften"),
                wuensche ? "Terminmeldungen geladen" : "ohne Terminmeldungen (PDF)",
                setzliste ? "mit Setzliste" : "ohne Setzliste",
                s.KorrekturenUebernommen ? "mit Korrekturen aus dem Expertenmodus" : string.Empty,
            }.Where(t => t.Length > 0));
        Hinderung = (hauptfenster.KompaktAktiv, staffel.Mannschaften.Count < 2) switch
        {
            (true, _) => "Diese Klasse spielt in Kompaktspieltagen – sie wird im Expertenmodus geplant.",
            (_, true) => "Die Staffel hat weniger als zwei Mannschaften. Bitte unter „Wünsche der Vereine ändern“ die Mannschaften eintragen.",
            _ => string.Empty,
        };
    }

    /// <summary>
    /// Startet die Planung: offene Punkte der Einrichtung mit den Vorschlägen übernehmen, dann den Automodus des Hauptfensters
    /// starten (ohne Rückfrage zum Sichern – der beste Plan des normalen Modus bleibt ohnehin erhalten).
    /// </summary>
    private async Task PlanungStartenAsync()
    {
        if (angemeldet || startet)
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

            // Eine Generierung des Expertenmodus endet; der normale Modus sucht mit eigenen Läufen.
            hauptfenster.NormalBeenden();
            if (hauptfenster.Sitzung is not Plansitzung s || hauptfenster.KompaktAktiv)
            {
                Seite = Normalseite.Start;
                return;
            }

            // Ein Plan mit der Schwerpunktsuche (Peter, 28.12.2026).
            if (MitPlanwahl)
            {
                WahlStarten(s);
            }
            else
            {
                Anmelden(s);
            }
        }
        finally
        {
            startet = false;
        }
    }

    /// <summary>Hält an und sichert den besten Plan, ohne das Ergebnis zu zeigen (vor Einstellungen und Datenänderungen).</summary>
    private Task UnterbrechenAsync()
    {
        if (angemeldet)
        {
            Abmelden();
        }

        WahlBeenden();
        return Task.CompletedTask;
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

    /// <summary>„Einstellungen“: hält an, zeigt die Einstellungen in einem Fenster und plant danach weiter, wenn geplant wurde.</summary>
    private async Task OptionenAsync()
    {
        bool lief = Laeuft;
        await UnterbrechenAsync().ConfigureAwait(true);
        await hauptfenster.Oberflaeche.EinstellungenAnzeigenAsync(new OptionenAnsichtViewModel(hauptfenster)).ConfigureAwait(true);
        StartAufbauen();
        if (lief && hauptfenster.IstNormal && !HatHinderung)
        {
            await PlanungStartenAsync().ConfigureAwait(true);
        }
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
    /// Speichert den gewählten Plan als „Bester Plan (normaler Modus)“ für Ergebnis, Export und Druck. Jede Planung beginnt
    /// ohne Vorgeschichte (Peter, 17.11.2026): Ein früherer Plan wird einfach ersetzt.
    /// </summary>
    private async Task SichernAsync(Plansitzung s, IReadOnlyList<Spiel> plan)
    {
        try
        {
            s.PlanMerken(Normalplanung.BesterPlanName, plan);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            await hauptfenster.Oberflaeche.MeldenAsync("Plan speichern", "Der Plan ließ sich nicht speichern: " + fehler.Message).ConfigureAwait(true);
        }
    }

    private void PauseUmschalten()
    {
        if (suche is not { } laufend)
        {
            return;
        }

        laufend.Pausiert = !laufend.Pausiert;
        if (laufend.Pausiert)
        {
            laufuhr.Stop();
        }
        else
        {
            laufuhr.Start();
        }

        LaufGeaendert();
    }

    private void LaufGeaendert()
    {
        OnPropertyChanged(nameof(Laeuft));
        OnPropertyChanged(nameof(KannNachoptimieren));
        OnPropertyChanged(nameof(Rechnet));
        OnPropertyChanged(nameof(Pausiert));
        OnPropertyChanged(nameof(PauseText));
        PlanErstellenCommand.NotifyCanExecuteChanged();
        FertigCommand.NotifyCanExecuteChanged();
        PauseCommand.NotifyCanExecuteChanged();
        ZurueckCommand.NotifyCanExecuteChanged();
        JetztBeendenCommand?.NotifyCanExecuteChanged();

        hauptfenster.NormalAnsichtGeaendert();
    }

    /// <summary>Das Ergebnis: Fazit, Belege (was bewiesen ist), was den Vereinen zu sagen ist, Terminplan und Diagramme.</summary>
    private void ErgebnisAufbauen(Plansitzung s, IReadOnlyList<Spiel> plan)
    {
        Planbewertung bewertung = s.Bewerten(plan);
        List<Planproblem> alle = [.. Planprobleme.Erstellen(bewertung)];
        Vereinshinweise = Zeilen(alle.Where(p => p.Stufe != Stufe.C));
        Feinschliffhinweise = Zeilen(alle.Where(p => p.Stufe == Stufe.C).Take(5));
        Stand st = Auswertung(bewertung);
        (FazitTitel, FazitGut) = (st.Harte, st.ABest, st.BBest) switch
        {
            (> 0, _, _) => ("Der Plan hat noch Fehler", false),
            (_, true, true) => ("Der Plan ist fertig – besser geht es bei Muss- und Soll-Kriterien nicht", true),
            (_, true, false) => ("Der Plan ist fertig – weniger Muss-Verstöße sind nicht möglich", true),
            _ => (st.SummeA == 0 ? "Der Plan ist fertig" : "Der Plan ist fertig – mit Muss-Verstößen", st.SummeA == 0),
        };
        var teile = new List<string>();
        if (st.Harte > 0)
        {
            teile.Add(Zahl(st.Harte, "Spiel ohne gültigen Termin", "Spiele ohne gültigen Termin"));
        }

        teile.Add(st.SummeA == 0 ? "alle Muss-Kriterien erfüllt" : Zahl(st.SummeA, "Muss-Verstoß", "Muss-Verstöße"));
        teile.Add(st.SummeB == 0 ? "alle Soll-Kriterien erfüllt" : Zahl(st.SummeB, "Soll-Verstoß", "Soll-Verstöße"));
        teile.Add(Zahl(st.SummeC, "Kann-Verstoß", "Kann-Verstöße"));
        FazitText = string.Join(" · ", teile);
        Belege = BelegeBilden(st);
        GemerkterPlanEintragSuchen(s);
        Reiter = 0;
        SaisonBilden(s, plan, bewertung, vergleichen: false);
        ErgebnistachosBilden(bewertung, plan.Count, st);
        SternStarten(s, plan, bewertung);
    }

    /// <summary>Die Belege des Ergebnisses: je Stufe, was bewiesen ist, dazu die Ziele des Klassenleiters.</summary>
    private List<string> BelegeBilden(Stand st)
    {
        var liste = new List<string>();
        if (st.Harte > 0)
        {
            liste.Add(Zahl(st.Harte, "Spiel hat", "Spiele haben") + " keinen gültigen Termin – bitte im Terminplan prüfen.");
        }

        liste.Add(StufenBeleg("Muss-Kriterien", st.SummeA, st.ABest, st.Harte == 0 ? st.UntenA : null, "Verstoß", "Verstöße"));
        liste.Add(StufenBeleg("Soll-Kriterien", st.SummeB, st.BBest, st.ABest ? st.UntenB : null, "Verstoß", "Verstöße"));
        liste.Add($"Kann-Kriterien: {Zahl(st.SummeC, "Verstoß", "Verstöße")} – Einzelheiten zeigen die Diagramme.");
        foreach ((Kostenkriterium k, int g) in eigeneGrenzen.OrderBy(e => e.Key))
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

        PlanbefehleMelden();
    }

    private void PlanbefehleMelden()
    {
        ExportierenCommand.NotifyCanExecuteChanged();
        XmlExportierenCommand.NotifyCanExecuteChanged();
        DruckenCommand.NotifyCanExecuteChanged();
        UmbenennenCommand.NotifyCanExecuteChanged();
        VonHierWeiterCommand.NotifyCanExecuteChanged();
        NachoptimierenCommand.NotifyCanExecuteChanged();
        PlanLoeschenCommand.NotifyCanExecuteChanged();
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
