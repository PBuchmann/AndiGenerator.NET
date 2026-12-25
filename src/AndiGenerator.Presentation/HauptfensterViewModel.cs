// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Xml;
using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Persistence.ClickTt;
using AndiGenerator.Persistence.Gemeinsam;
using AndiGenerator.Persistence.Plandaten;
using AndiGenerator.Rendering;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace AndiGenerator.Presentation;

/// <summary>
/// Hauptfenster: geöffnete Staffel, Steuerung der Generierung, Statuszeile und die Ansichten im Andock-Layout
/// (MIGRATIONSPLAN E15). Mehrere Ansichten können gleichzeitig sichtbar sein, jede mit eigener Planquelle.
/// </summary>
public sealed partial class HauptfensterViewModel : ObservableObject, IDisposable
{
    /// <summary>Dateiname der Anleitung neben dem Programm.</summary>
    public const string Anleitungsdatei = "Anleitung.pdf";

    /// <summary>Name des gemerkten Plans, unter dem nach einem unerwarteten Fehler der aktuelle Plan gesichert wird.</summary>
    public const string NotfallsicherungName = "Notfallsicherung";

    private const string KeinExportplan = "Kein Plan zum Exportieren – erst eine Generierung starten oder einen Plan wählen.";

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private static readonly Dateifilter PlanDateien = new("click-TT- und Plandateien", ["*.xml"]);

    /// <summary>Beim Öffnen auch die beiden weiteren Exporte aus click-TT: Mannschaftsmeldung (CSV) und Terminwünsche (PDF).</summary>
    private static readonly Dateifilter ClickTtDateien = new("click-TT-Dateien (XML, Mannschaftsmeldung, Terminwünsche)", ["*.xml", "*.csv", "*.pdf"]);

    private readonly IOberflaeche oberflaeche;
    private readonly Optimierungsdienst dienst;
    private readonly DockFabrik fabrik;
    private readonly List<AnsichtViewModel> ansichten = [];

    private readonly Dictionary<string, Planstand?> gemerkteStaende = new(StringComparer.Ordinal);
    private readonly Timer statusTakt;
    private readonly string eigeneBasis;
    private readonly string? uebernahmeAus;
    private Plansitzung? sitzung;
    private Planstand? laufenderStand;

    /// <summary>Abbruchfehler der Generierung, der schon gemeldet wurde (jeder wird nur einmal gemeldet).</summary>
    private Exception? gemeldeterFehler;

    /// <summary>Spiele des Plans, über dessen Sicherung schon entschieden ist (gesichert oder bewusst verworfen).</summary>
    private IReadOnlyList<Spiel>? sicherungEntschieden;
    private Planstand? clickTtStand;
    private IReadOnlyList<PlanQuelle> planquellen = [PlanQuelle.Laufend];
    private PlanQuelle? gewaehlterPlan;
    private string csvHinweis = KeinExportplan;
    private bool normalTrotzVereinswuenschen;
    private bool abstaendeVomVerband;
    private Einrichtungsschritt? verfahrensschritt;
    private bool automodus;
    private OptionenAnsichtViewModel? optionenAnsicht;
    private TerminwunschAnsichtViewModel? terminwunschAnsicht;
    private NachbarterminAnsichtViewModel? nachbarterminAnsicht;
    private LeitstandAnsichtViewModel? leitstandAnsicht;
    private VerlaufAnsichtViewModel? verlaufAnsicht;
    private string titel = UeberViewModel.Programm;
    private string statuszeile = "Bitte eine click-TT-Datei oder Plandatei öffnen.";
    private bool laeuft;

    /// <summary>Ob die Oberfläche den Rechner gerade wach hält (siehe <see cref="IOberflaeche.WachHalten"/>).</summary>
    private bool wachGehalten;

    private bool pausiert;
    private int naechsteAnsicht = 1;
    private string staffelname = string.Empty;
    private string staffelinfo = string.Empty;
    private string rundentext = string.Empty;
    private IReadOnlyList<Zuletztzeile> zuletzt = [];
    private string aktiveAnsicht = string.Empty;
    private int startzoom = 100;
    private EinrichtungViewModel? einrichtung;

    /// <summary>Initialisiert das Hauptfenster mit einer Kosten- und einer Terminplanansicht.</summary>
    /// <param name="oberflaeche">Dienste der Oberfläche.</param>
    /// <param name="fensterErzeugen">Erzeugt Fenster für herausgelöste Ansichten.</param>
    public HauptfensterViewModel(IOberflaeche oberflaeche, Func<IHostWindow> fensterErzeugen)
        : this(oberflaeche, fensterErzeugen, Plansitzung.EigeneBasisVorbereiten(), Plansitzung.OriginalBasis())
    {
    }

    /// <summary>Initialisiert das Hauptfenster mit eigenen Ablageorten (für Tests: nichts unter <c>%LOCALAPPDATA%</c>).</summary>
    /// <param name="oberflaeche">Dienste der Oberfläche.</param>
    /// <param name="fensterErzeugen">Erzeugt Fenster für herausgelöste Ansichten.</param>
    /// <param name="eigeneBasis">Basis der Staffelordner (Optionen, gemerkte Pläne).</param>
    /// <param name="uebernahmeAus">Basis des Originals, aus der beim ersten Öffnen kopiert wird, oder <c>null</c>.</param>
    public HauptfensterViewModel(IOberflaeche oberflaeche, Func<IHostWindow> fensterErzeugen, string eigeneBasis, string? uebernahmeAus)
    {
        ArgumentNullException.ThrowIfNull(oberflaeche);
        ArgumentException.ThrowIfNullOrEmpty(eigeneBasis);
        this.oberflaeche = oberflaeche;
        this.eigeneBasis = eigeneBasis;
        this.uebernahmeAus = uebernahmeAus;
        dienst = new Optimierungsdienst();
        dienst.Verbessert += BeiVerbesserung;
        CsvExportierenCommand = new AsyncRelayCommand(CsvExportierenAsync, () => ExportQuelle() is not null);

        // Zu Beginn nur die Kostenansicht; weitere Ansichten erst, wenn sie links angeklickt werden.
        ansichten.Add(new KostenAnsichtViewModel(this, NaechsteId()));
        fabrik = new DockFabrik(fensterErzeugen, ansichten.ToList());
        fabrik.ActiveDockableChanged += (_, e) =>
        {
            if (Ansichtsart(e.Dockable) is string art)
            {
                AktiveAnsicht = art;
            }

            ExportAktualisieren();
            OnPropertyChanged(nameof(AktiverZoom));
        };
        fabrik.FocusedDockableChanged += (_, _) => OnPropertyChanged(nameof(AktiverZoom));
        fabrik.DockableClosed += (_, e) =>
        {
            ansichten.RemoveAll(a => ReferenceEquals(a, e.Dockable));
            if (ReferenceEquals(e.Dockable, optionenAnsicht))
            {
                optionenAnsicht = null;
            }

            if (ReferenceEquals(e.Dockable, terminwunschAnsicht))
            {
                terminwunschAnsicht = null;
            }

            if (ReferenceEquals(e.Dockable, nachbarterminAnsicht))
            {
                nachbarterminAnsicht = null;
            }

            if (ReferenceEquals(e.Dockable, kompaktAnsicht))
            {
                kompaktAnsicht = null;
            }

            if (ReferenceEquals(e.Dockable, leitstandAnsicht))
            {
                leitstandAnsicht = null;
            }

            if (ReferenceEquals(e.Dockable, verlaufAnsicht))
            {
                verlaufAnsicht = null;
            }
        };
        IRootDock layout = fabrik.CreateLayout();
        fabrik.InitLayout(layout);
        Layout = layout;
        AlleAnsichtenAktualisieren();

        OeffnenCommand = new AsyncRelayCommand(OeffnenAsync, () => !ZeigtEinrichtung);
        NeuCommand = new AsyncRelayCommand(NeueDateiAsync, () => !ZeigtEinrichtung);
        SchliessenCommand = new AsyncRelayCommand(SchliessenAsync, () => IstGeoeffnet);

        // Mehrfach gleichzeitig: Während die Planung der Kompaktspieltage (vom selben Knopf gestartet) noch läuft, muss der
        // Knopf für Pause und Fortsetzen bedienbar bleiben.
        GenerierungCommand = new AsyncRelayCommand(GenerierungUmschaltenAsync, () => IstGeoeffnet && !(KompaktMeldungenBearbeiten && !KompaktRechnet), AsyncRelayCommandOptions.AllowConcurrentExecutions);
        KostenoptimierungCommand = new RelayCommand(() => VerfahrenWaehlen(false), () => IstGeoeffnet);
        AutomodusCommand = new RelayCommand(() => VerfahrenWaehlen(true), () => IstGeoeffnet);
        ZuletztOeffnenCommand = new AsyncRelayCommand<string>(ZuletztOeffnenAsync, _ => !ZeigtEinrichtung);
        ZuletztEntfernenCommand = new RelayCommand<string>(ZuletztEntfernen);
        ZoomGroesserCommand = new RelayCommand(() => ZoombareAnsicht()?.Zoom.Groesser());
        ZoomKleinerCommand = new RelayCommand(() => ZoombareAnsicht()?.Zoom.Kleiner());
        ZoomZuruecksetzenCommand = new RelayCommand(() => ZoombareAnsicht()?.Zoom.Zuruecksetzen());
        StartenCommand = new AsyncRelayCommand(StartenAsync, () => IstGeoeffnet);
        PauseCommand = new RelayCommand(PauseUmschalten, () => Laeuft);
        StoppenCommand = new RelayCommand(Stoppen, () => Laeuft || KompaktRechnet);
        PlanMerkenCommand = new AsyncRelayCommand(PlanMerkenAsync, () => laufenderStand is not null);
        PlanLoeschenCommand = new AsyncRelayCommand(
            () => AktuellerPlanQuelle.Art == PlanQuellenArt.GemerkterPlan ? GemerktenPlanEntfernenAsync(AktuellerPlanQuelle) : Task.CompletedTask,
            () => ZeigtPlanLoeschen);
        DruckenCommand = new AsyncRelayCommand(DruckenAsync, () => ZeigtArbeitsbereich);
        AnleitungCommand = new AsyncRelayCommand(AnleitungAsync);
        UeberCommand = new AsyncRelayCommand(() => oberflaeche.UeberAnzeigenAsync(new UeberViewModel(oberflaeche, UeberViewModel.VersionVon(typeof(HauptfensterViewModel).Assembly), this.eigeneBasis)));
        KostenansichtCommand = new RelayCommand(() => AnsichtZeigen(() => new KostenAnsichtViewModel(this, NaechsteId())), () => HatPlan && ZeigtArbeitsbereich);
        TerminplanansichtCommand = new RelayCommand(() => AnsichtZeigen(() => new TerminplanAnsichtViewModel(this, NaechsteId())), () => HatPlan && ZeigtArbeitsbereich);
        QualitaetsansichtCommand = new RelayCommand(() => AnsichtZeigen(() => new QualitaetAnsichtViewModel(this, NaechsteId())), () => HatPlan && ZeigtArbeitsbereich);
        ErgebnisCommand = new RelayCommand(
            () => (Anzeige.ZeigtVerstoesse ? QualitaetsansichtCommand : KostenansichtCommand).Execute(null),
            () => HatPlan && ZeigtArbeitsbereich);
        Anzeige.ZeigtVerstoesseGeaendert += (_, _) => OnPropertyChanged(nameof(ErgebnisHinweis));
        MeldungsansichtCommand = new RelayCommand(() => AnsichtZeigen(() => new MeldungenAnsichtViewModel(this, NaechsteId())), () => HatPlan && ZeigtArbeitsbereich);
        DiagrammansichtCommand = new RelayCommand(() => AnsichtZeigen(() => new DiagrammAnsichtViewModel(this, NaechsteId())), () => HatPlan && ZeigtArbeitsbereich);
        EinstellungenCommand = new RelayCommand(EinstellungenOeffnen, () => ZeigtArbeitsbereich);
        DatenCommand = new AsyncRelayCommand(DatenBearbeitenAsync, () => ZeigtArbeitsbereich);
        TerminwunschansichtCommand = new RelayCommand(TerminwuenscheOeffnen, () => ZeigtArbeitsbereich);
        NachbarterminansichtCommand = new RelayCommand(NachbartermineOeffnen, () => ZeigtArbeitsbereich);
        LeitstandCommand = new RelayCommand(LeitstandOeffnen, () => ZeigtArbeitsbereich);
        VerlaufCommand = new RelayCommand(VerlaufOeffnen, () => ZeigtArbeitsbereich);
        FuehrungCommand = new RelayCommand(FuehrungUmschalten, () => ZeigtArbeitsbereich);
        PropertyChanged += (_, e) => FuehrungAktualisieren(e.PropertyName);
        Anzeige.PropertyChanged += (_, e) => FuehrungAktualisieren(e.PropertyName);

        Zuletzt = Zeilen(Zuletztlesen());
        istNormal = !ModusLesen(eigeneBasis);
        statusTakt = new Timer(_ => StatusAbfragen(), null, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(500));
    }

    /// <summary>Holt das Andock-Layout.</summary>
    public IRootDock Layout { get; }

    /// <summary>Holt den Fenstertitel.</summary>
    public string Titel
    {
        get => titel;
        private set => SetProperty(ref titel, value);
    }

    /// <summary>Holt den Namen der geöffneten Staffel (Kopf des Hauptfensters).</summary>
    public string Staffelname
    {
        get => staffelname;
        private set => SetProperty(ref staffelname, value);
    }

    /// <summary>Holt die Kurzangaben zur geöffneten Staffel, z. B. „click-TT-Datei · 7 Mannschaften · staffel.xml“.</summary>
    public string Staffelinfo
    {
        get => staffelinfo;
        private set => SetProperty(ref staffelinfo, value);
    }

    /// <summary>Holt die geplante Runde für die Kopfzeile, z. B. „Rückrunde“ oder „gesamte Runde“ (leer ohne Staffel).</summary>
    public string Rundentext
    {
        get => rundentext;
        private set => SetProperty(ref rundentext, value);
    }

    /// <summary>Holt die Kacheln mit dem Stand der Generierung.</summary>
    public Generierungsanzeige Anzeige { get; } = new();

    /// <summary>Holt den Verlauf der laufenden Suche (Leitstand).</summary>
    public Suchverlauf Verlauf { get; } = new();

    /// <summary>Holt die zuletzt geöffneten Staffeln für die Startseite.</summary>
    public IReadOnlyList<Zuletztzeile> Zuletzt
    {
        get => zuletzt;
        private set
        {
            if (SetProperty(ref zuletzt, value))
            {
                OnPropertyChanged(nameof(HatZuletzt));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es zuletzt geöffnete Staffeln gibt.</summary>
    public bool HatZuletzt => Zuletzt.Count > 0;

    /// <summary>
    /// Holt einen Wert, der angibt, ob es einen Plan zum Anzeigen gibt (laufende Generierung, Plan aus click-TT oder
    /// gemerkter Plan). Ohne Plan sind die Planansichten links deaktiviert.
    /// </summary>
    public bool HatPlan =>
        sitzung is Plansitzung s && (laufenderStand is not null || s.Staffel.BestehenderSpielplan.Count > 0 || Planquellen.Any(q => q.Eintrag is not null));

    /// <summary>
    /// Holt die Art der vorn liegenden Ansicht (z. B. „Kosten“), für die Hervorhebung links; leer, solange keine Staffel
    /// geöffnet ist oder die Einrichtung läuft (dann ist links nichts hervorgehoben).
    /// </summary>
    public string AktiveAnsicht
    {
        get => ZeigtArbeitsbereich ? aktiveAnsicht : string.Empty;
        private set => SetProperty(ref aktiveAnsicht, value);
    }

    /// <summary>Holt die Einrichtungsseite nach dem Öffnen einer Staffel oder <c>null</c>, wenn es nichts (mehr) zu klären gibt.</summary>
    public EinrichtungViewModel? Einrichtung
    {
        get => einrichtung;
        private set
        {
            if (SetProperty(ref einrichtung, value))
            {
                // Während der Einrichtung sind Öffnen, Neu, Ansichten, Spielplandaten, Einstellungen und Drucken links gesperrt.
                OnPropertyChanged(nameof(ZeigtEinrichtung));
                OnPropertyChanged(nameof(ZeigtArbeitsbereich));
                OnPropertyChanged(nameof(AktiveAnsicht));
                EinstellungenCommand.NotifyCanExecuteChanged();
                DatenCommand.NotifyCanExecuteChanged();
                DruckenCommand.NotifyCanExecuteChanged();
                OeffnenCommand.NotifyCanExecuteChanged();
                NeuCommand.NotifyCanExecuteChanged();
                ZuletztOeffnenCommand.NotifyCanExecuteChanged();
                beispielOeffnen?.NotifyCanExecuteChanged();
                AnsichtsbefehleAktualisieren();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob die Einrichtungsseite gezeigt wird.</summary>
    public bool ZeigtEinrichtung => Einrichtung is not null;

    /// <summary>Holt einen Wert, der angibt, ob Kacheln und Ansichten gezeigt werden (Staffel offen, Einrichtung fertig).</summary>
    public bool ZeigtArbeitsbereich => IstGeoeffnet && Einrichtung is null;

    /// <summary>Holt die Vergrößerung, mit der Ansichten geöffnet werden (siehe <see cref="StartzoomFestlegen"/>).</summary>
    public int Startzoom => startzoom;

    /// <summary>
    /// Holt, was der Hauptknopf tut (sein Tooltip): „Start“, während der Generierung „Pausieren“, in der Pause
    /// „Fortsetzen“. Der Knopf rechts daneben schließt vor dem Start die Staffel und stoppt während der Generierung.
    /// </summary>
    public string GenerierungText => (Laeuft, Pausiert) switch
    {
        (false, _) when KompaktRechnet && KompaktPausiert => "Fortsetzen (gezeigt werden die bisher besten Pläne)",
        (false, _) when KompaktRechnet => "Anhalten und die bisher besten Pläne zeigen",
        (false, _) when KompaktAktiv => "Kompaktspieltage planen: Varianten berechnen (etwa 10 Sekunden)",
        (false, _) => "Start",
        (true, true) => "Fortsetzen",
        _ => "Pausieren",
    };

    /// <summary>Holt einen Wert, der angibt, ob der Hauptknopf das Play-Symbol zeigt (vor dem Start).</summary>
    public bool ZeigtStart => !Laeuft && !KompaktRechnet;

    /// <summary>Holt einen Wert, der angibt, ob der Hauptknopf das Symbol „Fortsetzen“ (Strich und Play) zeigt (in der Pause).</summary>
    public bool ZeigtFortsetzen => (Laeuft && Pausiert) || (KompaktRechnet && KompaktPausiert);

    /// <summary>Holt einen Wert, der angibt, ob der Hauptknopf das Pause-Symbol zeigt (Generierung läuft).</summary>
    public bool ZeigtPause => (Laeuft && !Pausiert) || (KompaktRechnet && !KompaktPausiert);

    /// <summary>Holt einen Wert, der angibt, ob rechts daneben „Stopp“ steht (Generierung läuft oder ruht; sonst „Schließen“).</summary>
    public bool ZeigtStopp => Laeuft || KompaktRechnet;

    /// <summary>Holt einen Wert, der angibt, ob statt „Plan merken“ der Knopf „Plan löschen“ steht: wenn der angezeigte Plan gemerkt ist.</summary>
    public bool ZeigtPlanLoeschen => IstGeoeffnet && !Laeuft && AktuellerPlanQuelle.Art == PlanQuellenArt.GemerkterPlan;

    /// <summary>Holt die Statuszeile (Pläne, Pläne/s, Kosten, Verbesserungen).</summary>
    public string Statuszeile
    {
        get => statuszeile;
        private set => SetProperty(ref statuszeile, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob eine Staffel geöffnet ist.</summary>
    public bool IstGeoeffnet => sitzung is not null;

    /// <summary>Holt einen Wert, der angibt, ob eine Generierung läuft.</summary>
    public bool Laeuft
    {
        get => laeuft;
        private set
        {
            if (SetProperty(ref laeuft, value))
            {
                PauseCommand.NotifyCanExecuteChanged();
                StoppenCommand.NotifyCanExecuteChanged();
                GenerierungGeaendert();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob die Generierung angehalten ist.</summary>
    public bool Pausiert
    {
        get => pausiert;
        private set
        {
            if (SetProperty(ref pausiert, value))
            {
                GenerierungGeaendert();
            }
        }
    }

    /// <summary>Holt die auswählbaren Planquellen aller Ansichten.</summary>
    public IReadOnlyList<PlanQuelle> Planquellen
    {
        get => planquellen;
        private set => SetProperty(ref planquellen, value);
    }

    /// <summary>Holt den Befehl „Öffnen…“.</summary>
    public IAsyncRelayCommand OeffnenCommand { get; }

    /// <summary>Holt den Befehl „Neue Datei zur komplett manuellen Eingabe erstellen…“ (Original <c>MenuNewClick</c>).</summary>
    public IAsyncRelayCommand NeuCommand { get; }

    /// <summary>Holt den Befehl „Schließen“: Staffel schließen und zur Startseite zurückkehren.</summary>
    public IAsyncRelayCommand SchliessenCommand { get; }

    /// <summary>Holt den Befehl des Hauptknopfs: startet die Generierung, hält sie an oder setzt sie fort.</summary>
    public IAsyncRelayCommand GenerierungCommand { get; }

    /// <summary>Holt den Befehl, der eine zuletzt geöffnete Staffel öffnet (Parameter: Pfad).</summary>
    public IAsyncRelayCommand<string> ZuletztOeffnenCommand { get; }

    /// <summary>Holt den Befehl, eine Staffel aus der Liste „Zuletzt geöffnet“ zu entfernen (die Datei bleibt erhalten).</summary>
    public IRelayCommand<string> ZuletztEntfernenCommand { get; }

    /// <summary>Holt den Befehl, der die aktive Ansicht vergrößert (Strg + Plus wie im Browser).</summary>
    public IRelayCommand ZoomGroesserCommand { get; }

    /// <summary>Holt den Befehl, der die aktive Ansicht verkleinert (Strg + Minus wie im Browser).</summary>
    public IRelayCommand ZoomKleinerCommand { get; }

    /// <summary>Holt den Befehl, der die aktive Ansicht auf 100 % zurücksetzt (Strg + 0 wie im Browser).</summary>
    public IRelayCommand ZoomZuruecksetzenCommand { get; }

    /// <summary>
    /// Holt die Vergrößerung der aktiven Ansicht für die Leiste unten (in beiden Modi dieselbe Stelle), z. B. „Vergrößerung der
    /// Ansicht: 90 %“. Ohne vergrößerbare Ansicht steht dort eine feste 100-%-Angabe, die keine Wirkung hat.
    /// </summary>
    public string ZoomStand => ZoombareAnsicht() is IZoombar ansicht
        ? "Vergrößerung der Ansicht: " + ansicht.Zoom.Text
        : "Diese Ansicht lässt sich nicht vergrößern";

    /// <summary>Holt die Vergrößerung, die die Leiste unten gerade zeigt und ändert: die der aktiven Ansicht bzw. des normalen Modus.</summary>
    public Zoom AktiverZoom => ZoombareAnsicht()?.Zoom ?? new Zoom();

    /// <summary>
    /// Holt oder setzt den Plan, den alle Ansichten zeigen, wenn gerade keine Generierung läuft (Auswahl in der Kopfleiste).
    /// Die Auswahl gilt bis zum nächsten Start oder bis die Staffel neu geöffnet wird.
    /// </summary>
    public PlanQuelle PlanAuswahl
    {
        get => AktuellerPlanQuelle;
        set
        {
            if (value == gewaehlterPlan || !Planquellen.Contains(value))
            {
                return;
            }

            gewaehlterPlan = value;
            PlanAnzeigeAktualisieren();
            OnPropertyChanged(nameof(PlanAuswahl));
            OnPropertyChanged(nameof(ZeigtPlanLoeschen));
        }
    }

    /// <summary>Holt den Befehl „Generierung starten“ (mit leerem Plan wie im Original).</summary>
    public IAsyncRelayCommand StartenCommand { get; }

    /// <summary>Holt den Befehl „Pause/Weiter“.</summary>
    public IRelayCommand PauseCommand { get; }

    /// <summary>Holt den Befehl „Generierung beenden“.</summary>
    public IRelayCommand StoppenCommand { get; }

    /// <summary>Holt den Befehl „Plan merken…“ (bester Plan der Generierung).</summary>
    public IAsyncRelayCommand PlanMerkenCommand { get; }

    /// <summary>Holt den Befehl „Plan löschen“: den angezeigten gemerkten Plan nach Rückfrage löschen.</summary>
    public IAsyncRelayCommand PlanLoeschenCommand { get; }

    /// <summary>Holt den Befehl „Drucken…“ (Original: Druckauswahl und Ausdruck; hier als PDF-Datei).</summary>
    public IAsyncRelayCommand DruckenCommand { get; }

    /// <summary>Holt den Befehl „Anleitung“: öffnet die mitgelieferte PDF-Anleitung (wie im Original).</summary>
    public IAsyncRelayCommand AnleitungCommand { get; }

    /// <summary>Holt den Befehl „Über…“ (Programm, Urheber, Lizenz).</summary>
    public IAsyncRelayCommand UeberCommand { get; }

    /// <summary>Holt den Befehl „Neue Kostenansicht“.</summary>
    public IRelayCommand KostenansichtCommand { get; }

    /// <summary>Holt den Befehl „Neue Terminplanansicht“.</summary>
    public IRelayCommand TerminplanansichtCommand { get; }

    /// <summary>Holt den Befehl „Neue Diagrammansicht“.</summary>
    public IRelayCommand DiagrammansichtCommand { get; }

    /// <summary>Holt den Befehl „Neue Qualitätsansicht“.</summary>
    public IRelayCommand QualitaetsansichtCommand { get; }

    /// <summary>Holt den Befehl der Ergebniskachel: Kostenansicht, im Automodus die Qualitätsansicht.</summary>
    public IRelayCommand ErgebnisCommand { get; }

    /// <summary>Holt den Hinweis der Ergebniskachel.</summary>
    public string ErgebnisHinweis => Anzeige.ZeigtVerstoesse
        ? "Qualitätsansicht öffnen: welche Kriterien verletzt sind"
        : "Kostenansicht öffnen: Kosten je Mannschaft und Kostenart";

    /// <summary>Holt den Befehl „Neue Meldungsansicht“ (Meldungen je Mannschaft, im Original unter der Kostentabelle).</summary>
    public IRelayCommand MeldungsansichtCommand { get; }

    /// <summary>Holt den Befehl „Terminwünsche“ (Wünsche und Auswertung je Mannschaft, als andockbares Dokument).</summary>
    public IRelayCommand TerminwunschansichtCommand { get; }

    /// <summary>Holt den Befehl „Nachbarmannschaften“ (gemeldete Spiele der Nachbarmannschaften, als andockbares Dokument).</summary>
    public IRelayCommand NachbarterminansichtCommand { get; }

    /// <summary>Holt den Befehl „Leitstand“ (Rechenkerne und Inseln der laufenden Generierung, als andockbares Dokument).</summary>
    public IRelayCommand LeitstandCommand { get; }

    /// <summary>Holt den Befehl „Verlauf“ (Verlauf der Suche seit dem Start, als andockbares Dokument).</summary>
    public IRelayCommand VerlaufCommand { get; }

    /// <summary>Holt den Befehl „Einstellungen“ (Optionen der Staffel, als andockbares Dokument).</summary>
    public IRelayCommand EinstellungenCommand { get; }

    /// <summary>Holt den Befehl „Spielplandaten…“ (Original Schaltfläche „Daten“).</summary>
    public IAsyncRelayCommand DatenCommand { get; }

    /// <summary>
    /// Holt den Befehl „Für click-TT exportieren“: den aktuell angezeigten Plan (Plan der aktiven Ansicht, sonst den
    /// Stand der Generierung bzw. den angezeigten Plan) als CSV speichern; deaktiviert, wenn es keinen gibt.
    /// </summary>
    public IAsyncRelayCommand CsvExportierenCommand { get; }

    /// <summary>Holt den Hinweis zum click-TT-Export: welcher Plan exportiert würde.</summary>
    public string CsvHinweis
    {
        get => csvHinweis;
        private set => SetProperty(ref csvHinweis, value);
    }

    /// <summary>
    /// Holt den Plan, den alle Ansichten und Kacheln zeigen: der Stand der laufenden Generierung, sonst der zuletzt
    /// gespeicherte (gesichert oder gemerkt), sonst der Plan aus click-TT. Gestartet wird immer mit einem leeren Plan.
    /// </summary>
    public PlanQuelle AktuellerPlanQuelle => AktuellerPlan(Planquellen);

    /// <summary>
    /// Holt einen Wert, der angibt, ob mit Automodus generiert wird bzw. beim nächsten Start werden soll: Die Suche lenkt sich
    /// selbst über die Gewichte, erst Verstöße der Stufen A und B herausdrängen, dann C glätten (MIGRATIONSPLAN
    /// Abschnitt 11). Sonst Kostenoptimierung wie im Original.
    /// </summary>
    public bool Automodus
    {
        get => automodus;
        private set
        {
            if (SetProperty(ref automodus, value))
            {
                VerfahrenGeaendert();
                foreach (QualitaetAnsichtViewModel qualitaet in ansichten.OfType<QualitaetAnsichtViewModel>())
                {
                    qualitaet.VerfahrenGeaendert();
                }
            }
        }
    }

    /// <summary>Holt den Hinweis zur Wahl des Verfahrens: was das gewählte tut und wie gewechselt wird.</summary>
    public string VerfahrenErklaerung => (Automodus, Laeuft) switch
    {
        (true, false) => "Lenkt sich selbst: erst Verstöße der Stufen A und B herausdrängen, dann die übrigen Kriterien glätten. HiGHS rechnet nebenher den für A und B bestmöglichen Plan und sagt, wann bei A und B nichts mehr zu holen ist.",
        (false, false) => "Wie im Original: senkt die Gesamtkosten mit Ihren Gewichtungen.",
        _ => "Wechsel jederzeit möglich – die Suche macht mit dem bisher besten Plan weiter.",
    };

    /// <summary>Holt den Hinweis zum Startknopf: welches Verfahren läuft bzw. startet.</summary>
    public string VerfahrenHinweis => Automodus
        ? "Automodus: Die Suche lenkt sich selbst über die Gewichte. Mit „Verfahren“ links daneben lässt sich zur Kostenoptimierung wechseln, auch während der Generierung. Während der Generierung hält der Knopf sie an; „Stopp“ rechts daneben beendet sie."
        : "Kostenoptimierung wie im Original. Mit „Verfahren“ links daneben lässt sich zum Automodus wechseln, auch während der Generierung. Während der Generierung hält der Knopf sie an; „Stopp“ rechts daneben beendet sie.";

    /// <summary>
    /// Holt oder setzt, ob unter „Verfahren“ die Kostenoptimierung gewählt ist (Umschalter im Kopf). Setzen wählt das
    /// Verfahren bzw. wechselt während der Generierung; ein Klick auf das schon gewählte lässt es gewählt.
    /// </summary>
    public bool KostenoptimierungGewaehlt
    {
        get => !Automodus;
        set => VerfahrenUmschalten(value, auto: false);
    }

    /// <summary>Holt oder setzt, ob unter „Verfahren“ der Automodus gewählt ist (siehe <see cref="KostenoptimierungGewaehlt"/>).</summary>
    public bool AutomodusGewaehlt
    {
        get => Automodus;
        set => VerfahrenUmschalten(value, auto: true);
    }

    /// <summary>Holt den Befehl „Kostenoptimierung“ der Verfahrenswahl: wählen bzw. während der Generierung dorthin wechseln.</summary>
    public IRelayCommand KostenoptimierungCommand { get; }

    /// <summary>Holt den Befehl „Automodus“ der Verfahrenswahl: wählen bzw. während der Generierung dorthin wechseln.</summary>
    public IRelayCommand AutomodusCommand { get; }

    /// <summary>Holt die Einteilung der Kriterien in die Stufen A, B und C der geöffneten Staffel (sonst den Standard).</summary>
    internal Stufeneinteilung Einteilung => sitzung is { } s ? Stufeneinteilung.FuerStaffel(s.Staffel) : Stufeneinteilung.Standard;

    /// <summary>Holt die Grenzen des Staffelleiters je Kriterium (leer: keine).</summary>
    internal IReadOnlyDictionary<Kostenkriterium, int> Grenzen => Kriteriengrenzen.Lesen(sitzung?.Staffel.Kriteriengrenzen);

    /// <summary>Holt die Optionen der geöffneten Staffel (<c>null</c>, solange keine geöffnet ist).</summary>
    internal Berechnungsoptionen? Optionen => sitzung?.Optionen;

    /// <summary>Holt die geöffnete Staffel (<c>null</c>, solange keine geöffnet ist).</summary>
    internal Staffel? Staffel => sitzung?.Staffel;

    /// <summary>Holt die Dienste der Oberfläche (für Rückfragen aus Ansichten).</summary>
    internal IOberflaeche Oberflaeche => oberflaeche;

    /// <inheritdoc/>
    public void Dispose()
    {
        statusTakt.Dispose();
        andererPlanAbbruch?.Cancel();
        andererPlanAbbruch?.Dispose();
        dienst.Verbessert -= BeiVerbesserung;
        dienst.Dispose();
        normal?.Dispose();
    }

    /// <summary>Vor dem Beenden des Programms: Ein noch nicht gesicherter Plan wird gesichert (oder es wird gefragt).</summary>
    /// <returns><c>false</c>, wenn der Anwender abbricht und das Programm offen bleiben soll.</returns>
    public async Task<bool> BeendenErlaubtAsync()
    {
        // Läuft die Planung des normalen Modus, wird ihr bester Plan übernommen (er bleibt so erhalten).
        if (normal is { Laeuft: true } n)
        {
            await n.FertigAsync();
        }

        return await PlanSichernAsync("Das Programm wird beendet.");
    }

    /// <summary>
    /// Sichert nach einem unerwarteten Fehler den aktuellen Plan als gemerkten Plan <see cref="NotfallsicherungName"/>, ohne
    /// zu fragen und ohne den gesicherten Plan anzutasten. Darf von jedem Thread aus aufgerufen werden; die Planauswahl wird
    /// auf der Oberfläche nachgezogen.
    /// </summary>
    /// <returns>Der Name des gemerkten Plans oder <c>null</c>, wenn es keinen Plan gab oder er sich nicht schreiben ließ.</returns>
    public string? NotfallSichern()
    {
        if (Volatile.Read(ref sitzung) is not Plansitzung s || laufenderStand is not Planstand aktuell)
        {
            return null;
        }

        try
        {
            string name = s.PlanMerken(NotfallsicherungName, aktuell.Spiele).Name;
            oberflaeche.AufOberflaeche(QuellenNeuAufbauen);
            return name;
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Legt die Vergrößerung fest, mit der die Ansichten starten (von der Oberfläche einmal nach der Größe des
    /// Bildschirms ermittelt, siehe <see cref="Zoom.Vorschlag"/>); gilt für die offenen und alle neuen Ansichten.
    /// </summary>
    /// <param name="prozent">Die Vergrößerung in Prozent.</param>
    public void StartzoomFestlegen(int prozent)
    {
        startzoom = Math.Clamp(prozent, Zoom.Minimum, Zoom.Maximum);
        OnPropertyChanged(nameof(Startzoom));
        foreach (IZoombar ansicht in ansichten.Cast<IZoombar>().Concat(new IZoombar?[] { terminwunschAnsicht, nachbarterminAnsicht }.OfType<IZoombar>()))
        {
            ansicht.Zoom.Prozent = startzoom;
        }

        OnPropertyChanged(nameof(AktiverZoom));
    }

    /// <summary>Liefert den Plan einer Quelle (bewertet), sofern vorhanden.</summary>
    /// <param name="quelle">Die Quelle.</param>
    /// <returns>Der Plan oder <c>null</c>.</returns>
    internal Planstand? PlanFuer(PlanQuelle quelle)
    {
        Plansitzung? s = sitzung;
        if (s is null)
        {
            return null;
        }

        switch (quelle.Art)
        {
            case PlanQuellenArt.LaufendeGenerierung:
                return laufenderStand;
            case PlanQuellenArt.ClickTtPlan:
                clickTtStand ??= new Planstand(s.Staffel.BestehenderSpielplan, s.Bewerten(s.Staffel.BestehenderSpielplan));
                return clickTtStand;
            default:
                return GemerktenStandLaden(s, quelle.Eintrag!);
        }
    }

    /// <summary>
    /// Setzt die Grenze des Staffelleiters für ein Kriterium (Qualitätsansicht, Automodus; Peter, 09.11.2026): höchstens so viele
    /// Verstöße, wenn möglich. Gespeichert mit der Staffel; der laufende Automodus übernimmt sie sofort – jeder Verstoß darüber
    /// zählt wie ein harter Fehler.
    /// </summary>
    /// <param name="kriterium">Das Kriterium.</param>
    /// <param name="wert">Die Grenze, oder <c>null</c> zum Löschen.</param>
    /// <returns>Erledigt nach dem Speichern.</returns>
    internal async Task GrenzeSetzenAsync(Kostenkriterium kriterium, int? wert)
    {
        if (sitzung is not Plansitzung s)
        {
            return;
        }

        IReadOnlyDictionary<Kostenkriterium, int> bisher = Grenzen;
        IReadOnlyDictionary<Kostenkriterium, int> neu = Kriteriengrenzen.Mit(bisher, kriterium, wert);
        string text = Kriteriengrenzen.Text(neu);
        if (text == Kriteriengrenzen.Text(bisher))
        {
            return;
        }

        Staffel bisherige = s.Staffel;
        Volatile.Write(ref grenzeVon, bisherige);
        try
        {
            await Task.Run(() => s.KriteriengrenzenSpeichern(text), CancellationToken.None);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            Volatile.Write(ref grenzeVon, null);
            await oberflaeche.MeldenAsync("Qualität", "Die Grenze konnte nicht gespeichert werden:" + Environment.NewLine + fehler.Message);
            return;
        }

        // Die Grenzen ändern das Modell von HiGHS nicht: Die Schranke gilt für die neue Staffel weiter (sie beginnt nicht von vorn).
        // Erst die Zuordnung, dann die Staffel davor vergessen – dazwischen gilt sie über grenzeVon.
        gleicheSchranke = (s.Staffel, SchrankenStaffel(bisherige));
        Volatile.Write(ref grenzeVon, null);
        dienst.GrenzenSetzen(neu);
        AlleAnsichtenAktualisieren();
    }

    /// <summary>
    /// Wählt die Wechselregel (Peter, 14.12.2026) und speichert sie mit der Einteilung; der Heim/Auswärts-Wechsel bleibt, wo er steht.
    /// </summary>
    /// <param name="regel">Die Regel, <see cref="Wechselregel.Automatisch"/> = nach der Klasse.</param>
    /// <returns>Erledigt nach dem Speichern.</returns>
    internal Task WechselregelSetzenAsync(Wechselregel regel) => sitzung is null
        ? Task.CompletedTask
        : EinteilungAendernAsync(e => (e with { Wechsel = regel }).Vervollstaendigt());

    /// <summary>
    /// Ändert die Einteilung der Kriterien (Qualitätsansicht) und speichert sie mit den Spielplandaten; eine laufende
    /// Generierung übernimmt sie wie jede Datenänderung – der Automodus lenkt danach nach den neuen Stufen.
    /// </summary>
    /// <param name="aendern">Die Änderung an der bisherigen Einteilung.</param>
    /// <returns>Erledigt nach dem Speichern.</returns>
    internal async Task EinteilungAendernAsync(Func<Stufeneinteilung, Stufeneinteilung> aendern)
    {
        if (sitzung is not Plansitzung s)
        {
            return;
        }

        Stufeneinteilung bisher = Einteilung;
        Stufeneinteilung neu = aendern(bisher);
        if (neu.Text() == bisher.Text())
        {
            return;
        }

        try
        {
            // Im Hintergrund: Bei click-TT-Dateien wird dabei die Datei neu gelesen (sonst hängt die Oberfläche kurz).
            string text = neu.Text();
            await Task.Run(() => s.KriterienstufenSpeichern(text), CancellationToken.None);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            await oberflaeche.MeldenAsync("Qualität", "Die Einteilung konnte nicht gespeichert werden:" + Environment.NewLine + fehler.Message);
            return;
        }

        // Die Kosten ändern sich nicht: Der laufende Automodus übernimmt die Einteilung ohne Neustart und macht beim
        // wichtigsten geänderten Kriterium weiter. Eine andere Wechselregel zählt anders – dann rechnet er mit den neuen Daten
        // weiter (der beste Plan bleibt Ausgangspunkt).
        if (neu.Wechsel != bisher.Wechsel)
        {
            dienst.DatenAendern(s.Staffel, s.Optionen);
        }
        else
        {
            dienst.EinteilungAendern(neu);
        }

        HighsEinspielen();
        AlleAnsichtenAktualisieren();
        if (laufenderStand is Planstand stand)
        {
            Anzeige.Uebernehmen(stand.Bewertung, Einteilung);
        }
    }

    /// <summary>
    /// Ändert eine Gewichtung nach Rückfrage wie das Original nach einem Klick in der Kostenansicht: Optionen speichern,
    /// laufende Generierung mit den neuen Gewichten fortsetzen, alle Ansichten neu bewerten.
    /// </summary>
    /// <param name="ziel">Die Gewichtung.</param>
    /// <param name="angezeigt">Plan der Ansicht, aus der geklickt wurde (für die Meldungen im Dialog).</param>
    /// <returns>Erledigt nach Dialog und Übernahme.</returns>
    internal async Task GewichtungAendernAsync(Gewichtungsziel ziel, Planstand? angezeigt)
    {
        if (sitzung is not Plansitzung s)
        {
            return;
        }

        Gewichtung aktuell = ziel.Lesen(s.Optionen);
        string dialogtitel = ziel switch
        {
            MannschaftsKostenartGewichtungsziel d => $"Gewichtung der Mannschaft {d.Name} ändern",
            MannschaftsGewichtungsziel => "Gewichtung der Mannschaft ändern",
            _ => "Gewichtung ändern",
        };
        IReadOnlyList<string> meldungen = ziel is MannschaftsKostenartGewichtungsziel detail ? DetailMeldungen(s, detail, angezeigt) : [];
        if (await oberflaeche.GewichtungWaehlenAsync(dialogtitel, ziel.Beschriftung, aktuell, meldungen) is not Gewichtung neu || neu == aktuell)
        {
            return;
        }

        if (OptionenAnwenden(ziel.Setzen(s.Optionen, neu)))
        {
            optionenAnsicht?.Laden();
        }
    }

    /// <summary>
    /// Setzt eine Gewichtung direkt (Details der Kostenansicht, ohne Dialog) und übernimmt sie wie nach dem
    /// Gewichtungsdialog: speichern, laufende Generierung mit den neuen Gewichten fortsetzen, alle Ansichten neu bewerten.
    /// </summary>
    /// <param name="ziel">Die Gewichtung.</param>
    /// <param name="wert">Die neue Stufe.</param>
    internal void GewichtungSetzen(Gewichtungsziel ziel, Gewichtung wert)
    {
        if (sitzung is not Plansitzung s || ziel.Lesen(s.Optionen) == wert)
        {
            return;
        }

        if (OptionenAnwenden(ziel.Setzen(s.Optionen, wert)))
        {
            optionenAnsicht?.Laden();
        }
    }

    /// <summary>Meldungen einer Mannschaft zu einer Kostenart im angezeigten Plan (Details der Kostenansicht).</summary>
    /// <param name="mannschaft">Name der Mannschaft.</param>
    /// <param name="art">Die Kostenart.</param>
    /// <param name="angezeigt">Der angezeigte Plan.</param>
    /// <returns>Die Meldungen; leer, wenn es keine gibt.</returns>
    internal IReadOnlyList<string> Zellmeldungen(string mannschaft, MannschaftsKostenart art, Planstand? angezeigt) =>
        sitzung is Plansitzung s && angezeigt is not null ? s.Meldungen(angezeigt.Spiele, mannschaft, art) : [];

    /// <summary>
    /// Einzelheiten eines Kriteriums im angezeigten Plan (Qualitätsansicht): je betroffener Mannschaft ihre Verstöße, die
    /// meisten zuerst; bei den harten Fehlern die Fehler des ganzen Plans. Leer, wenn es keine gibt oder das Kriterium
    /// keine Einzelangaben hat (Spieltage, vereinsinterne Spiele).
    /// </summary>
    /// <param name="harteFehler"><c>true</c> für die harten Fehler (A1), sonst gilt <paramref name="kriterium"/>.</param>
    /// <param name="kriterium">Das Kriterium.</param>
    /// <param name="angezeigt">Der angezeigte Plan.</param>
    /// <returns>Die Einzelheiten.</returns>
    internal IReadOnlyList<Meldungsgruppe> Kriteriumsdetails(bool harteFehler, Kostenkriterium? kriterium, Planstand? angezeigt)
    {
        if (sitzung is not Plansitzung s || angezeigt is null)
        {
            return [];
        }

        if (harteFehler)
        {
            IReadOnlyList<string> fehler = s.HarteFehler(angezeigt.Spiele);
            if (fehler.Count == 0)
            {
                return [];
            }

            return [new Meldungsgruppe("Ganzer Plan", string.Create(Deutsch, $"{fehler.Count} Fehler"), fehler)];
        }

        if (kriterium == Kostenkriterium.VereinsinterneSpieleAmAnfang)
        {
            return s.VereinsinterneMeldungen(angezeigt.Spiele)
                .OrderByDescending(m => m.Meldungen.Count)
                .Select(m => new Meldungsgruppe(m.Mannschaft, Anzahltext(m.Meldungen.Count, m.Meldungen.Count), m.Meldungen))
                .ToList();
        }

        if (kriterium is Kostenkriterium.Spielverteilung && s.Zusatzverstoesse(angezeigt.Spiele) is { } verteilung)
        {
            return angezeigt.Bewertung.Mannschaften
                .Select((m, t) => (m.Name, Tage: t < verteilung.Spielverteilung.Count ? verteilung.Spielverteilung[t] : 0, Texte: t < verteilung.Verteilungsmeldungen.Count ? verteilung.Verteilungsmeldungen[t] : []))
                .Where(x => x.Texte.Count > 0)
                .OrderByDescending(x => x.Tage)
                .Select(x => new Meldungsgruppe(x.Name, Anzahltext(x.Tage, x.Tage), x.Texte))
                .ToList();
        }

        if (kriterium is Kostenkriterium.Spieltaglaenge or Kostenkriterium.Spieltagueberlappung or Kostenkriterium.LetzterSpieltagLaenge or Kostenkriterium.LetzterSpieltagUeberlappung
            && s.Zusatzverstoesse(angezeigt.Spiele) is { } spieltage)
        {
            bool laenge = kriterium is Kostenkriterium.Spieltaglaenge or Kostenkriterium.LetzterSpieltagLaenge;
            bool letzter = kriterium is Kostenkriterium.LetzterSpieltagLaenge or Kostenkriterium.LetzterSpieltagUeberlappung;
            List<string> spieltagtexte = (letzter ? spieltage.LetzterMeldungen : spieltage.Spieltagmeldungen)
                .Where(m => laenge ? m.Contains(" dauert ", StringComparison.Ordinal) : m.Contains(" beginnt ", StringComparison.Ordinal))
                .ToList();
            return spieltagtexte.Count == 0 ? [] : [new Meldungsgruppe("Ganzer Plan", Anzahltext(spieltagtexte.Count, spieltagtexte.Count), spieltagtexte)];
        }

        // Heimkoppel getrennt nach „unbedingt“ und „wenn möglich“ (Peter, 12.11.2026): je Mannschaft die Meldung der Art.
        if (kriterium is Kostenkriterium.Heimkoppel or Kostenkriterium.HeimkoppelWennMoeglich && angezeigt.Bewertung.Zusatz?.Koppeln is { } koppeln)
        {
            bool hart = kriterium == Kostenkriterium.Heimkoppel;
            Dictionary<string, IReadOnlyList<string>> koppeltexte = s.MeldungenJeMannschaft(angezeigt.Spiele, MannschaftsKostenart.Heimkoppel)
                .GroupBy(m => m.Mannschaft, StringComparer.Ordinal)
                .ToDictionary(
                    g => g.Key,
                    g => (IReadOnlyList<string>)[.. g.First().Meldungen.Where(t => t.StartsWith(hart ? "Unbedingte" : "\"Wenn möglich\"", StringComparison.Ordinal))],
                    StringComparer.Ordinal);
            return angezeigt.Bewertung.Mannschaften
                .Select((m, t) => (m.Name, Stand: t < koppeln.Count ? koppeln[t] : Koppelstand.Keiner, Texte: koppeltexte.GetValueOrDefault(m.Name) ?? []))
                .Select(x => (x.Name, Anzahl: hart ? x.Stand.Hart : x.Stand.Weich, x.Texte))
                .Where(x => x.Anzahl > 0)
                .OrderByDescending(x => x.Anzahl)
                .Select(x => new Meldungsgruppe(x.Name, Anzahltext(x.Anzahl, x.Texte.Count), x.Texte))
                .ToList();
        }

        // Sperrtermine je nachdem, ob die Mannschaft viele hat (Peter, 15.12.2026).
        bool vieleGewaehlt = kriterium == Kostenkriterium.SperrtermineViele;
        if (vieleGewaehlt)
        {
            kriterium = Kostenkriterium.Sperrtermine;
        }

        if (kriterium is not Kostenkriterium k || k > Kostenkriterium.VereinsinterneSpieleAmAnfang)
        {
            return [];
        }

        IReadOnlyList<bool>? viele = angezeigt.Bewertung.Zusatz?.VieleSperrtermine;
        bool Passt(int t) => k != Kostenkriterium.Sperrtermine || (viele is not null && t < viele.Count && viele[t]) == vieleGewaehlt;
        var art = (MannschaftsKostenart)(int)k;
        Dictionary<string, IReadOnlyList<string>> texte = s.MeldungenJeMannschaft(angezeigt.Spiele, art)
            .GroupBy(m => m.Mannschaft, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Meldungen, StringComparer.Ordinal);
        return angezeigt.Bewertung.Mannschaften
            .Where((_, t) => Passt(t))
            .Select(m => (m.Name, Zelle: m.JeKostenart[(int)art], Texte: texte.GetValueOrDefault(m.Name) ?? []))
            .Where(x => x.Zelle.Anzahl > 0 || x.Texte.Count > 0 || (x.Zelle.Anzahl < 0 && x.Zelle.Kosten > 0))
            .OrderByDescending(x => Math.Max(x.Zelle.Anzahl, x.Texte.Count))
            .ThenByDescending(x => x.Zelle.Kosten)
            .Select(x => new Meldungsgruppe(x.Name, Anzahltext(x.Zelle.Anzahl, x.Texte.Count), x.Texte))
            .ToList();
    }

    /// <summary>
    /// Übernimmt geänderte Optionen wie das Original (<c>DoOnAfterPlanChanged</c>): speichern, laufende Generierung vom
    /// besten Plan aus mit den neuen Optionen fortsetzen, alle Ansichten neu bewerten.
    /// </summary>
    /// <param name="neu">Die neuen Optionen.</param>
    /// <returns><c>true</c>, wenn sie übernommen wurden; bei einem Speicherfehler erscheint eine Meldung.</returns>
    internal bool OptionenAnwenden(Berechnungsoptionen neu)
    {
        if (sitzung is not Plansitzung s)
        {
            return false;
        }

        try
        {
            s.OptionenSpeichern(neu);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            _ = oberflaeche.MeldenAsync("Einstellungen", "Die Optionen konnten nicht gespeichert werden:" + Environment.NewLine + fehler.Message);
            return false;
        }

        NachAenderung(s);
        return true;
    }

    /// <summary>Terminwünsche der geöffneten Staffel.</summary>
    /// <returns>Die Übersicht oder <c>null</c>, solange keine Staffel geöffnet ist.</returns>
    internal Terminwunschuebersicht? Terminwuensche() => sitzung?.Terminwuensche();

    /// <summary>Spiele der Nachbarmannschaften der geöffneten Staffel.</summary>
    /// <returns>Je Mannschaft die Nachbartermine; leer, solange keine Staffel geöffnet ist.</returns>
    internal IReadOnlyList<MannschaftsNachbartermine> Nachbartermine() => sitzung?.Nachbartermine() ?? [];

    /// <summary>Terminplan eines Plans mit den Hinweisen und Nachbarterminen des Originals.</summary>
    /// <param name="stand">Der Plan.</param>
    /// <returns>Die Spiele; leer, solange keine Staffel geöffnet ist.</returns>
    internal IReadOnlyList<Terminplanzeile> Terminplan(Planstand stand) => sitzung?.Terminplan(stand.Spiele) ?? [];

    /// <summary>
    /// Baut den Ausdruck zur Druckauswahl: Terminwünsche und Nachbartermine der Staffel, Kosten, Spielplan und
    /// Mannschaftspläne aus dem gewählten Plan.
    /// </summary>
    /// <param name="auswahl">Die Druckauswahl.</param>
    /// <returns>Der Ausdruck.</returns>
    internal Druckdokument DruckdokumentErstellen(DruckauswahlViewModel auswahl)
    {
        ArgumentNullException.ThrowIfNull(auswahl);
        Plansitzung s = sitzung ?? throw new InvalidOperationException("Keine Staffel geöffnet.");
        var abschnitte = new List<Abschnitt>();
        if (auswahl.Terminwuensche)
        {
            abschnitte.Add(Druckbericht.Terminwuensche(s.Terminwuensche()));
        }

        if (auswahl.Nachbartermine)
        {
            abschnitte.Add(Druckbericht.Termine("Termine der Nachbarmannschaften", Terminzeilen.Nachbartermine(s.Nachbartermine())));
        }

        string plan = string.Empty;
        if (auswahl.Quelle is PlanQuelle quelle && PlanFuer(quelle) is Planstand stand)
        {
            if (auswahl.Kompaktspieltage)
            {
                abschnitte.AddRange(KompaktDruckabschnitte(s, stand));
            }

            abschnitte.AddRange(PlanAbschnitte(s, stand, auswahl));
            plan = auswahl.IstKompakt ? auswahl.Planname : quelle.Name;
        }

        return new Druckdokument(s.Staffel.Name, plan, DateTime.Now, abschnitte);
    }

    /// <summary>Daten der Diagramme eines Plans.</summary>
    /// <param name="stand">Plan.</param>
    /// <returns>Die Diagrammdaten oder <c>null</c>, solange keine Staffel geöffnet ist.</returns>
    internal Diagrammdaten? Diagramme(Planstand stand) => sitzung?.Diagramme(stand.Spiele);

    /// <summary>Automatisch ermittelte Enddaten der Viertelrunden für die aktuellen Optionen.</summary>
    /// <returns>Die Daten oder <c>null</c>, solange keine Staffel geöffnet ist.</returns>
    internal (DateOnly Mitte1, DateOnly Mitte2)? AutomatischeRundenmitten() => sitzung?.AutomatischeRundenmitten();

    /// <summary>
    /// Der angezeigte Plan hat sich geändert (aktive Ansicht, ihre Planquelle, Generierung): Export für click-TT neu
    /// bestimmen.
    /// </summary>
    internal void ExportAktualisieren()
    {
        CsvHinweis = ExportQuelle() is PlanQuelle quelle ? "Für click-TT exportieren: " + quelle.Name : KeinExportplan;
        CsvExportierenCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Löscht einen gemerkten Plan nach Rückfrage.</summary>
    /// <param name="quelle">Quelle des gemerkten Plans.</param>
    /// <returns>Erledigt nach Rückfrage und Löschen.</returns>
    internal async Task GemerktenPlanEntfernenAsync(PlanQuelle quelle)
    {
        if (sitzung is not Plansitzung s || quelle.Eintrag is not GemerkterPlanEintrag eintrag)
        {
            return;
        }

        if (!await oberflaeche.FragenAsync("Gemerkten Plan entfernen", $"Den gemerkten Plan „{eintrag.Name}“ endgültig löschen?"))
        {
            return;
        }

        try
        {
            s.GemerktenPlanEntfernen(eintrag);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            await oberflaeche.MeldenAsync("Gemerkten Plan entfernen", fehler.Message);
        }

        gemerkteStaende.Remove(eintrag.Pfad);
        QuellenNeuAufbauen();
    }

    /// <summary>
    /// Der Plan, den alle Ansichten zeigen: der Stand der laufenden Generierung, sonst der zuletzt gespeicherte (gesichert
    /// oder gemerkt), sonst der Plan aus click-TT, sonst die Generierung selbst (ohne Plan).
    /// </summary>
    /// <param name="quellen">Die möglichen Quellen; die Wahl stammt immer aus dieser Liste.</param>
    /// <returns>Die Quelle.</returns>
    internal PlanQuelle AktuellerPlan(IReadOnlyList<PlanQuelle> quellen)
    {
        if ((laufenderStand is not null || Laeuft) && quellen.Contains(PlanQuelle.Laufend))
        {
            return PlanQuelle.Laufend;
        }

        if (gewaehlterPlan is { } gewaehlt && quellen.Contains(gewaehlt))
        {
            return gewaehlt;
        }

        if (quellen.Where(q => q.Art is PlanQuellenArt.GesicherterPlan or PlanQuellenArt.GemerkterPlan && q.Eintrag is not null)
            .MaxBy(q => q.Eintrag!.Geaendert) is { } gespeichert)
        {
            return gespeichert;
        }

        return quellen.FirstOrDefault(q => q.Art == PlanQuellenArt.ClickTtPlan) ?? PlanQuelle.Laufend;
    }

    /// <summary>Ob zwei Pläne dieselben Begegnungen an denselben Tagen haben, gleich in welcher Reihenfolge.</summary>
    private static bool GleicheBegegnungen(IReadOnlyList<Spiel> a, IReadOnlyList<Spiel> b)
    {
        static string Schluessel(Spiel s) => string.Create(CultureInfo.InvariantCulture, $"{s.Zeitpunkt:yyyy-MM-dd}|{s.Heim}|{s.Gast}");
        return a.Count == b.Count && a.Select(Schluessel).Order(StringComparer.Ordinal).SequenceEqual(b.Select(Schluessel).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    /// <summary>Der Text für die Sitzung: leer, wenn es die Standardeinteilung ist.</summary>
    private static string Sitzungstext(Stufeneinteilung einteilung) =>
        einteilung.Text() == Stufeneinteilung.Standard.Vervollstaendigt().Text() ? string.Empty : einteilung.Text();

    /// <summary>Die Mindestspiele als Zeilen der Einrichtung.</summary>
    private static List<string> Mindestspielzeilen(IReadOnlyList<Pflichtspielzeit> zeiten) =>
        [.. zeiten.Select(z => string.Create(Deutsch, $"{z.Bezeichnung}: mindestens {z.Anzahl} {(z.Anzahl == 1 ? "Spiel" : "Spiele")}"))];

    /// <summary>Die Einteilung als Aufzählung für die Einrichtung: je Stufe eine Überschrift, darunter die Kriterien mit Nummer.</summary>
    private static List<string> Einteilungszeilen(Stufeneinteilung einteilung, Berechnungsoptionen optionen)
    {
        Stufeneinteilung e = einteilung.Vervollstaendigt();
        var zeilen = new List<string> { "Stufe A", "  A1 Harte Fehler (fest)" };
        zeilen.AddRange(e.A.Select((k, i) => string.Create(Deutsch, $"  A{i + 2} {Planqualitaet.Name(k)}")));
        zeilen.Add(string.Empty);
        zeilen.Add("Stufe B");
        zeilen.AddRange(e.B.Select((k, i) => string.Create(Deutsch, $"  B{i + 1} {Planqualitaet.Name(k)}")));
        zeilen.Add(string.Empty);
        zeilen.Add("Stufe C");
        zeilen.AddRange(e.C.Where(k => Stufeneinteilung.Beruecksichtigt(k, optionen)).Select((k, i) => string.Create(Deutsch, $"  C{i + 1} {Planqualitaet.Name(k)}")));
        List<string> ohne = [.. e.C.Where(k => !Stufeneinteilung.Beruecksichtigt(k, optionen)).Select(k => "  " + Planqualitaet.Name(k))];
        if (ohne.Count > 0)
        {
            zeilen.Add(string.Empty);
            zeilen.Add("Nicht berücksichtigt");
            zeilen.AddRange(ohne);
        }

        return zeilen;
    }

    private static string Anzahltext(int verstoesse, int meldungen) => (verstoesse, meldungen) switch
    {
        (1, _) => "1 Verstoß",
        (> 1, _) => string.Create(Deutsch, $"{verstoesse} Verstöße"),
        (_, 1) => "1 Meldung",
        (_, > 1) => string.Create(Deutsch, $"{meldungen} Meldungen"),
        _ => "Abweichung",
    };

    private static IReadOnlyList<string> DetailMeldungen(Plansitzung s, MannschaftsKostenartGewichtungsziel ziel, Planstand? angezeigt)
    {
        IReadOnlyList<string> meldungen = angezeigt is null ? [] : s.Meldungen(angezeigt.Spiele, ziel.Name, ziel.Art);
        return meldungen.Count > 0 ? meldungen : ["Zu dieser Kostenart gibt es bei dieser Mannschaft keine Meldung."];
    }

    private static List<Abschnitt> PlanAbschnitte(Plansitzung s, Planstand stand, DruckauswahlViewModel auswahl)
    {
        var abschnitte = new List<Abschnitt>();
        if (auswahl.Kosten)
        {
            abschnitte.Add(Druckbericht.Kosten(Kostendarstellung.Kennzahlen(stand.Bewertung, s.Optionen), Kostendarstellung.Tabelle(stand.Bewertung, s.Optionen, s.Staffel)));
        }

        IReadOnlyList<Terminplanzeile> plan = s.Terminplan(stand.Spiele);
        if (auswahl.Spielplan)
        {
            abschnitte.Add(Druckbericht.Termine("Spielplan", Terminzeilen.Spielplan(plan)));
        }

        if (auswahl.Mannschaftsplaene)
        {
            abschnitte.Add(Druckbericht.Termine("Mannschaftspläne", Terminzeilen.Mannschaftsplaene(plan, s.Staffel, mitNachbarn: false)));
        }

        if (auswahl.MannschaftsplaeneMitNachbarn)
        {
            abschnitte.Add(Druckbericht.Termine("Mannschaftspläne mit Nachbarmannschaften", Terminzeilen.Mannschaftsplaene(plan, s.Staffel, mitNachbarn: true)));
        }

        if (auswahl.Diagramme)
        {
            abschnitte.Add(Druckbericht.Diagramme(s.Diagramme(stand.Spiele)));
        }

        return abschnitte;
    }

    private static List<Zuletztzeile> Zeilen(IReadOnlyList<ZuletztGeoeffnet> eintraege)
    {
        DateTime heute = DateTime.Today;
        return eintraege.Select(e => new Zuletztzeile(
            e.Name.Length > 0 ? e.Name : Path.GetFileNameWithoutExtension(e.Pfad),
            e.Pfad,
            Path.GetDirectoryName(e.Pfad) ?? string.Empty,
            Zeitangabe(e.Zeitpunkt, heute))).ToList();
    }

    private static string Zeitangabe(DateTime zeitpunkt, DateTime heute)
    {
        if (zeitpunkt.Date == heute)
        {
            return "heute, " + zeitpunkt.ToString("HH:mm", Deutsch);
        }

        return zeitpunkt.Date == heute.AddDays(-1) ? "gestern, " + zeitpunkt.ToString("HH:mm", Deutsch) : zeitpunkt.ToString("dd.MM.yyyy", Deutsch);
    }

    private static string? Ansichtsart(IDockable? ansicht) => ansicht switch
    {
        KostenAnsichtViewModel => "Kosten",
        QualitaetAnsichtViewModel => "Qualitaet",
        MeldungenAnsichtViewModel => "Meldungen",
        TerminplanAnsichtViewModel => "Terminplan",
        DiagrammAnsichtViewModel => "Diagramme",
        TerminwunschAnsichtViewModel => "Terminwuensche",
        NachbarterminAnsichtViewModel => "Nachbarn",
        KompaktspieltageAnsichtViewModel => "Kompakt",
        OptionenAnsichtViewModel => "Einstellungen",
        _ => null,
    };

    private static string Zahl(double wert) => wert.ToString("N0", Deutsch);

    private static string Statustext(Optimierungsstand stand)
    {
        string text = $"{Zahl(stand.Durchlaeufe)} Pläne berechnet ({Zahl(stand.PlaeneProSekunde)} Pläne/s)";
        if (stand.Kosten >= 0)
        {
            text += $" · Kosten {Kostenanzeige.Kurz(stand.Kosten)} · {stand.Verbesserungen} Verbesserungen"
                + $" · letzte vor {stand.SeitLetzterVerbesserung:hh\\:mm\\:ss}";
        }

        if (stand.SpezialKostenart is { } art)
        {
            text += $" · Spezial-Insel: {Referenzbewertung.Kostenartnamen[(int)art]}";
        }

        if (stand.Lenkung is { } lenkung)
        {
            text += $" · Automodus: {lenkung.Bezeichnung}";
        }

        return stand.Pausiert ? "Angehalten – " + text : text;
    }

    /// <summary>
    /// Frage zum Vorschlag „nur Rückrunde“ (Original: „Die Vorrunde liegt in der Vergangenheit. Soll nur die Rückrunde
    /// generiert werden?“). Das Original fragt schon ab 60 Tagen vor Beginn der Rückrunde; deshalb nennt die Frage das Datum.
    /// </summary>
    private static string RueckrundenFrage(DateOnly? rueckrunde) => rueckrunde is DateOnly beginn
        ? $"Die Rückrunde beginnt am {beginn.ToString("dd.MM.yyyy", Deutsch)}, die Vorrunde ist also (fast) vorbei. Soll nur die Rückrunde generiert werden?"
        : "Die Vorrunde liegt in der Vergangenheit. Soll nur die Rückrunde generiert werden?";

    /// <summary>Die Ansicht mit dem Fokus, sonst die aktive Ansicht des Hauptbereichs, sofern sie vergrößert werden kann.</summary>
    private IZoombar? ZoombareAnsicht()
    {
        if (IstNormal)
        {
            // Im normalen Modus vergrößern sich Terminplan und Diagramme des besten Plans; die Übersicht bleibt, wie sie ist.
            if (Normal.ZeigtTerminplan)
            {
                return Normal.Terminplan;
            }

            return Normal.ZeigtDiagramme ? Normal.Diagramme : null;
        }

        return Layout.FocusedDockable as IZoombar ?? (Layout.ActiveDockable as IDock)?.ActiveDockable as IZoombar;
    }

    private string NaechsteId() => "Ansicht" + (naechsteAnsicht++).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Öffnen: die XML-Datei der Staffel, auf Wunsch zusammen mit Mannschaftsmeldung (CSV) und Terminwünschen (PDF) aus
    /// click-TT (Peter, 14.10.2026). Passen sie zur Staffel, werden sie gleich übernommen und der Punkt „Daten aus click-TT
    /// ergänzen“ der Einrichtung ist erledigt.
    /// </summary>
    private async Task OeffnenAsync()
    {
        const string Titeltext = "Staffel öffnen";
        IReadOnlyList<string> pfade = await oberflaeche.DateienOeffnenAsync(Titeltext, [ClickTtDateien, PlanDateien]);
        await DateienAuswertenAsync(pfade);
    }

    /// <summary>Öffnet eine Staffel aus ausgewählten oder abgelegten Dateien: eine XML-Datei, dazu höchstens eine CSV- und eine PDF-Datei aus click-TT.</summary>
    /// <param name="pfade">Die Dateien.</param>
    /// <returns>Erledigt, wenn die Staffel geöffnet ist (oder ein Hinweis kam).</returns>
    private async Task DateienAuswertenAsync(IReadOnlyList<string> pfade)
    {
        const string Titeltext = "Staffel öffnen";
        if (pfade.Count == 0)
        {
            return;
        }

        List<string> Mit(string endung) => pfade.Where(p => string.Equals(Path.GetExtension(p), endung, StringComparison.OrdinalIgnoreCase)).ToList();
        List<string> xml = Mit(".xml");
        List<string> csv = Mit(".csv");
        List<string> pdf = Mit(".pdf");
        string? problem = (xml.Count, csv.Count, pdf.Count, pfade.Count - xml.Count - csv.Count - pdf.Count) switch
        {
            (0, _, _, _) => "Bitte die XML-Datei der Staffel mit auswählen (Terminmeldung für Meinl-Generator).",
            (> 1, _, _, _) => "Bitte nur eine XML-Datei auswählen – je Staffel eine.",
            (_, > 1, _, _) => "Bitte höchstens eine Mannschaftsmeldung (CSV) auswählen.",
            (_, _, > 1, _) => "Bitte höchstens einen Bericht „Terminwünsche“ (PDF) auswählen.",
            (_, _, _, > 0) => "Ausgewählt werden können nur XML-, CSV- und PDF-Dateien aus click-TT.",
            _ => null,
        };
        if (problem is not null)
        {
            await oberflaeche.MeldenAsync(Titeltext, problem);
            return;
        }

        await StaffelOeffnenAsync(xml[0], csv.FirstOrDefault(), pdf.FirstOrDefault());
    }

    /// <summary>
    /// Übernimmt die beim Öffnen mit ausgewählten Exporte aus click-TT – jeden nur, wenn er zur Staffel passt, d. h. jede
    /// Mannschaft der Staffel darin vorkommt. Wie auf der Seite „Daten aus click-TT“ der Einrichtung (dort mit „Auswahl
    /// übernehmen“), die Mannschaftsmeldung auch als Setzliste.
    /// </summary>
    /// <returns>Je Datei, die nicht passte oder nicht gelesen werden konnte, ein Hinweis; leer, wenn alles übernommen ist.</returns>
    private async Task<List<string>> ZusatzdateienUebernehmenAsync(Plansitzung s, string? csv, string? pdf)
    {
        static string? Hinweis(ZusatzdatenSeiteViewModel seite, string datei, string was, IReadOnlyList<string> fehlend)
        {
            if (seite.HatFehler)
            {
                return $"{datei}: {seite.Fehler}";
            }

            return fehlend.Count > 0 ? $"{datei} passt nicht zu dieser Staffel – {was}: {string.Join(", ", fehlend)}." : null;
        }

        var hinweise = new List<string>();
        if (pdf is not null)
        {
            Datenbearbeitung bearbeitung = s.DatenBearbeiten();
            var seite = new ZusatzdatenSeiteViewModel(bearbeitung, oberflaeche);
            seite.TerminwuenscheLaden(pdf);
            string datei = $"Bericht „Terminwünsche“ ({Path.GetFileName(pdf)})";
            string? hinweis = Hinweis(seite, datei, "nicht darin", seite.NichtImBericht());
            hinweise.AddRange(hinweis is null ? await ZusatzseiteUebernehmenAsync(s, bearbeitung, seite, datei) : [hinweis]);
        }

        if (csv is not null)
        {
            Datenbearbeitung bearbeitung = s.DatenBearbeiten();
            var seite = new ZusatzdatenSeiteViewModel(bearbeitung, oberflaeche);
            seite.AufstellungenLaden(csv);
            string datei = $"Mannschaftsmeldung ({Path.GetFileName(csv)})";
            string? hinweis = Hinweis(seite, datei, "ohne Aufstellung", seite.OhneAufstellung);
            hinweise.AddRange(hinweis is null ? await ZusatzseiteUebernehmenAsync(s, bearbeitung, seite, datei) : [hinweis]);
        }

        return hinweise;
    }

    /// <summary>Speichert eine Seite „Daten aus click-TT“ wie mit „Auswahl übernehmen“.</summary>
    /// <returns>Leer, wenn gespeichert; sonst ein Hinweis.</returns>
    private async Task<List<string>> ZusatzseiteUebernehmenAsync(Plansitzung s, Datenbearbeitung bearbeitung, ZusatzdatenSeiteViewModel seite, string datei)
    {
        var dialog = new DatenDialogViewModel(bearbeitung, [seite]);
        if (!dialog.Bestaetigen() || !await UebernehmenAsync(s, bearbeitung))
        {
            return [$"{datei} konnte nicht übernommen werden."];
        }

        KopfAktualisieren(s);
        NachAenderung(s);
        return [];
    }

    /// <summary>
    /// Original <c>MenuNewClick</c>: leere Plandatei anlegen, öffnen und sofort „Spielplandaten bearbeiten“ zeigen. Alle
    /// Daten (Liga, Mannschaften, Termine …) werden dann von Hand eingegeben; Änderungen speichert das Programm in diese Datei.
    /// </summary>
    private async Task NeueDateiAsync()
    {
        const string Titeltext = "Neue Datei zur komplett manuellen Eingabe erstellen";
        string? pfad = await oberflaeche.DateiSpeichernAsync(Titeltext, "Neue Staffel.xml", new Dateifilter("Plandateien", ["*.xml"]));
        if (pfad is null)
        {
            return;
        }

        try
        {
            Plansitzung.NeueDateiAnlegen(pfad);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            await oberflaeche.MeldenAsync(Titeltext, $"Die Datei konnte nicht angelegt werden:{Environment.NewLine}{fehler.Message}");
            return;
        }

        if (await StaffelOeffnenAsync(pfad))
        {
            await DatenBearbeitenAsync();
        }
    }

    /// <summary>Zeigt die Anleitung, die neben dem Programm liegt; fehlt sie, erscheint ein Hinweis.</summary>
    private async Task AnleitungAsync()
    {
        string pfad = Path.Combine(AppContext.BaseDirectory, Anleitungsdatei);
        if (File.Exists(pfad))
        {
            await oberflaeche.DateiAnzeigenAsync(pfad);
        }
        else
        {
            await oberflaeche.MeldenAsync("Anleitung", "Die Anleitung wurde nicht gefunden: " + pfad);
        }
    }

    /// <summary>
    /// Schließt die Staffel (nicht im Original): Generierung beenden, alle Ansichten schließen, Startseite zeigen. Läuft
    /// schon ein Plan, wird vorher nachgefragt, weil nicht gemerkte Pläne verloren gehen.
    /// </summary>
    private async Task SchliessenAsync()
    {
        if (sitzung is null)
        {
            return;
        }

        if (!await PlanSichernAsync("Die Staffel wird geschlossen."))
        {
            return;
        }

        Stoppen();
        Volatile.Write(ref sitzung, null);
        schrankenvorrat.Leeren();
        laufenderStand = null;
        KompaktZuruecksetzen();
        clickTtStand = null;
        gemerkteStaende.Clear();
        gewaehlterPlan = null;
        QuellenNeuAufbauen();
        Einrichtung = null;
        var offen = new List<IDockable>(ansichten);
        offen.AddRange(new IDockable?[] { optionenAnsicht, terminwunschAnsicht, nachbarterminAnsicht, kompaktAnsicht, leitstandAnsicht, verlaufAnsicht }.OfType<IDockable>());
        foreach (IDockable ansicht in offen)
        {
            fabrik.CloseDockable(ansicht);
        }

        ansichten.Clear();
        optionenAnsicht = null;
        terminwunschAnsicht = null;
        nachbarterminAnsicht = null;
        kompaktAnsicht = null;
        leitstandAnsicht = null;
        verlaufAnsicht = null;
        AnsichtOeffnen(new KostenAnsichtViewModel(this, NaechsteId()));

        Titel = UeberViewModel.Programm;
        Staffelname = string.Empty;
        Staffelinfo = string.Empty;
        Rundentext = string.Empty;
        Statuszeile = "Bitte eine click-TT-Datei oder Plandatei öffnen.";
        normal?.StaffelGeschlossen();
        Anzeige.Zuruecksetzen("Generierung noch nicht gestartet");
        OnPropertyChanged(nameof(IstGeoeffnet));
        OnPropertyChanged(nameof(ZeigtArbeitsbereich));
        OnPropertyChanged(nameof(AktiveAnsicht));
        PlanLoeschenAktualisieren();
        KompaktAktualisieren();
        StartenCommand.NotifyCanExecuteChanged();
        GenerierungCommand.NotifyCanExecuteChanged();
        KostenoptimierungCommand.NotifyCanExecuteChanged();
        AutomodusCommand.NotifyCanExecuteChanged();
        EinstellungenCommand.NotifyCanExecuteChanged();
        DatenCommand.NotifyCanExecuteChanged();
        DruckenCommand.NotifyCanExecuteChanged();
        TerminwunschansichtCommand.NotifyCanExecuteChanged();
        NachbarterminansichtCommand.NotifyCanExecuteChanged();
        LeitstandCommand.NotifyCanExecuteChanged();
        VerlaufCommand.NotifyCanExecuteChanged();
        SchliessenCommand.NotifyCanExecuteChanged();
        BefehleAktualisieren();
        QuellenNeuAufbauen();
        AlleAnsichtenAktualisieren();
    }

    private async Task<bool> StaffelOeffnenAsync(string pfad, string? mannschaftsmeldung = null, string? terminwuensche = null)
    {
        if (!await PlanSichernAsync("Eine andere Staffel wird geöffnet."))
        {
            return false;
        }

        Plansitzung neu;
        try
        {
            // Der normale Modus arbeitet nur mit den Dateien vom Start (Peter, 17.11.2026): ohne gespeicherte Optionen,
            // immer die ganze Runde; er schreibt nichts in die Daten des Expertenmodus. Die .modifications gelten nur,
            // wenn sie zu diesem Import gehören (Peter, 23.11.2026).
            neu = IstNormal ? Plansitzung.OeffnenNurImport(pfad, eigeneBasis) : Plansitzung.Oeffnen(pfad, eigeneBasis, uebernahmeAus);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException or XmlException or FormatException
            or ClickTtFormatException or PlanDatenFormatException)
        {
            await oberflaeche.MeldenAsync("Staffel öffnen", $"Die Datei konnte nicht geöffnet werden:{Environment.NewLine}{fehler.Message}");
            return false;
        }

        // Eine laufende oder angehaltene Generierung gehört zur bisherigen Staffel: beenden, auch in der Anzeige
        // (sonst stünde dort weiter „Fortsetzen“, obwohl es für die neue Staffel nichts fortzusetzen gibt).
        Stoppen();
        Volatile.Write(ref sitzung, neu);
        schrankenvorrat.Leeren();
        laufenderStand = null;
        KompaktZuruecksetzen();
        clickTtStand = null;
        gemerkteStaende.Clear();

        // Sofort die Planquellen der neuen Staffel (Peter, 08.11.2026): Mit denen der bisherigen (gemerkte Pläne aus deren Ordner)
        // brach das Öffnen ab („Der Plan gehört nicht zu dieser Staffel“), und es blieb bei den alten Quellen.
        gewaehlterPlan = null;
        QuellenNeuAufbauen();
        KopfAktualisieren(neu);
        AktiveAnsicht = Ansichtsart((Layout.ActiveDockable as IDock)?.ActiveDockable) ?? string.Empty;
        Anzeige.Zuruecksetzen("Generierung noch nicht gestartet");
        ZuletztMerken(neu);
        string herkunft = neu.UebernommenAus is null ? string.Empty : " Optionen und gemerkte Pläne wurden aus dem Original übernommen (nur kopiert).";
        Statuszeile = $"{neu.Staffel.Name}: {neu.Staffel.Mannschaften.Count} Mannschaften. Generierung noch nicht gestartet.{herkunft}";
        OnPropertyChanged(nameof(IstGeoeffnet));
        OnPropertyChanged(nameof(ZeigtArbeitsbereich));
        OnPropertyChanged(nameof(AktiveAnsicht));
        PlanLoeschenAktualisieren();
        StartenCommand.NotifyCanExecuteChanged();
        GenerierungCommand.NotifyCanExecuteChanged();
        KostenoptimierungCommand.NotifyCanExecuteChanged();
        AutomodusCommand.NotifyCanExecuteChanged();
        EinstellungenCommand.NotifyCanExecuteChanged();
        DatenCommand.NotifyCanExecuteChanged();
        DruckenCommand.NotifyCanExecuteChanged();
        SchliessenCommand.NotifyCanExecuteChanged();
        BefehleAktualisieren();
        optionenAnsicht?.Laden();
        terminwunschAnsicht?.Laden();
        nachbarterminAnsicht?.Laden();
        KompaktAktualisieren();

        // Mit ausgewählte Exporte aus click-TT gleich übernehmen; was nicht passt, bleibt in der Einrichtung offen.
        bool zusatz = mannschaftsmeldung is not null || terminwuensche is not null;
        List<string> hinweise = zusatz ? await ZusatzdateienUebernehmenAsync(neu, mannschaftsmeldung, terminwuensche) : [];
        Einrichtung = EinrichtungErstellen(neu);
        if (Einrichtung is null)
        {
            ArbeitsbereichEinrichten();
        }

        if (hinweise.Count > 0)
        {
            string text = string.Join(Environment.NewLine, hinweise) + " Bitte die passende Datei unter „Daten aus click-TT ergänzen“ laden.";
            if (Einrichtung is not null)
            {
                Einrichtung.Meldung = text;
            }
            else
            {
                await oberflaeche.MeldenAsync("Daten aus click-TT", text);
            }
        }
        else if (zusatz)
        {
            Statuszeile += " Daten aus click-TT übernommen.";
        }

        normal?.StaffelGeoeffnet(mannschaftsmeldung, terminwuensche, hinweise);
        return true;
    }

    /// <summary>
    /// Rückfragen des Originals nach dem Öffnen (<c>OpenFile</c>) als Einrichtungsseite statt einzelner Fenster: gespeicherte
    /// Benutzereinstellungen weiterverwenden, Rundenvorschlag (Halbrunde bzw. nur Rückrunde) und beim ersten Öffnen die
    /// Punkte des Erststart-Assistenten.
    /// </summary>
    /// <param name="neu">Die gerade geöffnete Staffel.</param>
    /// <returns>Die Seite oder <c>null</c>, wenn es nichts zu klären gibt.</returns>
    private EinrichtungViewModel? EinrichtungErstellen(Plansitzung neu)
    {
        normalTrotzVereinswuenschen = false;
        verfahrensschritt = null;
        var schritte = new List<Einrichtungsschritt>();

        // Als erster Punkt weitere Exporte aus click-TT (nicht im Original); schon übernommen: als erledigt markiert.
        // Erledigt erst, wenn Mannschaftsmeldung und Terminwünsche übernommen sind – auch über mehrere Sitzungen.
        static bool BeideGeladen(Datenbearbeitung d) => d.MannschaftsmeldungVermerk.Length > 0 && d.TerminwunschVermerk.Length > 0;

        // Für Kompaktspieltage ist der Bericht „Terminwünsche“ Pflicht: ohne Hallenadressen keine Karte und keine Entfernungen.
        bool kompakt = neu.IstClickTtDatei && Kompaktplanung.InFrage(neu.Staffel, neu.Optionen.Rundenplanung, false);
        var zusatzschritt = new Einrichtungsschritt(1, "Daten aus click-TT ergänzen", ZusatzdatenSeiteViewModel.Einrichtungstext, [], [])
        {
            IstVollstaendig = () => BeideGeladen(neu.DatenBearbeiten()),
            IstPflichtErfuellt = kompakt ? () => neu.DatenBearbeiten().TerminwunschVermerk.Length > 0 : null,
            Pflichthinweis = "Für Kompaktspieltage wird der Bericht „Terminwünsche“ (PDF) gebraucht: Hallenadressen für Karte und Entfernungen, Bemerkungen der Vereine. Bitte zuerst laden.",
        };
        if (BeideGeladen(neu.DatenBearbeiten()))
        {
            zusatzschritt.Zustand = Schrittzustand.Erledigt;
        }

        schritte.Add(zusatzschritt);

        // Im normalen Modus nur, was die Planung dort braucht (Peter, 19.12.2026): Daten aus click-TT, Runde und Kompaktspieltage;
        // gespeicherte Einstellungen, Kriterienreihenfolge und Erststart-Hinweise gehören zum Expertenmodus.
        bool experte = IstExperte;
        IReadOnlyList<string> abweichungen = experte ? neu.AbweichungenVomStandard() : [];
        if (abweichungen.Count > 0)
        {
            schritte.Add(new Einrichtungsschritt(
                schritte.Count + 1,
                "Gespeicherte Einstellungen",
                "Bei der letzten Verwendung wurden zu dieser Staffel folgende Einstellungen hinterlegt:",
                abweichungen,
                [
                    new Einrichtungsoption("Diese Einstellungen verwenden", "wie bei der letzten Verwendung"),
                    new Einrichtungsoption("Standardeinstellungen verwenden", "nur für diese Sitzung; die gespeicherten bleiben erhalten"),
                ]));
        }

        Einrichtungsschritt stufenschritt = KriterienschrittErstellen(neu, schritte.Count + 1, experte);
        schritte.Add(stufenschritt);
        Einrichtungsschritt? mindestschritt = MindestspielschrittErstellen(neu, schritte.Count + 1);
        if (mindestschritt is not null)
        {
            schritte.Add(mindestschritt);
        }

        Rundenvorschlag vorschlag = neu.RundeVorschlagen(DateOnly.FromDateTime(DateTime.Today));
        Einrichtungsschritt? rundenschritt = null;
        if (vorschlag != Rundenvorschlag.Keiner)
        {
            rundenschritt = RundenschrittErstellen(neu, schritte.Count + 1, vorschlag);
            schritte.Add(rundenschritt);
        }

        Einrichtungsschritt? kompaktschritt = KompaktschrittErstellen(neu, schritte.Count + 1, vorschlag);
        if (kompaktschritt is not null)
        {
            schritte.Add(kompaktschritt);
        }

        if (experte && neu.ErsterStart)
        {
            int bisher = schritte.Count;
            schritte.AddRange(neu.Erststarthinweise().Select((h, i) => new Einrichtungsschritt(bisher + i + 1, h)));
        }

        // Im normalen Modus immer (Peter, 19.12.2026): Die Grundeinstellungen stehen stets zur Verfügung, erledigte Punkte mit Haken.
        return experte && schritte.TrueForAll(s => s.Zustand == Schrittzustand.Erledigt)
            ? null
            : new EinrichtungViewModel(
                neu.Staffel.Name + " einrichten",
                schritte,
                schritt => ReferenceEquals(schritt, kompaktschritt)
                    ? KompaktschrittUebernehmenAsync(neu, schritt)
                    : EinrichtungsschrittUebernehmenAsync(neu, schritt, stufenschritt, mindestschritt, rundenschritt, vorschlag),
                schritt => ReferenceEquals(schritt, zusatzschritt) ? ZusatzseiteErzeugen(neu) : SeiteErzeugen(neu, schritt),
                EinrichtungAbschliessen,
                SchliessenAsync);
    }

    private DatenDialogViewModel ZusatzseiteErzeugen(Plansitzung s)
    {
        Datenbearbeitung bearbeitung = s.DatenBearbeiten();
        return new DatenDialogViewModel(bearbeitung, [new ZusatzdatenSeiteViewModel(bearbeitung, oberflaeche)]);
    }

    private DatenDialogViewModel? SeiteErzeugen(Plansitzung s, Einrichtungsschritt schritt)
    {
        if (schritt.Punkt is not Erststartpunkt punkt)
        {
            return null;
        }

        Datenbearbeitung bearbeitung = s.DatenBearbeiten();
        DatenSeiteViewModel seite = punkt switch
        {
            Erststartpunkt.Spiellokale => new SpiellokaleSeiteViewModel(bearbeitung, oberflaeche),
            Erststartpunkt.Koppeltermine => new HeimkoppelnSeiteViewModel(bearbeitung),
            Erststartpunkt.Auswaertskoppeln => new AuswaertskoppelnSeiteViewModel(bearbeitung, oberflaeche),
            Erststartpunkt.Setzliste => new SetzlistenSeiteViewModel(bearbeitung),
            _ => new PflichtspieltageSeiteViewModel(bearbeitung, oberflaeche),
        };
        return new DatenDialogViewModel(bearbeitung, [seite]);
    }

    /// <summary>Übernimmt einen Punkt der Einrichtung: Kriterien, Mindestspiele, Rundenplanung (mit Vorschlag) oder einen anderen Punkt.</summary>
    private Task<bool> EinrichtungsschrittUebernehmenAsync(
        Plansitzung s,
        Einrichtungsschritt schritt,
        Einrichtungsschritt? stufenschritt,
        Einrichtungsschritt? mindestschritt,
        Einrichtungsschritt? rundenschritt,
        Rundenvorschlag vorschlag)
    {
        if (ReferenceEquals(schritt, stufenschritt))
        {
            return Task.FromResult(KriterienschrittUebernehmen(s, schritt));
        }

        if (ReferenceEquals(schritt, mindestschritt))
        {
            return MindestspieleUebernehmenAsync(s, schritt);
        }

        return SchrittUebernehmenAsync(s, schritt, ReferenceEquals(schritt, rundenschritt) ? vorschlag : Rundenvorschlag.Keiner);
    }

    /// <summary>Einrichtung: gespeicherte Kriterienreihenfolge verwenden oder für diese Sitzung die Standardreihenfolge.</summary>
    private bool KriterienschrittUebernehmen(Plansitzung s, Einrichtungsschritt schritt)
    {
        if (!ReferenceEquals(s, sitzung))
        {
            return false;
        }

        if (ReferenceEquals(schritt, verfahrensschritt))
        {
            normalTrotzVereinswuenschen = schritt.Auswahl == 1;
            s.KostenartenWeglassenFuerDieseSitzung(OhneKostenarten(s.Staffel));
            s.KriterienstufenFuerDieseSitzung(Sitzungstext(VerbandsEinteilung(s.Staffel)));
            if (abstaendeVomVerband)
            {
                (int tage, bool wochenende, int pause) = Verbandsprofil.Abstaende(WirksamerVerband(s.Staffel));
                s.AbstaendeFuerDieseSitzung(tage, wochenende, pause);
                optionenAnsicht?.Laden();
            }

            AlleAnsichtenAktualisieren();
            return true;
        }

        // Zwei Optionen nur bei einer gespeicherten eigenen Einteilung: die zweite ist die des Verbands, nur für diese Sitzung.
        if (schritt.Optionen.Count > 1 && schritt.Auswahl == 1)
        {
            s.KriterienstufenFuerDieseSitzung(Sitzungstext(VerbandsEinteilung(s.Staffel)));
            AlleAnsichtenAktualisieren();
        }

        return true;
    }

    /// <summary>
    /// Der Punkt „Kriterien“ der Einrichtung (Peter, 20.12.2026): die Einteilung in A, B und C nach dem Verband zum Sichten und
    /// Bestätigen. Ohne gespeicherte eigene Einteilung gilt die des Verbands gleich für diese Sitzung (sie ist der Vorschlag);
    /// mit einer gespeicherten, die abweicht, stehen beide zur Wahl. Im normalen Modus ist der Punkt immer offen, im
    /// Expertenmodus nur, wenn die Einteilung vom Standard oder vom Verband abweicht.
    /// </summary>
    private Einrichtungsschritt KriterienschrittErstellen(Plansitzung neu, int nummer, bool experte)
    {
        Verband verband = GewaehlterVerband;
        Stufeneinteilung profil = VerbandsEinteilung(neu.Staffel);
        string verbandText = "Einteilung des Verbands " + verband.Name;

        // Die Abstände des Verbands gelten für diese Sitzung, solange die Staffel die Standardabstände hat (Peter, 20.12.2026).
        (int tage, bool wochenende, int pause) = Verbandsprofil.Abstaende(WirksamerVerband(neu.Staffel));
        bool standardabstaende = neu.Optionen.Mindestabstand == Berechnungsoptionen.StandardMindestabstand && !neu.Optionen.WochenendeDazwischen
            && neu.Optionen.MindestpauseHeimAuswaerts == 0;
        if (standardabstaende && (tage != Berechnungsoptionen.StandardMindestabstand || wochenende || pause > 0))
        {
            neu.AbstaendeFuerDieseSitzung(tage, wochenende, pause);
        }

        abstaendeVomVerband = standardabstaende;

        neu.KostenartenWeglassenFuerDieseSitzung(OhneKostenarten(neu.Staffel));
        string abstandszeile = neu.Optionen.WochenendeDazwischen
            ? "  Höchstens ein Spiel je Woche (Montag bis Sonntag)"
            : string.Create(Deutsch, $"  Mindestens {neu.Optionen.Mindestabstand} Tage zwischen zwei Spielen");
        string pausenzeile = neu.Optionen.MindestpauseHeimAuswaerts > 0
            ? string.Create(Deutsch, $"  Mindestens {neu.Optionen.MindestpauseHeimAuswaerts} Stunden zwischen Heim- und Auswärtsspiel (sonst ungültiger Termin)")
            : "  Keine Mindestpause zwischen Heim- und Auswärtsspiel";
        if (experte
            && !string.IsNullOrWhiteSpace(neu.Staffel.Kriterienstufen)
            && Stufeneinteilung.Lesen(neu.Staffel.Kriterienstufen) is Stufeneinteilung gespeichert
            && gespeichert.Vervollstaendigt().Text() != profil.Text())
        {
            return new Einrichtungsschritt(
                nummer,
                "Kriterien",
                "Zu dieser Staffel ist eine eigene Einteilung der Kriterien gespeichert; nach ihr richtet sich der Automodus. Sie weicht von der des Verbands " + verband.Name + " ab:",
                Einteilungszeilen(gespeichert, neu.Optionen),
                [
                    new Einrichtungsoption("Diese Einteilung verwenden", "wie bei der letzten Verwendung"),
                    new Einrichtungsoption(verbandText + " verwenden", "nur für diese Sitzung; die gespeicherte bleibt erhalten"),
                ]);
        }

        bool abweichend = profil.Text() != Stufeneinteilung.FuerStaffel(neu.Staffel).Text();
        if (abweichend)
        {
            neu.KriterienstufenFuerDieseSitzung(Sitzungstext(profil));
        }

        if (Verbandsprofil.NachVereinswuenschen(neu.Staffel))
        {
            verfahrensschritt = new Einrichtungsschritt(
                nummer,
                "Kriterien",
                "In dieser Staffel gibt es die Wünsche „zusammen mit“ und „im Wechsel mit“. Dafür gibt es ein eigenes Verfahren für die ganze Staffel: Beide Wünsche sind Pflicht, Koppeln und parallele Spiele zählen nicht. A muss eingehalten werden; B und C zählen zusammen, jeder Verstoß mit dem Preis des Meinl-Generators im HTTV. Abstände und Mindestspiele sind die des HTTV, auch wenn ein anderer Verband gewählt ist.",
                [.. Einteilungszeilen(profil, neu.Optionen), string.Empty, "Wünsche der Mannschaften", .. Vereinswunschpruefung.Zeilen(neu.Staffel, neu.Optionen).Select(z => "  " + z), string.Empty, "Abstände (änderbar in den Einstellungen)", abstandszeile, pausenzeile],
                [
                    new Einrichtungsoption("Zusammen/im Wechsel planen", "für die ganze Staffel"),
                    new Einrichtungsoption("Normal planen", verbandText + ", nur für diese Sitzung"),
                ]);
            verfahrensschritt.Vorwaehlen(0);
            return verfahrensschritt;
        }

        var schritt = new Einrichtungsschritt(
            nummer,
            "Kriterien",
            "So teilt das Programm die Kriterien für den Verband " + verband.Name + " ein: A muss eingehalten werden, B sind die Wünsche der Vereine, C der Feinschliff. Ändern lässt sich der Verband in den Einstellungen.",
            [.. Einteilungszeilen(profil, neu.Optionen), string.Empty, "Abstände (änderbar in den Einstellungen)", abstandszeile, pausenzeile],
            [new Einrichtungsoption("Diese Einteilung verwenden", verbandText)]);
        if (experte && !abweichend && profil.Text() == Stufeneinteilung.Standard.Vervollstaendigt().Text())
        {
            schritt.Zustand = Schrittzustand.Erledigt;
        }

        return schritt;
    }

    /// <summary>
    /// Der Punkt „Mindestspiele“ der Einrichtung (Peter, 20.12.2026): die Mindestzahl an Spielen je Monat bzw. Zweimonatsblock
    /// des Verbands als Pflichtspielzeiten; vorgewählt, damit sie auch beim Abschließen gelten. Schon eingetragen: erledigt.
    /// Ohne Mindestspiele im Verband oder ohne Saisondaten gibt es den Punkt nicht.
    /// </summary>
    private Einrichtungsschritt? MindestspielschrittErstellen(Plansitzung neu, int nummer)
    {
        if (neu.Staffel.Beginn is not DateOnly beginn || neu.Staffel.Ende is not DateOnly ende)
        {
            return null;
        }

        Verband verband = WirksamerVerband(neu.Staffel);
        IReadOnlyList<Pflichtspielzeit> zeiten = Verbandsprofil.Mindestspielzeiten(verband, beginn, ende);
        IReadOnlyList<Pflichtspielzeit> vorhanden = neu.DatenBearbeiten().Pflichtspielzeiten();
        int andere = vorhanden.Count - Verbandsprofil.OhneAndereVerbaende(vorhanden, verband, beginn, ende).Count;
        if (andere > 0)
        {
            var ersetzen = new Einrichtungsschritt(
                nummer,
                "Mindestspiele",
                "In den gespeicherten Daten stehen noch die Mindestspiele eines anderen Verbands. Sie gelten zusätzlich und machen den Plan schlechter. Für den Verband " + verband.Name + " gelten:",
                zeiten.Count == 0 ? ["keine Mindestspiele"] : Mindestspielzeilen(zeiten),
                [
                    new Einrichtungsoption("Ersetzen", string.Create(Deutsch, $"{andere} Zeiträume des anderen Verbands entfernen")),
                    new Einrichtungsoption("Nichts ändern", "alle eingetragenen Pflichtspielzeiten behalten"),
                ]);
            ersetzen.Vorwaehlen(0);
            return ersetzen;
        }

        if (zeiten.Count == 0)
        {
            return null;
        }

        var schritt = new Einrichtungsschritt(
            nummer,
            "Mindestspiele",
            "Der Verband " + verband.Name + " verlangt je Mannschaft eine Mindestzahl an Spielen je Zeitraum. Das Programm trägt sie als Pflichtspielzeiten ein (Kriterium Pflichtspieltage); vorhandene Pflichtspielzeiten bleiben:",
            Mindestspielzeilen(zeiten),
            [
                new Einrichtungsoption("Mindestspiele eintragen", "als Pflichtspielzeiten"),
                new Einrichtungsoption("Nicht eintragen", "nur die Pflichtspielzeiten aus click-TT"),
            ]);
        if (zeiten.All(z => vorhanden.Any(v => v.Von == z.Von && v.Bis == z.Bis)))
        {
            schritt.Zustand = Schrittzustand.Erledigt;
        }
        else
        {
            schritt.Vorwaehlen(0);
        }

        return schritt;
    }

    /// <summary>Einrichtung: die Mindestspiele des Verbands als Pflichtspielzeiten eintragen (gleiche Zeiträume nicht doppelt).</summary>
    private async Task<bool> MindestspieleUebernehmenAsync(Plansitzung s, Einrichtungsschritt schritt)
    {
        if (!ReferenceEquals(s, sitzung))
        {
            return false;
        }

        if (schritt.Auswahl != 0 || s.Staffel.Beginn is not DateOnly beginn || s.Staffel.Ende is not DateOnly ende)
        {
            return true;
        }

        Datenbearbeitung bearbeitung = s.DatenBearbeiten();
        List<Pflichtspielzeit> alle = [.. Verbandsprofil.OhneAndereVerbaende(bearbeitung.Pflichtspielzeiten(), WirksamerVerband(s.Staffel), beginn, ende)];
        alle.AddRange(Verbandsprofil.Mindestspielzeiten(WirksamerVerband(s.Staffel), beginn, ende).Where(z => !alle.Exists(v => v.Von == z.Von && v.Bis == z.Bis)).ToList());
        bearbeitung.PflichtspielzeitenSpeichern(alle);
        if (!await UebernehmenAsync(s, bearbeitung))
        {
            return false;
        }

        NachAenderung(s);
        return true;
    }

    /// <summary>Ob nach „zusammen mit“ und „im Wechsel mit“ geplant wird: erkannt an den Wünschen und in der Einrichtung nicht abgewählt.</summary>
    private bool NachVereinswuenschen(Staffel staffel) => !normalTrotzVereinswuenschen && Verbandsprofil.NachVereinswuenschen(staffel);

    /// <summary>Der Verband, dessen Abstände und Mindestspiele gelten (<see cref="Verbandsprofil.Wirksam"/>).</summary>
    private Verband WirksamerVerband(Staffel staffel) => Verbandsprofil.Wirksam(GewaehlterVerband, NachVereinswuenschen(staffel));

    private IReadOnlyList<MannschaftsKostenart> OhneKostenarten(Staffel staffel) =>
        NachVereinswuenschen(staffel) ? Verbandsprofil.OhneBeiVereinswuenschen() : Verbandsprofil.Unberuecksichtigt(GewaehlterVerband);

    /// <summary>Die Einteilung des Verfahrens „zusammen/im Wechsel mit“ oder des gewählten Verbands, mit der Wechselregel der Staffel.</summary>
    private Stufeneinteilung VerbandsEinteilung(Staffel staffel) =>
        ((NachVereinswuenschen(staffel) ? Verbandsprofil.EinteilungNachVereinswuenschen() : Verbandsprofil.Einteilung(GewaehlterVerband)) with { Wechsel = Stufeneinteilung.FuerStaffel(staffel).Wechsel }).Vervollstaendigt();

    /// <summary>
    /// Übernimmt einen Punkt der Einrichtung (Original: „Ja“ bzw. OK im jeweiligen Dialog). <paramref name="vorschlag"/> ist
    /// nur beim Punkt „Rundenplanung“ gesetzt.
    /// </summary>
    private async Task<bool> SchrittUebernehmenAsync(Plansitzung s, Einrichtungsschritt schritt, Rundenvorschlag vorschlag)
    {
        if (!ReferenceEquals(s, sitzung))
        {
            return false;
        }

        if (schritt.Seite is DatenDialogViewModel seite)
        {
            if (!seite.Bestaetigen() || !await UebernehmenAsync(s, seite.Bearbeitung))
            {
                return false;
            }

            KopfAktualisieren(s);
        }
        else if (vorschlag != Rundenvorschlag.Keiner)
        {
            if (schritt.Auswahl == 0 && !await RundeUebernehmenAsync(s, vorschlag))
            {
                return false;
            }
        }
        else if (schritt.Auswahl == 1)
        {
            // Befund #34: nur für diese Sitzung, die gespeicherten Einstellungen bleiben erhalten.
            s.StandardoptionenFuerDieseSitzung();
            (int tage, bool wochenende, int pause) = Verbandsprofil.Abstaende(WirksamerVerband(s.Staffel));
            s.AbstaendeFuerDieseSitzung(tage, wochenende, pause);
            s.KostenartenWeglassenFuerDieseSitzung(OhneKostenarten(s.Staffel));
        }

        NachAenderung(s);
        optionenAnsicht?.Laden();
        return true;
    }

    private async Task<bool> RundeUebernehmenAsync(Plansitzung s, Rundenvorschlag vorschlag)
    {
        try
        {
            s.RundeUebernehmen(vorschlag);
            return true;
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            await oberflaeche.MeldenAsync(Rundentitel, fehler.Message);
            return false;
        }
    }

    private Task EinrichtungAbschliessen()
    {
        Einrichtung = null;
        ArbeitsbereichEinrichten();
        normal?.EinrichtungBeendet();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Nach dem Öffnen einer normalen Runde liegt vorne die Ansicht „Terminwünsche“, damit man die Meldungen der Vereine
    /// gleich sieht. Im Kompaktmodus bleibt es bei der Ansicht „Kompaktspieltage“.
    /// </summary>
    private void ArbeitsbereichEinrichten()
    {
        if (sitzung is null || KompaktAktiv || Laeuft)
        {
            return;
        }

        gewaehlterPlan = null;
        TerminwuenscheOeffnen();
    }

    /// <summary>Schreibt die bearbeiteten Daten (<c>.modifications</c> bzw. Plandatei) und übernimmt sie in die Sitzung.</summary>
    /// <param name="s">Die Sitzung.</param>
    /// <param name="bearbeitung">Die Arbeitskopie.</param>
    /// <returns><c>true</c> bei Erfolg; sonst wurde eine Meldung angezeigt.</returns>
    private async Task<bool> UebernehmenAsync(Plansitzung s, Datenbearbeitung bearbeitung)
    {
        try
        {
            s.DatenUebernehmen(bearbeitung);
            return true;
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            await oberflaeche.MeldenAsync("Spielplandaten", "Die Änderungen konnten nicht gespeichert werden:" + Environment.NewLine + fehler.Message);
            return false;
        }
    }

    private void Starten()
    {
        if (sitzung is not Plansitzung s)
        {
            return;
        }

        // Ohne mindestens zwei Mannschaften gibt es keine Spiele; die Generierung liefe ins Leere (Kosten 0, kein Plan).
        if (s.Staffel.Mannschaften.Count < 2)
        {
            _ = oberflaeche.MeldenAsync(
                "Generierung starten",
                "Die Staffel enthält weniger als zwei Mannschaften. Bitte zuerst unter „Spielplandaten“ die Mannschaften eintragen.");
            return;
        }

        // Gestartet wird immer mit einem leeren Plan (wie im Original).
        IReadOnlyList<Spiel>? ausgangsplan = null;
        laufenderStand = null;
        dienst.Pausiert = false;
        dienst.Automodus = Automodus;
        Anzeige.Zuruecksetzen("erster Plan wird gesucht …");
        Verlauf.Zuruecksetzen();
        gewaehlterPlan = null;
        dienst.Starten(s.Staffel, s.Optionen, ausgangsplan);
        Laeuft = true;

        // Erst mit Laeuft: Ist die Schranke schon da (Neustart ohne Änderung, oder aus dem Gedächtnis), bekommt der neue Lauf ihre
        // Grenzen sofort und HiGHS sucht einen anderen Plan mit denselben Werten. Vorher sah HighsEinspielen keinen laufenden
        // Automodus, und der Neustart lief ohne HiGHS (Peter, 08.11.2026).
        BeimStartEinspielen();
        PlanAnzeigeAktualisieren();
        Pausiert = false;
        BefehleAktualisieren();
        AnsichtenAktualisieren(PlanQuellenArt.LaufendeGenerierung);
        VerfahrensansichtZeigen();
    }

    /// <summary>Hauptknopf: startet eine neue Generierung bzw. hält die laufende an und setzt sie fort.</summary>
    private async Task GenerierungUmschaltenAsync()
    {
        if (KompaktRechnet)
        {
            await KompaktPauseUmschaltenAsync();
        }
        else if (KompaktAktiv && !Laeuft)
        {
            await KompaktPlanenAsync();
        }
        else if (Laeuft)
        {
            PauseUmschalten();
        }
        else
        {
            await StartenAsync();
        }
    }

    /// <summary>Startet eine neue Generierung; ein noch nicht gesicherter Plan wird vorher gesichert (oder es wird gefragt).</summary>
    private async Task StartenAsync()
    {
        if (!await PlanSichernAsync("Eine neue Generierung startet."))
        {
            return;
        }

        Starten();
    }

    /// <summary>Umschalter: Wählen eines Verfahrens; das Abwählen des gewählten stellt nur die Anzeige wieder her.</summary>
    private void VerfahrenUmschalten(bool gewaehlt, bool auto)
    {
        if (gewaehlt)
        {
            VerfahrenWaehlen(auto);
        }
        else
        {
            OnPropertyChanged(auto ? nameof(AutomodusGewaehlt) : nameof(KostenoptimierungGewaehlt));
        }
    }

    /// <summary>
    /// Wahl des Verfahrens: vor dem Start wird das Verfahren nur gewählt (gestartet wird mit dem Startknopf); während
    /// der Generierung wird zu ihm gewechselt, und die Suche setzt beim bisher besten Plan fort (auch aus der Pause heraus).
    /// </summary>
    private void VerfahrenWaehlen(bool auto)
    {
        bool wechsel = Automodus != auto;
        Automodus = auto;
        if (!Laeuft || !wechsel)
        {
            return;
        }

        if (sitzung is Plansitzung s)
        {
            dienst.Automodus = auto;
            dienst.DatenAendern(s.Staffel, s.Optionen);
            HighsEinspielen();
            Anzeige.KostenAngepasst();
            dienst.Pausiert = false;
            Pausiert = false;
            VerfahrensansichtZeigen();
        }
    }

    /// <summary>
    /// Zum Verfahren passende Ansicht zeigen (vorher öffnen, falls nötig): im Automodus die Qualitätsansicht, in der der
    /// Staffelleiter lenkt, bei der Kostenoptimierung die Kostenansicht.
    /// </summary>
    private void VerfahrensansichtZeigen()
    {
        if (!ZeigtArbeitsbereich)
        {
            return;
        }

        if (Automodus)
        {
            AnsichtZeigen(() => new QualitaetAnsichtViewModel(this, NaechsteId()));
        }
        else
        {
            AnsichtZeigen(() => new KostenAnsichtViewModel(this, NaechsteId()));
        }
    }

    private void VerfahrenGeaendert()
    {
        OnPropertyChanged(nameof(GenerierungText));
        OnPropertyChanged(nameof(VerfahrenErklaerung));
        OnPropertyChanged(nameof(VerfahrenHinweis));
        OnPropertyChanged(nameof(KostenoptimierungGewaehlt));
        OnPropertyChanged(nameof(AutomodusGewaehlt));
        KostenoptimierungCommand.NotifyCanExecuteChanged();
        AutomodusCommand.NotifyCanExecuteChanged();
    }

    private void GenerierungGeaendert()
    {
        // Solange gerechnet wird (nicht in der Pause), geht der Rechner nicht in den Energiesparmodus.
        bool rechnet = (Laeuft && !Pausiert) || (KompaktRechnet && !KompaktPausiert);
        if (rechnet != wachGehalten)
        {
            wachGehalten = rechnet;
            oberflaeche.WachHalten(rechnet);
        }

        VerfahrenGeaendert();
        OnPropertyChanged(nameof(GenerierungText));
        OnPropertyChanged(nameof(ZeigtPause));
        OnPropertyChanged(nameof(ZeigtStart));
        OnPropertyChanged(nameof(ZeigtFortsetzen));
        OnPropertyChanged(nameof(ZeigtStopp));
        PlanLoeschenAktualisieren();
        PlanLoeschenAktualisieren();
    }

    private void KopfAktualisieren(Plansitzung s)
    {
        string name = string.IsNullOrWhiteSpace(s.Staffel.Name) ? Path.GetFileNameWithoutExtension(s.Pfad) : s.Staffel.Name;
        Titel = $"{UeberViewModel.Programm} – {name}";
        Staffelname = name;
        string art = s.IstClickTtDatei ? "click-TT-Datei" : "Eigene Plandatei";
        Staffelinfo = string.Create(Deutsch, $"{art} · {s.Staffel.Mannschaften.Count} Mannschaften · {Path.GetFileName(s.Pfad)}");
        Rundentext = RundentextVon(s.Optionen.Rundenplanung);
    }

    private IReadOnlyList<ZuletztGeoeffnet> Zuletztlesen()
    {
        try
        {
            return Zuletztliste.Laden(eigeneBasis);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void ZuletztMerken(Plansitzung s)
    {
        try
        {
            Zuletzt = Zeilen(Zuletztliste.Hinzufuegen(eigeneBasis, new ZuletztGeoeffnet(Path.GetFullPath(s.Pfad), s.Staffel.Name, DateTime.Now)));
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            // Die Liste ist nur eine Bequemlichkeit; ohne sie geht es weiter.
        }
    }

    private void ZuletztEntfernen(string? pfad)
    {
        if (string.IsNullOrEmpty(pfad))
        {
            return;
        }

        try
        {
            Zuletzt = Zeilen(Zuletztliste.Entfernen(eigeneBasis, pfad));
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            _ = oberflaeche.MeldenAsync("Zuletzt geöffnet", "Die Liste konnte nicht gespeichert werden:" + Environment.NewLine + fehler.Message);
        }
    }

    private async Task ZuletztOeffnenAsync(string? pfad)
    {
        if (pfad is not null)
        {
            await StaffelOeffnenAsync(pfad);
        }
    }

    /// <summary>
    /// Sichert den aktuellen Plan, bevor er durch einen Neustart oder das Schließen verloren ginge: Gibt es noch keinen
    /// gesicherten Plan, wird er gesichert und eine Meldung gezeigt; sonst wird gefragt, ob der gesicherte ersetzt werden
    /// soll, mit beiden Plänen im Vergleich. Über einen Plan wird nur einmal entschieden; ist er schon gesichert, geschieht
    /// nichts. Während der Frage ruht die Generierung.
    /// </summary>
    /// <param name="anlass">Was geschieht, z. B. „Die Staffel wird geschlossen.“.</param>
    /// <returns><c>false</c>, wenn der Anwender abbricht (der Neustart bzw. das Schließen unterbleibt).</returns>
    private async Task<bool> PlanSichernAsync(string anlass)
    {
        // Im normalen Modus behält der normale Modus den besten Plan selbst – ohne Rückfrage, die ein Klassenleiter nicht kennt.
        if (IstNormal && normal is not null && await normal.LaufSichernAsync())
        {
            return true;
        }

        if (sitzung is not Plansitzung s || laufenderStand is not Planstand aktuell || ReferenceEquals(aktuell.Spiele, sicherungEntschieden))
        {
            return true;
        }

        using IDisposable? pause = dienst.Laeuft ? dienst.Anhalten() : null;
        GemerkterPlanEintrag? eintrag = s.GesicherterPlan();
        Planstand? gesichert = eintrag is null ? null : GemerktenStandLaden(s, eintrag);
        if (eintrag is null || gesichert is null)
        {
            if (!await SichernAsync(s, aktuell))
            {
                return false;
            }

            await oberflaeche.MeldenAsync(
                "Plan gesichert",
                $"{anlass} Der aktuelle Plan wurde deshalb als „{Plansitzung.GesicherterPlanName}“ gesichert. Sie finden ihn unter „Start mit“ und in der Planauswahl der Ansichten.");
            return true;
        }

        if (gesichert.Spiele.SequenceEqual(aktuell.Spiele))
        {
            sicherungEntschieden = aktuell.Spiele;
            return true;
        }

        // Dieselben Begegnungen an denselben Tagen (nur anders gespeichert oder sortiert): nichts zu vergleichen (Peter, 13.10.2026).
        if (GleicheBegegnungen(aktuell.Spiele, gesichert.Spiele))
        {
            sicherungEntschieden = aktuell.Spiele;
            await oberflaeche.MeldenAsync("Plan sichern", $"{anlass} Der aktuelle Plan ist mit dem gesicherten identisch; es ist nichts zu sichern.");
            return true;
        }

        Planvergleich vergleich = KompaktAktiv
            ? KompaktVergleich(s, anlass, aktuell.Spiele, gesichert.Spiele, eintrag.Geaendert)
            : new Planvergleich(anlass, aktuell.Bewertung, gesichert.Bewertung, Einteilung, eintrag.Geaendert);
        switch (await oberflaeche.SicherungAbfragenAsync(vergleich))
        {
            case Sicherungswahl.Ueberschreiben:
                return await SichernAsync(s, aktuell);
            case Sicherungswahl.Behalten:
                sicherungEntschieden = aktuell.Spiele;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Schreibt den gesicherten Plan; bei einem Fehler wird gefragt, ob trotzdem fortgefahren werden soll.</summary>
    private async Task<bool> SichernAsync(Plansitzung s, Planstand aktuell)
    {
        try
        {
            GemerkterPlanEintrag eintrag = s.PlanSichern(aktuell.Spiele);
            gemerkteStaende.Remove(eintrag.Pfad);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            return await oberflaeche.FragenAsync("Plan sichern", $"Der Plan konnte nicht gesichert werden:{Environment.NewLine}{fehler.Message}{Environment.NewLine}Trotzdem fortfahren? Der Plan geht dann verloren.");
        }

        sicherungEntschieden = aktuell.Spiele;
        QuellenNeuAufbauen();
        return true;
    }

    private void PauseUmschalten()
    {
        dienst.Pausiert = !dienst.Pausiert;
        Pausiert = dienst.Pausiert;
    }

    private void Stoppen()
    {
        if (KompaktRechnet)
        {
            KompaktStoppen();
            return;
        }

        andererPlanAbbruch?.Cancel();
        dienst.Stoppen();
        Anzeige.Anhalten();
        leitstandAnsicht?.Uebernehmen(Optimierungsstand.Leer);
        Laeuft = false;
        Pausiert = false;
        PlanAnzeigeAktualisieren();
    }

    private async Task PlanMerkenAsync()
    {
        if (sitzung is not Plansitzung s || laufenderStand is not Planstand stand)
        {
            return;
        }

        string vorschlag = "Plan " + DateTime.Now.ToString("yyyy-MM-dd HH-mm", CultureInfo.InvariantCulture);
        string? name = await oberflaeche.TextEingebenAsync("Plan merken", "Name des Plans:", vorschlag);
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        try
        {
            s.PlanMerken(name.Trim(), stand.Spiele);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            await oberflaeche.MeldenAsync("Plan merken", fehler.Message);
            return;
        }

        QuellenNeuAufbauen();
    }

    /// <summary>Exportiert den aktuell angezeigten Plan als CSV für den click-TT-Import.</summary>
    private Task CsvExportierenAsync() => ExportQuelle() is PlanQuelle quelle ? CsvExportierenAsync(quelle) : Task.CompletedTask;

    /// <summary>Exportiert einen Plan als CSV für den click-TT-Import (mit Rückfrage bei harten Fehlern).</summary>
    /// <param name="quelle">Der Plan.</param>
    /// <returns>Erledigt nach dem Export (oder Abbruch).</returns>
    private async Task CsvExportierenAsync(PlanQuelle quelle)
    {
        if (sitzung is not Plansitzung s || PlanFuer(quelle) is not Planstand stand)
        {
            return;
        }

        // Kompaktspieltage finden nicht an den Heimterminen der Heimmannschaft statt; die normale Prüfung hielte fast jedes
        // Spiel für ungültig. Dort gelten stattdessen die Hinweise der Kompaktauswertung (wie in der Ansicht).
        Kompaktauswertung? kompakt = KompaktAktiv
            ? Kompaktplanung.SpieleAuswerten(s.Staffel, s.DatenBearbeiten(), s.Optionen.Rundenplanung, DateOnly.FromDateTime(DateTime.Today), stand.Spiele)
            : null;
        (string kopf, IReadOnlyList<string> befunde) = kompakt is not null
            ? ("Der Kompaktplan hat Hinweise:", KompaktExportHinweise(kompakt))
            : ("Der Plan hat harte Fehler:", s.HarteFehler(stand.Spiele));
        if (befunde.Count > 0)
        {
            string frage = kopf + Environment.NewLine + string.Join(Environment.NewLine, befunde)
                + Environment.NewLine + Environment.NewLine + "Trotzdem exportieren?";
            if (!await oberflaeche.FragenAsync("CSV exportieren", frage))
            {
                return;
            }
        }

        string? pfad = await oberflaeche.DateiSpeichernAsync("CSV für click-TT exportieren", s.Staffel.Name + ".csv", new Dateifilter("CSV-Dateien", ["*.csv"]));
        if (pfad is null)
        {
            return;
        }

        try
        {
            if (kompakt is not null)
            {
                s.KompaktCsvExportieren(pfad, stand.Spiele, kompakt.Spieltage);
            }
            else
            {
                s.CsvExportieren(pfad, stand.Spiele);
            }
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            await oberflaeche.MeldenAsync("CSV exportieren", fehler.Message);
        }
    }

    private Task DruckenAsync() => DruckenAsync(null);

    /// <summary>Druckt einen Plan als PDF (Auswahl wie im Original); <paramref name="zuerst"/> steht in der Auswahl vorn.</summary>
    /// <param name="zuerst">Der vorgeschlagene Plan, oder <c>null</c>.</param>
    /// <returns>Erledigt nach dem Druck (oder Abbruch).</returns>
    private async Task DruckenAsync(PlanQuelle? zuerst)
    {
        if (sitzung is not Plansitzung s)
        {
            return;
        }

        List<PlanQuelle> quellen = [.. Planquellen.Where(q => PlanFuer(q) is not null).OrderBy(q => q == zuerst ? 0 : 1)];
        DruckauswahlViewModel auswahl = KompaktAktiv ? KompaktDruckauswahl() : new DruckauswahlViewModel(quellen);
        if (!await oberflaeche.DruckauswahlAsync(auswahl) || !auswahl.IstGueltig)
        {
            return;
        }

        string? pfad = await oberflaeche.DateiSpeichernAsync("Drucken: PDF-Datei speichern", s.Staffel.Name + ".pdf", new Dateifilter("PDF-Dateien", ["*.pdf"]));
        if (pfad is null)
        {
            return;
        }

        try
        {
            Druckdokument dokument = DruckdokumentErstellen(auswahl);
            await oberflaeche.PdfErzeugenAsync(pfad, dokument, auswahl.Querformat ? Seitenformat.A4Quer : Seitenformat.A4Hoch);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            await oberflaeche.MeldenAsync("Drucken", fehler.Message);
            return;
        }

        await oberflaeche.DateiAnzeigenAsync(pfad);
    }

    private void TerminwuenscheOeffnen()
    {
        if (terminwunschAnsicht is null)
        {
            terminwunschAnsicht = new TerminwunschAnsichtViewModel(this);
            terminwunschAnsicht.Zoom.Prozent = startzoom;
            fabrik.AnsichtHinzufuegen(terminwunschAnsicht);
        }
        else
        {
            fabrik.SetActiveDockable(terminwunschAnsicht);
        }
    }

    private void VerlaufOeffnen()
    {
        if (verlaufAnsicht is null)
        {
            verlaufAnsicht = new VerlaufAnsichtViewModel(this);
            fabrik.AnsichtHinzufuegen(verlaufAnsicht);
        }
        else
        {
            fabrik.SetActiveDockable(verlaufAnsicht);
        }
    }

    private void LeitstandOeffnen()
    {
        if (leitstandAnsicht is null)
        {
            leitstandAnsicht = new LeitstandAnsichtViewModel(this);
            leitstandAnsicht.Uebernehmen(Laeuft ? dienst.Stand() : Optimierungsstand.Leer);
            leitstandAnsicht.HighsZeigen(highsFortschritt);
            fabrik.AnsichtHinzufuegen(leitstandAnsicht);
        }
        else
        {
            fabrik.SetActiveDockable(leitstandAnsicht);
        }
    }

    private void NachbartermineOeffnen()
    {
        if (nachbarterminAnsicht is null)
        {
            nachbarterminAnsicht = new NachbarterminAnsichtViewModel(this);
            nachbarterminAnsicht.Zoom.Prozent = startzoom;
            fabrik.AnsichtHinzufuegen(nachbarterminAnsicht);
        }
        else
        {
            fabrik.SetActiveDockable(nachbarterminAnsicht);
        }
    }

    private void EinstellungenOeffnen()
    {
        if (optionenAnsicht is null)
        {
            optionenAnsicht = new OptionenAnsichtViewModel(this);
            fabrik.AnsichtHinzufuegen(optionenAnsicht);
        }
        else
        {
            fabrik.SetActiveDockable(optionenAnsicht);
        }
    }

    /// <summary>
    /// Original <c>ToolButtonDataClick</c>: Generierung anhalten, Arbeitskopie bearbeiten, bei OK speichern und wie nach
    /// geänderten Optionen übernehmen (<c>DoOnAfterPlanChanged</c>).
    /// </summary>
    private async Task DatenBearbeitenAsync()
    {
        if (sitzung is not Plansitzung s)
        {
            return;
        }

        using (dienst.Anhalten())
        {
            Datenbearbeitung bearbeitung = s.DatenBearbeiten();
            IReadOnlyList<DatenSeiteViewModel> seiten = DatenDialogViewModel.AlleSeiten(bearbeitung, oberflaeche);
            var dialog = new DatenDialogViewModel(bearbeitung, seiten);
            if (!await oberflaeche.DatenBearbeitenAsync(dialog) || !await UebernehmenAsync(s, bearbeitung))
            {
                return;
            }

            KopfAktualisieren(s);
            NachAenderung(s);
            optionenAnsicht?.Laden();
        }
    }

    /// <summary>Nach geänderten Optionen oder Stammdaten: Generierung fortsetzen, Pläne neu bewerten, Ansichten aktualisieren.</summary>
    private void NachAenderung(Plansitzung s)
    {
        Rundentext = RundentextVon(s.Optionen.Rundenplanung);
        if (dienst.Laeuft)
        {
            dienst.DatenAendern(s.Staffel, s.Optionen);
            HighsEinspielen();
            Anzeige.KostenAngepasst();
        }

        clickTtStand = null;
        gemerkteStaende.Clear();
        if (laufenderStand is Planstand laufend)
        {
            laufenderStand = new Planstand(laufend.Spiele, s.Bewerten(laufend.Spiele));
        }

        AlleAnsichtenAktualisieren();
        terminwunschAnsicht?.Laden();
        nachbarterminAnsicht?.Laden();
        KompaktAktualisieren();
    }

    private void AnsichtOeffnen(AnsichtViewModel ansicht)
    {
        ansicht.Zoom.Prozent = startzoom;
        ansichten.Add(ansicht);
        fabrik.AnsichtHinzufuegen(ansicht);
        ansicht.QuellenUebernehmen(Planquellen);
    }

    private Planstand? GemerktenStandLaden(Plansitzung s, GemerkterPlanEintrag eintrag)
    {
        if (gemerkteStaende.TryGetValue(eintrag.Pfad, out Planstand? stand))
        {
            return stand;
        }

        try
        {
            IReadOnlyList<Spiel> spiele = s.GemerktenPlanLaden(eintrag);
            stand = new Planstand(spiele, s.Bewerten(spiele));
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException or XmlException or FormatException or PlanDatenFormatException)
        {
            stand = null;
        }
        catch (ArgumentException)
        {
            // Ein gemerkter Plan einer anderen Staffel (veraltete Planquelle): nichts zeigen, nicht abbrechen.
            return null;
        }

        gemerkteStaende[eintrag.Pfad] = stand;
        return stand;
    }

    private void QuellenNeuAufbauen()
    {
        var neu = new List<PlanQuelle> { PlanQuelle.Laufend };
        if (sitzung is Plansitzung s)
        {
            if (s.Staffel.BestehenderSpielplan.Count > 0)
            {
                neu.Add(PlanQuelle.ClickTt);
            }

            if (s.GesicherterPlan() is GemerkterPlanEintrag gesichert)
            {
                neu.Add(PlanQuelle.Gesichert(gesichert));
            }

            neu.AddRange(s.GemerktePlaene().Select(PlanQuelle.Gemerkt));
        }

        Planquellen = neu;
        PlanLoeschenAktualisieren();
        KompaktGespeichertAufbauen();
        kompaktAnsicht?.Laden();
        foreach (AnsichtViewModel ansicht in ansichten)
        {
            ansicht.QuellenUebernehmen(neu);
        }

        AnsichtsbefehleAktualisieren();
    }

    /// <summary>Ausgangspläne für „Generierung starten“: leer, bester Plan der letzten Generierung, click-TT-Plan, gemerkte Pläne.</summary>
    private void PlanLoeschenAktualisieren()
    {
        OnPropertyChanged(nameof(ZeigtPlanLoeschen));
        PlanLoeschenCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Der aktuell angezeigte Plan: der Plan der aktiven Ansicht, sonst der Stand der Generierung, sonst der gewählte
    /// Plan; <c>null</c>, wenn es keinen gibt.
    /// </summary>
    private PlanQuelle? ExportQuelle()
    {
        if (sitzung is null || !ZeigtArbeitsbereich)
        {
            return null;
        }

        PlanQuelle? quelle = ((Layout.ActiveDockable as IDock)?.ActiveDockable as AnsichtViewModel)?.Quelle;
        quelle ??= AktuellerPlanQuelle;
        return quelle is not null && PlanFuer(quelle) is not null ? quelle : null;
    }

    /// <summary>Holt den Plan, den die Ansichten zeigen, und gibt ihn der Oberfläche neu an (Kopf, Plan merken/löschen).</summary>
    /// <remarks>Die Ansichten folgen immer dem aktuell angezeigten Plan (<see cref="AktuellerPlan"/>); eine Auswahl je Ansicht gibt es nicht.</remarks>
    private void PlanAnzeigeAktualisieren()
    {
        foreach (AnsichtViewModel ansicht in ansichten)
        {
            ansicht.QuellenUebernehmen(Planquellen);
        }

        PlanLoeschenAktualisieren();
    }

    private void AlleAnsichtenAktualisieren()
    {
        foreach (AnsichtViewModel ansicht in ansichten)
        {
            ansicht.Aktualisieren();
        }
    }

    private void AnsichtenAktualisieren(PlanQuellenArt art)
    {
        foreach (AnsichtViewModel ansicht in ansichten.Where(a => a.QuellenArt == art))
        {
            ansicht.Aktualisieren();
        }
    }

    private void BefehleAktualisieren()
    {
        PlanMerkenCommand.NotifyCanExecuteChanged();
        ExportAktualisieren();
        AnsichtsbefehleAktualisieren();
    }

    private void AnsichtsbefehleAktualisieren()
    {
        OnPropertyChanged(nameof(HatPlan));
        KostenansichtCommand.NotifyCanExecuteChanged();
        QualitaetsansichtCommand.NotifyCanExecuteChanged();
        ErgebnisCommand.NotifyCanExecuteChanged();
        MeldungsansichtCommand.NotifyCanExecuteChanged();
        TerminplanansichtCommand.NotifyCanExecuteChanged();
        DiagrammansichtCommand.NotifyCanExecuteChanged();
        TerminwunschansichtCommand.NotifyCanExecuteChanged();
        NachbarterminansichtCommand.NotifyCanExecuteChanged();
        KompaktspieltageCommand.NotifyCanExecuteChanged();
        LeitstandCommand.NotifyCanExecuteChanged();
        VerlaufCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Zeigt die Ansicht dieser Art: holt eine offene nach vorn oder öffnet sie neu.</summary>
    private void AnsichtZeigen<T>(Func<T> erzeugen)
        where T : AnsichtViewModel
    {
        if (ansichten.OfType<T>().FirstOrDefault() is T offen)
        {
            fabrik.SetActiveDockable(offen);
            if (offen.Owner is IDock dock)
            {
                fabrik.SetFocusedDockable(dock, offen);
            }

            return;
        }

        AnsichtOeffnen(erzeugen());
    }

    /// <summary>Verbesserter Plan (Hintergrund-Thread): dort bewerten, auf dem UI-Thread anzeigen.</summary>
    private void BeiVerbesserung(object? sender, Optimierungsstand stand)
    {
        Plansitzung? s = Volatile.Read(ref sitzung);
        if (s is null || stand.Spiele.Count == 0)
        {
            return;
        }

        var neu = new Planstand(stand.Spiele, s.Bewerten(stand.Spiele));
        oberflaeche.AufOberflaeche(() =>
        {
            if (!ReferenceEquals(s, sitzung) || !Laeuft)
            {
                return;
            }

            bool erster = laufenderStand is null;
            laufenderStand = neu;
            Anzeige.Uebernehmen(neu.Bewertung, Einteilung);
            if (erster)
            {
                PlanAnzeigeAktualisieren();
            }

            BefehleAktualisieren();
            AnsichtenAktualisieren(PlanQuellenArt.LaufendeGenerierung);
        });
    }

    /// <summary>Statuszeile im Takt (Timer-Thread): Stand holen, auf dem UI-Thread anzeigen.</summary>
    private void StatusAbfragen()
    {
        if (!dienst.Laeuft)
        {
            return;
        }

        Optimierungsstand stand = dienst.Stand();
        Exception? fehler = dienst.Fehler;
        string text = fehler is null ? Statustext(stand) : "Generierung abgebrochen: " + fehler.Message;
        oberflaeche.AufOberflaeche(() =>
        {
            if (Laeuft)
            {
                Statuszeile = text;
                Anzeige.Uebernehmen(stand);
                Anzeige.HighsZeigen(HighsanzeigeBilden(stand));
                Verlauf.Hinzufuegen(stand);
                leitstandAnsicht?.Uebernehmen(stand);
            }
        });
        if (fehler is not null && !ReferenceEquals(fehler, Interlocked.Exchange(ref gemeldeterFehler, fehler)))
        {
            oberflaeche.AufOberflaeche(() => _ = AbbruchMeldenAsync(fehler));
        }
    }

    /// <summary>
    /// Ein Rechenthread der Generierung ist an einem unerwarteten Fehler gescheitert: protokollieren, den besten Plan als
    /// Notfallsicherung ablegen und den Anwender einmal informieren.
    /// </summary>
    private async Task AbbruchMeldenAsync(Exception fehler)
    {
        string? protokoll;
        try
        {
            protokoll = Fehlerprotokoll.Schreiben(eigeneBasis, fehler, "Generierung");
        }
        catch (Exception schreibfehler) when (schreibfehler is IOException or UnauthorizedAccessException)
        {
            protokoll = null;
        }

        string? gesichert = NotfallSichern();
        await oberflaeche.MeldenAsync("Generierung abgebrochen", Fehlerprotokoll.Meldung(fehler, gesichert, protokoll));
    }
}
