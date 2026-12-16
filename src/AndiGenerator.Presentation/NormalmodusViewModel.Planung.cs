// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Rendering;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Seite „Rechnen“ des normalen Modus (Peter, 15.11.2026, nach der Messung und der Klickattrappe): HiGHS, dann mehrere
/// Läufe gleichzeitig; ihre Pläne sind Varianten, die beste wird übernommen. Danach geht es gleich zur Bewertung (Peter,
/// 23.11.2026: keine Variantentabelle und kein Weiterarbeiten mehr), wo sich die Kriterien der Diagramme nachoptimieren lassen.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    /// <summary>So viele Gruppen betroffener Spiele zeigt das Detail höchstens.</summary>
    public const int MeldungsgruppenHoechstens = 8;

    /// <summary>So viele Probleme des besten Plans zeigt die Seite „Rechnen“.</summary>
    private const int SichtbarePunkte = 6;

    private static readonly TimeSpan VariantenAbstand = TimeSpan.FromSeconds(2);

    /// <summary>So lange lohnt sich Weiterrechnen nach dem Start in jedem Fall.</summary>
    private static readonly TimeSpan LohntSichAnfangs = TimeSpan.FromSeconds(90);

    /// <summary>Wurde der Plan vor weniger als dieser Zeit besser, lohnt sich Weiterrechnen.</summary>
    private static readonly TimeSpan LohntSich = TimeSpan.FromSeconds(45);

    /// <summary>So lange ohne Verbesserung: Weiterrechnen bringt kaum noch etwas.</summary>
    private static readonly TimeSpan BringtKaumNoch = TimeSpan.FromMinutes(2);

    private readonly Dictionary<string, (TimeSpan Beginn, int? Von)> schrittbeginn = [];
    private Variantensuche? suche;
    private Timer? takt;
    private int imTakt;
    private Stufeneinteilung basisEinteilung = Stufeneinteilung.Normalmodus.Vervollstaendigt();
    private (int? A, int? B, string Einteilung) schranke = (null, null, string.Empty);
    private string sucheEinteilung = string.Empty;
    private TimeSpan? letzteVarianten;
    private IReadOnlyList<Normallauf> laeufe = [];
    private IReadOnlyList<Normallauf> highszeilen = [];
    private double fortschritt;
    private string fortschrittText = string.Empty;
    private string besterText = string.Empty;
    private IReadOnlyList<Normalpunkt> bestePunkte = [];
    private IReadOnlyList<Normaltacho> tachos = [];
    private IReadOnlyList<Normalschritt> fahrplan = [];
    private IReadOnlyList<string> gutGeloest = [];
    private string urteil = string.Empty;
    private bool urteilGut;
    private string weiterePunkte = string.Empty;
    private string empfehlung = string.Empty;
    private bool empfehlungFertig;
    private (int Harte, int A, int B, int C)? besterRang;
    private TimeSpan zuletztBesser;
    private IReadOnlyList<Normalvariante> varianten = [];
    private string laufzeit = string.Empty;
    private string highsText = string.Empty;

    /// <summary>Holt oder setzt die Zeiten der Suche (Standard: 5 Minuten; Tests und Bildschirmfotos: kürzer).</summary>
    public Variantenzeiten Zeiten { get; set; } = Variantenzeiten.Standard;

    /// <summary>Holt den Befehl „Gut genug – jetzt beenden“: Die Suche endet, der beste Plan wird übernommen und bewertet.</summary>
    public IAsyncRelayCommand? JetztBeendenCommand { get; private set; }

    /// <summary>Holt den Fortschritt der Suche in Prozent der geplanten Zeit.</summary>
    public double Fortschritt
    {
        get => fortschritt;
        private set => SetProperty(ref fortschritt, value);
    }

    /// <summary>Holt den Fortschritt in Worten, z. B. „Schritt 1 von 2 · 1:10 von etwa 5:00 min“.</summary>
    public string FortschrittText
    {
        get => fortschrittText;
        private set => SetProperty(ref fortschrittText, value);
    }

    /// <summary>Holt die Rechnungen von HiGHS (Schritt 1) mit ihrem Stand.</summary>
    public IReadOnlyList<Normallauf> Highszeilen
    {
        get => highszeilen;
        private set => SetProperty(ref highszeilen, value);
    }

    /// <summary>Holt, wie gut der beste Plan bis jetzt ist und wann er sich zuletzt verbessert hat (leer, solange keiner).</summary>
    public string BesterText
    {
        get => besterText;
        private set
        {
            if (SetProperty(ref besterText, value))
            {
                OnPropertyChanged(nameof(HatBesten));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es schon einen Plan gibt.</summary>
    public bool HatBesten => BesterText.Length > 0;

    /// <summary>Holt die konkreten Probleme des besten Plans bis jetzt, die Muss-Kriterien zuerst (höchstens sechs).</summary>
    public IReadOnlyList<Normalpunkt> BestePunkte
    {
        get => bestePunkte;
        private set
        {
            if (SetProperty(ref bestePunkte, value))
            {
                OnPropertyChanged(nameof(OhneProbleme));
            }
        }
    }

    /// <summary>Holt je Gewicht (Muss, Soll, Kann) einen Tacho: erfüllt in Prozent, mit bewiesener Bestmarke.</summary>
    public IReadOnlyList<Normaltacho> Tachos
    {
        get => tachos;
        private set => SetProperty(ref tachos, value);
    }

    /// <summary>Holt das Urteil über den besten Plan bis jetzt, z. B. „Sehr guter Plan“.</summary>
    public string Urteil
    {
        get => urteil;
        private set => SetProperty(ref urteil, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob das Urteil gut ist (grün).</summary>
    public bool UrteilGut
    {
        get => urteilGut;
        private set => SetProperty(ref urteilGut, value);
    }

    /// <summary>Holt, was am besten Plan bis jetzt gut gelöst ist.</summary>
    public IReadOnlyList<string> GutGeloest
    {
        get => gutGeloest;
        private set => SetProperty(ref gutGeloest, value);
    }

    /// <summary>Holt den Fahrplan, wie das Programm vorgeht (Muss, Soll, dann die Schritte der Kette; einer läuft gerade).</summary>
    public IReadOnlyList<Normalschritt> Fahrplan
    {
        get => fahrplan;
        private set => SetProperty(ref fahrplan, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob der beste Plan bis jetzt gar keine Probleme hat.</summary>
    public bool OhneProbleme => HatBesten && BestePunkte.Count == 0;

    /// <summary>Holt, was über die angezeigten Probleme hinaus noch offen ist, z. B. „und 240 Kann-Verstöße“ (leer, wenn nichts).</summary>
    public string WeiterePunkte
    {
        get => weiterePunkte;
        private set => SetProperty(ref weiterePunkte, value);
    }

    /// <summary>Holt die Empfehlung, ob sich Weiterrechnen lohnt (Peter, 17.11.2026: das will der Klassenleiter wissen).</summary>
    public string Empfehlung
    {
        get => empfehlung;
        private set => SetProperty(ref empfehlung, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob die Empfehlung lautet, dass Weiterrechnen kaum noch etwas bringt (dann grün).</summary>
    public bool EmpfehlungFertig
    {
        get => empfehlungFertig;
        private set => SetProperty(ref empfehlungFertig, value);
    }

    /// <summary>Holt die Läufe der Suche.</summary>
    public IReadOnlyList<Normallauf> Laeufe
    {
        get => laeufe;
        private set => SetProperty(ref laeufe, value);
    }

    /// <summary>Holt, was HiGHS bewiesen hat (oder dass es rechnet).</summary>
    public string HighsText
    {
        get => highsText;
        private set => SetProperty(ref highsText, value);
    }

    /// <summary>Holt die Laufzeit in Worten.</summary>
    public string Laufzeit
    {
        get => laufzeit;
        private set => SetProperty(ref laufzeit, value);
    }

    /// <summary>Holt die Varianten (die Pläne der Läufe; die empfohlene wird übernommen).</summary>
    public IReadOnlyList<Normalvariante> Varianten
    {
        get => varianten;
        private set
        {
            if (SetProperty(ref varianten, value))
            {
                OnPropertyChanged(nameof(HatVarianten));
                FertigCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es schon Varianten gibt.</summary>
    public bool HatVarianten => Varianten.Count > 0;

    /// <summary>
    /// Die Einteilung einer Staffel im normalen Modus: die gespeicherte, ohne sie die des normalen Modus mit dem Heim/Auswärts-Wechsel
    /// dort, wo ihn die Wechselregel der Klasse hinstellt (<see cref="Stufeneinteilung.FuerStaffel"/>).
    /// </summary>
    private static Stufeneinteilung Normaleinteilung(Staffel staffel) => Stufeneinteilung.FuerStaffel(staffel);

    private static bool Besser((int Harte, int A, int B, int C) a, (int Harte, int A, int B, int C) b) => a.CompareTo(b) < 0;

    private static Stufe StufeVon(Qualitaetskriterium k) => k.Stufe[0] switch
    {
        'A' => Stufe.A,
        'B' => Stufe.B,
        _ => Stufe.C,
    };

    /// <summary>Die Verstöße je Kriterium eines Plans (Anzahl, harte Fehler zusammen unter <c>null</c>).</summary>
    private static Dictionary<Kostenkriterium, int> Zaehlen(Planbewertung bewertung)
    {
        (double[] anzahl, _) = Stufeneinteilung.Anzahlen(bewertung);
        return Enum.GetValues<Kostenkriterium>().Where(Stufeneinteilung.HatAnzahl).ToDictionary(k => k, k => (int)Math.Round(anzahl[(int)k]));
    }

    private static int HarteFehler(Planbewertung b) => (int)Math.Round(b.NichtTerminiert + b.UngueltigeSpiele + b.SpieleAnSpielfreienTagen);

    private static string HighsFertigText(Suchstand st)
    {
        if (st.HighsSekunden.Length == 0)
        {
            return "Ohne HiGHS: Die Läufe suchen ohne bewiesene Untergrenzen.";
        }

        // Eine Untergrenze sagt nur, dass es nicht besser geht – nicht, dass sie erreichbar ist (Peter, 17.11.2026).
        string schwer = st.SchrankeA switch
        {
            int a and > 0 => string.Create(Deutsch, $"mindestens {Zahl(a, "Muss-Verstoß ist", "Muss-Verstöße sind")} unvermeidbar"),
            0 => "bei den Muss-Kriterien ist keine Untergrenze bekannt (bestenfalls 0)",
            _ => "die Muss-Kriterien sind noch nicht geprüft",
        };
        string mittel = st.SchrankeB switch
        {
            int b and > 0 => string.Create(Deutsch, $"mindestens {Zahl(b, "Soll-Verstoß bleibt", "Soll-Verstöße bleiben")}"),
            0 => "bei den Soll-Kriterien bestenfalls 0",
            _ => "die Soll-Kriterien sind noch nicht geprüft",
        };
        string tausch = st.Tausch.Count == 0
            ? string.Empty
            : $" {string.Join(", ", st.Tausch.Select(Planqualitaet.Name))} lassen sich nur gegen andere Soll-Kriterien tauschen.";
        return $"Fertig nach {st.HighsSekunden} s: {schwer}, {mittel}.{tausch}";
    }

    /// <summary>Lohnt sich Weiterrechnen? Nach den bewiesenen Grenzen und danach, wann der Plan zuletzt besser wurde.</summary>
    private static (string Text, bool Fertig) EmpfehlungBilden(Stand st, TimeSpan seitBesser, TimeSpan laufzeit, bool fertig)
    {
        if (st.Harte > 0)
        {
            return (string.Create(Deutsch, $"Noch nicht spielbar: {Zahl(st.Harte, "Spiel hat", "Spiele haben")} keinen gültigen Termin. Bitte weiterrechnen lassen."), false);
        }

        if (st.ABest && st.BBest)
        {
            return ("Besser geht es bei den Muss- und Soll-Kriterien nicht. Weiterrechnen verbessert höchstens noch Kann-Kriterien – Sie können den Plan übernehmen.", true);
        }

        if (fertig)
        {
            return ("Die Suche ist fertig. Sie können den Plan übernehmen.", true);
        }

        if (laufzeit < LohntSichAnfangs || seitBesser < LohntSich)
        {
            return ("Der Plan wird gerade noch besser – Weiterrechnen lohnt sich.", false);
        }

        if (seitBesser >= BringtKaumNoch)
        {
            return (string.Create(Deutsch, $"Seit {Dauer(seitBesser)} keine Verbesserung – Weiterrechnen bringt kaum noch etwas. Sie können den Plan übernehmen."), true);
        }

        return (string.Create(Deutsch, $"Verbesserungen werden seltener (zuletzt vor {Dauer(seitBesser)}). Etwas Weiterrechnen kann sich noch lohnen."), false);
    }

    /// <summary>Die konkreten Probleme eines Plans, die Muss-Kriterien zuerst (in der Reihenfolge der Einteilung).</summary>
    private static List<Normalpunkt> Punkte(Planbewertung bewertung, Stufeneinteilung einteilung)
    {
        var punkte = new List<Normalpunkt>();
        foreach (Qualitaetskriterium q in Planqualitaet.Kriterien(bewertung, einteilung))
        {
            int n = q.Anzahl ?? 0;
            if (n <= 0)
            {
                continue;
            }

            punkte.Add(q.Kriterium is Kostenkriterium k
                ? new Normalpunkt(Kriteriumserklaerung.Problem(k, n), StufeVon(q))
                : new Normalpunkt(string.Create(Deutsch, $"{n} × {q.Name}"), Stufe.A));
        }

        return punkte;
    }

    /// <summary>Die ersten Probleme in einer Zeile, z. B. „2 × Halle überbelegt · 3 × zwei Spiele in einer Woche“.</summary>
    private static string Kurzfassung(List<Normalpunkt> punkte, int hoechstens)
    {
        if (punkte.Count == 0)
        {
            return "keine Probleme";
        }

        string text = string.Join(" · ", punkte.Take(hoechstens).Select(p => p.Text));
        return punkte.Count > hoechstens ? text + " · …" : text;
    }

    /// <summary>Eine Rechnung von HiGHS als Zeile: was sie prüft und wie weit sie ist.</summary>
    private static Normallauf HighsZeile(Highsstand h)
    {
        string name = h.Kriterium is Kostenkriterium k ? $"{Planqualitaet.Name(k)} als Muss-Kriterium" : "übliche Gewichtung";
        if (h.Hoch is not null)
        {
            name = string.Join(" und ", Variantensuche.Hochstufbar.Select(Planqualitaet.Name)) + " als Muss-Kriterien";
        }

        string pflicht = h.SchrankeA is int a ? string.Create(Deutsch, $"Muss bestenfalls {a}") : string.Empty;
        string wuensche = h.SchrankeB is int b ? string.Create(Deutsch, $"Soll bestenfalls {b}") : string.Empty;
        string grenzen = string.Join(", ", new[] { pflicht, wuensche }.Where(t => t.Length > 0));
        string stand = h.Fertig ? "fertig" : h.Schritt;
        if (grenzen.Length > 0)
        {
            stand = h.Fertig ? $"fertig: {grenzen}" : $"{stand} · {grenzen}";
        }

        return new Normallauf(name, stand, 100 * h.Anteil, h.Fertig);
    }

    /// <summary>Name und Beschreibung eines Laufs für den Klassenleiter.</summary>
    private static (string Titel, string Untertitel) Benennen(Laufstand l, Suchstand st) => l.Art switch
    {
        Laufart.Basis => ("Ausgewogen", "Die übliche Gewichtung: Muss-Kriterien zuerst, dann Soll-, dann Kann-Kriterien"),
        Laufart.Tausch when st.Tausch.Count > 0 => (Kriteriumserklaerung.Weniger(st.Tausch[0]), $"{Planqualitaet.Name(st.Tausch[0])} zählt als Muss-Kriterium – auf Kosten anderer Soll-Kriterien"),
        Laufart.Weniger when l.Auftrag.Weniger is Kostenkriterium k => (Kriteriumserklaerung.Weniger(k), l.Schritte.Length > 0 ? $"In kleinen Schritten: {l.Schritte}" : "In kleinen Schritten, ohne Nachteil bei Muss- und Soll-Kriterien"),
        _ => ("Weiter gerechnet", string.Empty),
    };

    /// <summary>Die Auswertung eines Plans nach der Einteilung der Staffel (mit den Untergrenzen aus HiGHS).</summary>
    private Stand Auswertung(Planbewertung bewertung)
    {
        IReadOnlyList<Qualitaetskriterium> kriterien = Planqualitaet.Kriterien(bewertung, basisEinteilung);
        int harte = kriterien.Where(k => k.Kriterium is null).Sum(k => k.Anzahl ?? 0);
        int Summe(Stufe s) => kriterien.Where(k => k.Kriterium is not null && StufeVon(k) == s).Sum(k => k.Anzahl ?? 0);
        int a = Summe(Stufe.A);
        int b = Summe(Stufe.B);

        // Die Schranken von HiGHS gelten nur für die Einteilung, mit der gerechnet wurde (nicht nach dem Verschieben).
        (int? schrankeA, int? schrankeB) = schranke.Einteilung == basisEinteilung.Text() ? (schranke.A, schranke.B) : (null, null);
        bool aBest = harte == 0 && schrankeA is int ua && a <= ua;
        bool bBest = aBest && schrankeB is int ub && b <= ub;
        return new Stand(kriterien, harte, a, b, Summe(Stufe.C), 0, schrankeA, schrankeB, aBest, bBest);
    }

    /// <summary>Rang eines Plans nach der Einteilung der Staffel: harte Fehler, Pflicht, Wünsche, Feinschliff (kleiner ist besser).</summary>
    private (int Harte, int A, int B, int C) Rang(Planbewertung bewertung)
    {
        Stand st = Auswertung(bewertung);
        return (st.Harte, st.SummeA, st.SummeB, st.SummeC);
    }

    /// <summary>Der Plan, den „Fertig“ übernimmt: die empfohlene Variante (die beste bis jetzt).</summary>
    private IReadOnlyList<Spiel>? GewaehlterPlan() => Empfohlene()?.Plan;

    private Normalvariante? Empfohlene() => Varianten.FirstOrDefault(v => v.Empfohlen);

    private void PlanungsbefehleAnlegen()
    {
        JetztBeendenCommand = new AsyncRelayCommand(FertigAsync, () => suche is not null && HatVarianten);
    }

    /// <summary>Beginnt die Planung: die Suche nach Varianten, Seite „Rechnen“.</summary>
    /// <param name="s">Die Sitzung.</param>
    /// <param name="weiter">
    /// Von einem Plan aus bei einem Kriterium weniger versuchen (Peter, 29.11.2026: „verringern“ in der Bewertung), oder
    /// <c>null</c> für eine neue Planung. Was HiGHS schon bewiesen hat, bleibt dabei.
    /// </param>
    private void Anmelden(Plansitzung s, (IReadOnlyList<Spiel> Plan, Kostenkriterium Kriterium)? weiter = null)
    {
        SucheBeenden();
        SternBeenden();
        SaisonLeeren();
        if (weiter is null)
        {
            untenMitMuss.Clear();
            highsJeKriterium.Clear();
            highsBewertet.Clear();
            automatischVerschoben.Clear();
            highsAlleInA = null;
            alleInABewertet = null;
            schranke = (null, null, string.Empty);
        }

        VerschiebeMeldung = string.Empty;
        VerringernMeldung = string.Empty;
        AusgleichText = string.Empty;
        tauschKriterien = [];
        letzteKette = [];
        Varianten = [];
        Laeufe = [];
        Highszeilen = [];
        Fortschritt = 0;
        FortschrittText = string.Empty;
        BesterText = string.Empty;
        BestePunkte = [];
        Tachos = [];
        Fahrplan = [];
        schrittbeginn.Clear();
        GutGeloest = [];
        Urteil = string.Empty;
        UrteilGut = false;
        WeiterePunkte = string.Empty;
        Empfehlung = "Das Programm sucht den ersten Plan …";
        EmpfehlungFertig = false;
        besterRang = null;
        zuletztBesser = TimeSpan.Zero;
        LaengerVergessen();
        HighsText = weiter is null ? "HiGHS prüft, wie gut ein Plan bestenfalls werden kann …" : "HiGHS hat schon gerechnet.";
        letzteVarianten = null;

        // Verschobene Kriterien gelten bis zur nächsten Staffel, gespeichert werden sie nicht (Peter, 29.11.2026).
        basisEinteilung = eigeneEinteilung ?? Normaleinteilung(s.Staffel);
        ergebnisQuelle = null;
        Terminplan = null;
        Diagramme = null;
        Reiter = 0;
        laufSitzung = s;
        sucheEinteilung = basisEinteilung.Text();
        Staffel staffel = s.Staffel with { Kriterienstufen = sucheEinteilung, Kriteriengrenzen = Kriteriengrenzen.Text(eigeneGrenzen) };
        if (weiter is { } w)
        {
            bool gilt = schranke.Einteilung == sucheEinteilung;
            var auftrag = new Suchauftrag(basisEinteilung, eigeneGrenzen, null, w.Plan, gilt ? schranke.A : null, gilt ? schranke.B : null, VerringernDauer)
            {
                Ausgleich = true,
                Bevorzugt = [w.Kriterium],
            };
            suche = Variantensuche.Weiterrechnen(staffel, s.Optionen, auftrag, Zeiten, Laufart.Basis);
            VerringernMeldung = VerringernText(w.Kriterium);
        }
        else
        {
            suche = Variantensuche.Starten(staffel, s.Optionen, Zeiten, ausgleich: true);
        }

        laufuhr.Restart();
        beendet = false;
        angemeldet = true;
        hauptfenster.Oberflaeche.WachHalten(true);
        takt?.Dispose();
        takt = new Timer(_ => hauptfenster.Oberflaeche.AufOberflaeche(Takt), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        Seite = Normalseite.Planung;
        LaufGeaendert();
    }

    /// <summary>Beendet die Planung (eine laufende Suche endet).</summary>
    private void Abmelden()
    {
        takt?.Dispose();
        takt = null;
        laufuhr.Stop();
        SucheBeenden();
        if (angemeldet)
        {
            angemeldet = false;
            hauptfenster.Oberflaeche.WachHalten(false);
            LaufGeaendert();
        }
    }

    private void SucheBeenden()
    {
        if (suche is { } alt)
        {
            suche = null;
            _ = Task.Run(alt.Dispose, CancellationToken.None);
        }
    }

    /// <summary>Jede Sekunde (auf der Oberfläche): Stand der Suche auswerten.</summary>
    private void Takt()
    {
        if (!angemeldet || Interlocked.Exchange(ref imTakt, 1) == 1)
        {
            return;
        }

        try
        {
            if (!ReferenceEquals(hauptfenster.Sitzung, laufSitzung) || laufSitzung is not Plansitzung s)
            {
                Abmelden();
                return;
            }

            if (suche is not { } laufend)
            {
                return;
            }

            Suchstand st = laufend.Stand();
            SucheAuswerten(s, laufend, st);
        }
        finally
        {
            Volatile.Write(ref imTakt, 0);
        }
    }

    /// <summary>Die Suche nach Varianten: HiGHS, Läufe, Varianten (alle drei Sekunden neu).</summary>
    private void SucheAuswerten(Plansitzung s, Variantensuche laufend, Suchstand st)
    {
        TimeSpan jetzt = laufuhr.Elapsed;
        if (st.SchrankeA is not null || st.SchrankeB is not null)
        {
            Laufstand? basis = st.Laeufe.FirstOrDefault(l => l.Art == Laufart.Basis);
            schranke = (st.SchrankeA, st.SchrankeB, basis?.Auftrag.Einteilung.Text() ?? sucheEinteilung);
        }

        HighsText = st.Phase == 0
            ? "HiGHS prüft, wie gut ein Plan bestenfalls werden kann …"
            : HighsFertigText(st);
        string gesamt = Dauer(st.Gesamt);
        Laufzeit = st.Pausiert ? $"angehalten nach {Dauer(st.Zeit)}" : $"{Dauer(st.Zeit)} von etwa {gesamt}";
        Fortschritt = st.Gesamt > TimeSpan.Zero ? Math.Min(100, 100 * st.Zeit.TotalSeconds / st.Gesamt.TotalSeconds) : 0;
        string schrittText = st.Phase == 0 ? "Schritt 1 von 2: HiGHS prüft" : "Schritt 2 von 2: mehrere Suchen";
        FortschrittText = st.Pausiert ? $"angehalten · {schrittText}" : $"{schrittText} · {Dauer(st.Zeit)} von etwa {gesamt}";
        Highszeilen = [.. st.Highs.Select(HighsZeile)];
        KriterienwissenMerken(st);
        VerringernVerfolgen(st);
        bool fertig = st.Fertig;
        if (fertig || letzteVarianten is not TimeSpan zuletzt || jetzt - zuletzt >= VariantenAbstand)
        {
            letzteVarianten = jetzt;
            VariantenBilden(s, st);
        }

        VonAlleinVerlaengern(laufend, st);
        if (fertig)
        {
            suche = null;
            _ = Task.Run(laufend.Dispose, CancellationToken.None);
            Laufzeit = $"fertig nach {Dauer(st.Zeit)}";
            Fortschritt = 100;
            FortschrittText = $"fertig nach {Dauer(st.Zeit)}";
            LaufGeaendert();

            // Die Suche ist zu Ende: gleich zur Bewertung (Peter, 23.11.2026: keine Varianten, kein Weiterarbeiten).
            if (Varianten.Count > 0)
            {
                _ = FertigAsync();
            }
        }
    }

    /// <summary>Die Läufe und ihre Pläne als Varianten (mit Empfehlung und Tabelle).</summary>
    private void VariantenBilden(Plansitzung s, Suchstand st)
    {
        var liste = new List<Normalvariante>();
        var laufzeilen = new List<Normallauf>();
        foreach (Laufstand l in st.Laeufe)
        {
            (string titel, string untertitel) = Benennen(l, st);
            double anteil = l.Auftrag.Dauer > TimeSpan.Zero ? Math.Min(100, 100 * l.Zeit.TotalSeconds / l.Auftrag.Dauer.TotalSeconds) : 0;
            if (l.Plan.Count == 0)
            {
                laufzeilen.Add(new Normallauf(titel, "sucht den ersten Plan …", anteil, l.Fertig));
                continue;
            }

            Planbewertung b = s.Bewerten(l.Plan);
            string schritte = l.Schritte.Length > 0 ? $" · {l.Schritte}" : string.Empty;
            string laufstand = l.Auftrag.Weniger is Kostenkriterium k
                ? string.Create(Deutsch, $"{Planqualitaet.Name(k)} {Zaehlen(b)[k]}{schritte}")
                : Kurzfassung(Punkte(b, l.Auftrag.Einteilung), 2);
            laufzeilen.Add(new Normallauf(titel, laufstand, anteil, l.Fertig));
            liste.Add(new Normalvariante(titel, untertitel, l.Plan, b) { Einteilung = l.Auftrag.Einteilung });
        }

        Laeufe = laufzeilen;

        // Solange kein Lauf einen Plan hat: der Zwischenplan von HiGHS für die Einteilung der Staffel (so lässt sich früh beenden).
        // Nur ein vollständiger Plan: Zwischenpläne von HiGHS können Spiele ohne Termin haben.
        if (liste.Count == 0 && st.Highs.Count > 0 && st.Highs[0].Plan is { Count: > 0 } highsPlan
            && highsPlan.All(x => x.Zeitpunkt is not null) && s.Bewerten(highsPlan) is { } highsBewertung && HarteFehler(highsBewertung) == 0)
        {
            liste.Add(new Normalvariante("Ausgewogen", "Erster Plan von HiGHS – die Suche verbessert ihn noch", highsPlan, highsBewertung) { Einteilung = basisEinteilung });
        }

        if (liste.Count == 0)
        {
            return;
        }

        Normalvariante empfohlen = liste.OrderBy(v => Rang(v.Bewertung)).First();
        empfohlen.Empfohlen = true;
        Varianten = [empfohlen, .. liste.Where(v => !ReferenceEquals(v, empfohlen))];
        BesterBilden(empfohlen.Bewertung, empfohlen.Plan.Count, st);
        SaisonBilden(s, empfohlen.Plan, empfohlen.Bewertung, vergleichen: true);
        JetztBeendenCommand?.NotifyCanExecuteChanged();
        LaengerCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Wie gut der beste Plan bis jetzt ist (seine konkreten Probleme) und ob sich Weiterrechnen noch lohnt (Peter, 17.11.2026:
    /// das ist alles, was den Klassenleiter beim Rechnen interessiert).
    /// </summary>
    private void BesterBilden(Planbewertung bewertung, int spiele, Suchstand st)
    {
        TimeSpan jetzt = laufuhr.Elapsed;
        (int Harte, int A, int B, int C) rang = Rang(bewertung);
        if (besterRang is not { } bisher || Besser(rang, bisher))
        {
            besterRang = rang;
            zuletztBesser = jetzt;
        }

        List<Normalpunkt> punkte = Punkte(bewertung, basisEinteilung);
        BestePunkte = [.. punkte.Take(SichtbarePunkte)];
        int rest = punkte.Skip(SichtbarePunkte).Count();
        WeiterePunkte = rest == 0 ? string.Empty : string.Create(Deutsch, $"und {Zahl(rest, "weiteres Problem", "weitere Probleme")} (Einzelheiten nach dem Beenden)");
        BesterText = string.Create(Deutsch, $"Letzte Verbesserung vor {Dauer(jetzt - zuletztBesser)}");
        Stand stand = Auswertung(bewertung);
        (Empfehlung, EmpfehlungFertig) = EmpfehlungBilden(stand, jetzt - zuletztBesser, st.Zeit, st.Fertig);

        // Wie gut ist der Plan – nicht nur, was fehlt (Peter, 17.11.2026): Tachos, Urteil, was gut gelöst ist, Fahrplan. Woran das
        // Programm gerade arbeitet und was bewiesen ist, zeigen Fahrplan und Tachos gemeinsam (Peter, 23.11.2026).
        var lage = new Beweislage(stand.SummeA + stand.Harte, stand.UntenA, stand.SummeB, stand.ABest ? stand.UntenB : null, st.Phase > 0, st.Fertig);
        IReadOnlyList<Kettenschritt> kette = st.Laeufe.FirstOrDefault(l => l.Art == Laufart.Basis)?.Kette ?? [];
        letzteKette = kette;
        Fahrplan = Normalurteil.Fahrplan(lage, kette, (titel, wert) => SchrittMerken(titel, wert, jetzt));
        Tachos = Normalurteil.MitZustand(
            Normalurteil.Tachos(stand.Kriterien, StufeVon, bewertung, spiele, stand.Harte, stand.UntenA, stand.ABest ? stand.UntenB : null),
            Fahrplan,
            lage);
        bool schwerBest = stand.Harte == 0 && (stand.SummeA == 0 || stand.ABest);
        bool mittelBest = schwerBest && (stand.SummeB == 0 || stand.BBest);
        (Urteil, UrteilGut) = Normalurteil.Urteil(Tachos, stand.Harte, schwerBest, mittelBest);
        GutGeloest = Normalurteil.GutGeloest(stand.Kriterien, bewertung, spiele);
    }

    /// <summary>Merkt sich, wann ein Schritt des Fahrplans zu laufen begann und mit wie vielen Verstößen.</summary>
    private (string Seit, int? Von) SchrittMerken(string titel, int? wert, TimeSpan jetzt)
    {
        if (!schrittbeginn.TryGetValue(titel, out (TimeSpan Beginn, int? Von) beginn))
        {
            beginn = (jetzt, wert);
            schrittbeginn[titel] = beginn;
        }

        return (Dauer(jetzt - beginn.Beginn), beginn.Von);
    }

    /// <summary>Die Auswertung eines Plans.</summary>
    /// <param name="Kriterien">Die Kriterien mit ihren Verstößen.</param>
    /// <param name="Harte">Spiele ohne gültigen Termin.</param>
    /// <param name="SummeA">Verstöße der Pflicht.</param>
    /// <param name="SummeB">Offene Wünsche.</param>
    /// <param name="SummeC">Schönheitsfehler.</param>
    /// <param name="Ueber">Verstöße über den Zielen des Klassenleiters.</param>
    /// <param name="UntenA">Untergrenze der Pflicht (HiGHS), oder <c>null</c>.</param>
    /// <param name="UntenB">Untergrenze der Wünsche bei bestmöglicher Pflicht, oder <c>null</c>.</param>
    /// <param name="ABest">Ob die Pflicht bestmöglich ist (bewiesen).</param>
    /// <param name="BBest">Ob auch die Wünsche bestmöglich sind (bewiesen).</param>
    private sealed record Stand(
        IReadOnlyList<Qualitaetskriterium> Kriterien,
        int Harte,
        int SummeA,
        int SummeB,
        int SummeC,
        int Ueber,
        int? UntenA,
        int? UntenB,
        bool ABest,
        bool BBest);
}
