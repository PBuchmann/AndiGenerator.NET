// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Rendering;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Seite „Planung“ des normalen Modus: Jede Sekunde liest sie den besten Plan des Automodus und die Grenzen von HiGHS,
/// zeigt je Stufe die Kriterien, den nächsten Schritt und einen Rat in Sätzen; „Verbessern“ setzt ein Ziel (Grenze je
/// Kriterium), das der laufende Automodus sofort übernimmt.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    /// <summary>So viele Kriterien des Feinschliffs zeigt die Seite höchstens (dazu alle mit Ziel).</summary>
    public const int FeinschliffHoechstens = 8;

    /// <summary>So viele Gruppen von Einzelheiten zeigt das Feld rechts höchstens.</summary>
    public const int MeldungsgruppenHoechstens = 8;

    private static readonly TimeSpan AnsichtAbstand = TimeSpan.FromSeconds(3);

    private readonly Dictionary<string, Normalkriterium> zeilen = [];
    private readonly Dictionary<string, int> vorherWerte = [];
    private Timer? takt;
    private int imTakt;
    private Planstand? letzterStand;
    private Schrankenbericht? letzterBericht;
    private string letzteGrenzen = string.Empty;
    private Stand? auswertung;
    private (int Harte, int A, int B, int C)? besterRang;
    private TimeSpan zuletztBesser;
    private TimeSpan letzteAnsicht = TimeSpan.MinValue;
    private TimeSpan letztesDiagramm = TimeSpan.MinValue;
    private (Kostenkriterium Kriterium, int Wert, TimeSpan Zeit)? zielEntscheidung;
    private int phase = -1;
    private (Kostenkriterium Kriterium, int? Wert)? ausstehend;
    private IReadOnlyList<Normalschritt> schritte = [];
    private string laufzeit = string.Empty;
    private string ratTitel = string.Empty;
    private string ratText = string.Empty;
    private bool ratGut;
    private bool uebernehmenEmpfohlen;
    private string aenderungen = string.Empty;
    private Normalkriterium? gewaehlt;
    private string detailStand = string.Empty;
    private string detailAbwaegung = string.Empty;
    private IReadOnlyList<Meldungsgruppe> detailMeldungen = [];
    private Diagrammdaten? detailDiagramm;
    private IReadOnlyList<Diagrammteil> detailTeile = [];

    /// <summary>Holt die Stufe „Pflicht“.</summary>
    public Normalstufe Pflicht { get; }

    /// <summary>Holt die Stufe „Wünsche der Vereine“.</summary>
    public Normalstufe Wuensche { get; }

    /// <summary>Holt die Stufe „Feinschliff“.</summary>
    public Normalstufe Feinschliff { get; }

    /// <summary>Holt die drei Stufen in der Rangfolge.</summary>
    public IReadOnlyList<Normalstufe> Stufen { get; }

    /// <summary>Holt die Schritte der Planung (Leiste oben).</summary>
    public IReadOnlyList<Normalschritt> Schritte
    {
        get => schritte;
        private set => SetProperty(ref schritte, value);
    }

    /// <summary>Holt „läuft seit … · zuletzt besser vor …“.</summary>
    public string Laufzeit
    {
        get => laufzeit;
        private set => SetProperty(ref laufzeit, value);
    }

    /// <summary>Holt die Überschrift des Rats, z. B. „Pflicht ist bestmöglich – jetzt die Wünsche der Vereine“.</summary>
    public string RatTitel
    {
        get => ratTitel;
        private set => SetProperty(ref ratTitel, value);
    }

    /// <summary>Holt den Rat in Sätzen: was gerade geschieht und was der Klassenleiter tun kann.</summary>
    public string RatText
    {
        get => ratText;
        private set => SetProperty(ref ratText, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob der Stand gut ist (grüner Haken statt Sanduhr).</summary>
    public bool RatGut
    {
        get => ratGut;
        private set => SetProperty(ref ratGut, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob der Ratgeber empfiehlt, den Plan jetzt zu übernehmen.</summary>
    public bool UebernehmenEmpfohlen
    {
        get => uebernehmenEmpfohlen;
        private set => SetProperty(ref uebernehmenEmpfohlen, value);
    }

    /// <summary>Holt, was sich seit der letzten Entscheidung des Klassenleiters geändert hat (leer, wenn nichts).</summary>
    public string Aenderungen
    {
        get => aenderungen;
        private set
        {
            if (SetProperty(ref aenderungen, value))
            {
                OnPropertyChanged(nameof(HatAenderungen));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es <see cref="Aenderungen"/> gibt.</summary>
    public bool HatAenderungen => Aenderungen.Length > 0;

    /// <summary>Holt das gewählte Kriterium (Einzelheiten rechts), oder <c>null</c>.</summary>
    public Normalkriterium? Gewaehlt
    {
        get => gewaehlt;
        private set
        {
            Normalkriterium? bisher = gewaehlt;
            if (SetProperty(ref gewaehlt, value))
            {
                if (bisher is not null)
                {
                    bisher.IstGewaehlt = false;
                }

                if (value is not null)
                {
                    value.IstGewaehlt = true;
                }

                OnPropertyChanged(nameof(HatGewaehlt));
                OnPropertyChanged(nameof(DetailErklaerung));
                OnPropertyChanged(nameof(DetailLesehilfe));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob ein Kriterium gewählt ist.</summary>
    public bool HatGewaehlt => Gewaehlt is not null;

    /// <summary>Holt die Erklärung des gewählten Kriteriums.</summary>
    public string DetailErklaerung => Gewaehlt switch
    {
        { Kriterium: Kostenkriterium k } => Kriteriumserklaerung.Text(k),
        null => string.Empty,
        _ => Kriteriumserklaerung.OhneTermin,
    };

    /// <summary>Holt, wie das Diagramm des gewählten Kriteriums zu lesen ist.</summary>
    public string DetailLesehilfe => Gewaehlt?.Kriterium is Kostenkriterium k ? Kriteriumserklaerung.Lesehilfe(k) : string.Empty;

    /// <summary>Holt den Stand des gewählten Kriteriums in Sätzen (Verstöße, was bewiesen ist, Ziel).</summary>
    public string DetailStand
    {
        get => detailStand;
        private set => SetProperty(ref detailStand, value);
    }

    /// <summary>Holt, was es kosten würde, das gewählte Kriterium bestmöglich zu machen (nur Wünsche; leer, wenn unbekannt).</summary>
    public string DetailAbwaegung
    {
        get => detailAbwaegung;
        private set
        {
            if (SetProperty(ref detailAbwaegung, value))
            {
                OnPropertyChanged(nameof(HatDetailAbwaegung));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es eine <see cref="DetailAbwaegung"/> gibt.</summary>
    public bool HatDetailAbwaegung => DetailAbwaegung.Length > 0;

    /// <summary>Holt die betroffenen Spiele des gewählten Kriteriums, je Mannschaft.</summary>
    public IReadOnlyList<Meldungsgruppe> DetailMeldungen
    {
        get => detailMeldungen;
        private set
        {
            if (SetProperty(ref detailMeldungen, value))
            {
                OnPropertyChanged(nameof(HatDetailMeldungen));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es <see cref="DetailMeldungen"/> gibt.</summary>
    public bool HatDetailMeldungen => DetailMeldungen.Count > 0;

    /// <summary>Holt die Diagrammdaten des besten Plans für das Diagramm des gewählten Kriteriums.</summary>
    public Diagrammdaten? DetailDiagramm
    {
        get => detailDiagramm;
        private set
        {
            if (SetProperty(ref detailDiagramm, value))
            {
                OnPropertyChanged(nameof(HatDetailDiagramm));
            }
        }
    }

    /// <summary>Holt den Teil der Diagramme, der zum gewählten Kriterium passt.</summary>
    public IReadOnlyList<Diagrammteil> DetailTeile
    {
        get => detailTeile;
        private set
        {
            if (SetProperty(ref detailTeile, value))
            {
                OnPropertyChanged(nameof(HatDetailDiagramm));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es ein Diagramm zum gewählten Kriterium gibt.</summary>
    public bool HatDetailDiagramm => DetailDiagramm is not null && DetailTeile.Count > 0;

    private static bool Besser((int Harte, int A, int B, int C) a, (int Harte, int A, int B, int C) b) =>
        (a.Harte, a.A, a.B, a.C).CompareTo((b.Harte, b.A, b.B, b.C)) < 0;

    private static Stufe StufeVon(Qualitaetskriterium k) => k.Stufe[0] switch
    {
        'A' => Stufe.A,
        'B' => Stufe.B,
        _ => Stufe.C,
    };

    /// <summary>Die Änderungen seit der letzten Entscheidung, z. B. „Sperrtermine 6 → 3 · Heimkoppel 1 → 2“.</summary>
    private static string AenderungenText(IEnumerable<Normalkriterium> zeilen) => string.Join(" · ", zeilen
        .Where(z => z.Vorher is int v && v != z.Anzahl)
        .Select(z => string.Create(Deutsch, $"{z.Name} {z.Vorher} → {z.Anzahl}")));

    /// <summary>Die bewiesene Untergrenze eines Kriteriums: A und B allein für sich; C nur bei bestmöglichem A und B.</summary>
    private static int? Untergrenze(Schrankenbericht? bericht, Kostenkriterium x, Stufe stufe, Stand st)
    {
        if (bericht is null || bericht.Unbekannt?.Contains(x) == true || (stufe == Stufe.C && !st.BBest))
        {
            return null;
        }

        return bericht.Stufen.FirstOrDefault(s => s.Kriterium == x)?.Schranke;
    }

    private static void ZeileBewerten(Normalkriterium z, int n, int? unten, bool stufeBest, bool rechnet)
    {
        z.Untergrenze = Math.Min(n, unten ?? 0);
        (z.Urteil, z.Bestmoeglich) = (n, unten, stufeBest) switch
        {
            (0, _, _) => ("keine Verstöße", true),
            (_, int u, _) when n <= u => ("besser geht es nicht", true),
            (_, _, true) => ("ausgereizt – besser nur auf Kosten anderer", true),
            (_, > 0, _) => (string.Create(Deutsch, $"weniger als {unten} geht nicht"), false),
            (_, 0, _) => ("es geht vielleicht noch besser", false),
            _ => (rechnet && z.Stufe != Stufe.C ? "HiGHS rechnet …" : string.Empty, false),
        };
        z.KannVerbessern = n > 0 && !(unten is int g && n <= g) && z.Ziel is not 0 && (z.Ziel is not int zi || zi > (unten ?? 0)) && Stufeneinteilung.HatAnzahl(z.Kriterium!.Value);
        if (z.Ziel is not int ziel)
        {
            (z.ZielText, z.ZielErreicht) = (string.Empty, false);
            return;
        }

        string erreicht = n <= ziel ? "erreicht" : "noch offen";
        (z.ZielText, z.ZielErreicht) = (string.Create(Deutsch, $"Ziel höchstens {ziel} · {erreicht}"), n <= ziel);
    }

    private static string PflichtText(Stand st)
    {
        if (st.Harte > 0)
        {
            return Zahl(st.Harte, "Spiel", "Spiele") + " ohne gültigen Termin – wird zuerst behoben";
        }

        return StufenText(st.SummeA, st.ABest, st.UntenA, "Verstoß", "Verstöße", "alle Pflichtregeln eingehalten");
    }

    private static string WunschText(Stand st) =>
        StufenText(st.SummeB, st.BBest, st.ABest ? st.UntenB : null, "Wunsch offen", "Wünsche offen", "alle Wünsche erfüllt");

    private static string StufenText(int summe, bool best, int? unten, string einzahl, string mehrzahl, string keiner)
    {
        if (summe == 0)
        {
            return keiner;
        }

        string zahl = Zahl(summe, einzahl, mehrzahl);
        if (best)
        {
            return zahl + " – weniger geht nicht (bewiesen)";
        }

        return unten is int u ? $"{zahl} – mindestens {u} unvermeidbar (bewiesen)" : zahl + " – HiGHS rechnet, wie viele unvermeidbar sind";
    }

    private static List<Normalschritt> SchritteBilden(int phase) =>
    [
        new(1, "Erster Plan", phase > 0, phase == 0),
        new(2, "Pflicht", phase > 1, phase == 1),
        new(3, "Wünsche der Vereine", phase > 2, phase == 2),
        new(4, "Feinschliff", false, phase == 3),
    ];

    private static string PflichtRat(Stand st, bool still, TimeSpan ruhe)
    {
        string text = "Die Pflichtregeln gehen allem anderen vor. ";
        text += st.UntenA is int u
            ? $"Im besten Plan sind es {Zahl(st.SummeA, "Verstoß", "Verstöße")}; mindestens {u} lassen sich nicht vermeiden – das hat HiGHS bewiesen. "
            : $"Im besten Plan sind es {Zahl(st.SummeA, "Verstoß", "Verstöße")}; HiGHS rechnet noch aus, wie viele unvermeidbar sind. ";
        return text + (still ? $"Seit {Dauer(ruhe)} wurde nichts besser – der Plan ist spielbar, Sie können ihn übernehmen." : string.Empty);
    }

    private static string WunschRat(Stand st, bool still, TimeSpan ruhe)
    {
        string text = st.SummeA == 0 ? "Alle Pflichtregeln sind eingehalten. " : $"{Zahl(st.SummeA, "Pflichtverstoß lässt", "Pflichtverstöße lassen")} sich nicht vermeiden – das ist bewiesen. ";
        text += $"Jetzt geht es um die Wünsche der Vereine: noch {Zahl(st.SummeB, "Wunsch", "Wünsche")} offen";
        text += st.UntenB is int u ? $", mindestens {u} sind unvermeidbar. " : ". ";
        return text + (still ? $"Seit {Dauer(ruhe)} wurde nichts besser – Sie können den Plan übernehmen." : string.Empty);
    }

    /// <summary>Wertet einen Plan aus wie der Automodus: Summen je Stufe, Überschreitungen der Ziele, was bewiesen ist.</summary>
    private Stand Auswertung(Planbewertung bewertung, Schrankenbericht? bericht)
    {
        Stufeneinteilung einteilung = hauptfenster.Einteilung.Vervollstaendigt();
        IReadOnlyList<Qualitaetskriterium> kriterien = Planqualitaet.Kriterien(bewertung, einteilung);
        IReadOnlyDictionary<Kostenkriterium, int> grenzen = hauptfenster.Grenzen;
        int harte = kriterien.Where(k => k.Kriterium is null).Sum(k => k.Anzahl ?? 0);
        int Summe(char stufe) => kriterien.Where(k => k.Stufe[0] == stufe && k.Kriterium is not null).Sum(k => k.Anzahl ?? 0);
        int ueber = kriterien
            .Where(k => k.Kriterium is Kostenkriterium x && grenzen.ContainsKey(x))
            .Sum(k => Math.Max(0, (k.Anzahl ?? 0) - grenzen[k.Kriterium!.Value]));
        int a = Summe('A');
        int b = Summe('B');
        bool aBest = harte == 0 && (a == 0 || (bericht?.SchrankeA is int sa && a <= sa));
        bool bBest = aBest && (b == 0 || (bericht?.SchrankeB is int sb && b <= sb));
        return new Stand(kriterien, harte, a, b, Summe('C'), ueber, bericht?.SummeA?.Schranke, bericht?.SummeB?.Schranke, aBest, bBest, bericht);
    }

    private (int Harte, int A, int B, int C) Rang(Planbewertung bewertung)
    {
        Stand st = Auswertung(bewertung, null);
        return (st.Harte + st.Ueber, st.SummeA, st.SummeB, st.SummeC);
    }

    /// <summary>Übernimmt die laufende Generierung des Hauptfensters: Seite „Planung“, jede Sekunde ein Blick auf den Stand.</summary>
    private void Anmelden(bool neu)
    {
        if (neu)
        {
            letzterStand = null;
            letzterBericht = null;
            letzteGrenzen = string.Empty;
            auswertung = null;
            besterRang = null;
            zuletztBesser = TimeSpan.Zero;
            zielEntscheidung = null;
            vorherWerte.Clear();
            zeilen.Clear();
            Gewaehlt = null;
            foreach (Normalstufe stufe in Stufen)
            {
                stufe.Zeilen = [];
                stufe.Zusammenfassung = string.Empty;
                stufe.Bestmoeglich = false;
            }

            phase = -1;
            Schritte = SchritteBilden(0);
            Aenderungen = string.Empty;
            ergebnisQuelle = null;
            Terminplan = null;
            Diagramme = null;
            Reiter = 0;
            laufuhr.Restart();
        }
        else
        {
            laufuhr.Start();
        }

        laufSitzung = hauptfenster.Sitzung;
        beendet = false;
        angemeldet = true;
        hauptfenster.Oberflaeche.WachHalten(true);
        takt?.Dispose();
        takt = new Timer(_ => hauptfenster.Oberflaeche.AufOberflaeche(Takt), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        Seite = Normalseite.Planung;
        RatBilden(laufuhr.Elapsed);
        LaufGeaendert();
    }

    /// <summary>Gibt die Generierung frei (sie selbst hält der Aufrufer an, falls nötig).</summary>
    private void Abmelden()
    {
        takt?.Dispose();
        takt = null;
        laufuhr.Stop();
        if (angemeldet)
        {
            angemeldet = false;
            hauptfenster.Oberflaeche.WachHalten(false);
            LaufGeaendert();
        }
    }

    /// <summary>Jede Sekunde (auf der Oberfläche): neuen Stand auswerten, Rat und Ansichten nachziehen.</summary>
    private void Takt()
    {
        if (!angemeldet || Interlocked.Exchange(ref imTakt, 1) == 1)
        {
            return;
        }

        try
        {
            TaktAusfuehren();
        }
        finally
        {
            Volatile.Write(ref imTakt, 0);
        }
    }

    private void TaktAusfuehren()
    {
        // Andere Staffel geöffnet oder geschlossen: Die Planung gehört nicht mehr hierher (das Hauptfenster meldet sich gleich).
        if (!ReferenceEquals(hauptfenster.Sitzung, laufSitzung))
        {
            Abmelden();
            return;
        }

        if (!hauptfenster.Laeuft)
        {
            // Anderswo beendet (Expertenmodus): im normalen Modus das Ergebnis zeigen, sonst nur loslassen.
            if (hauptfenster.IstNormal)
            {
                _ = FertigAsync();
            }
            else
            {
                Abmelden();
            }

            return;
        }

        if (!hauptfenster.IstNormal)
        {
            return;
        }

        TimeSpan jetzt = laufuhr.Elapsed;
        Planstand? stand = hauptfenster.LaufenderStand;
        Schrankenbericht? bericht = hauptfenster.SchrankeHolen();
        string grenzen = Kriteriengrenzen.Text(hauptfenster.Grenzen);
        bool neuerStand = stand is not null && !ReferenceEquals(stand, letzterStand);
        if (stand is not null && (neuerStand || !ReferenceEquals(bericht, letzterBericht) || grenzen != letzteGrenzen))
        {
            letzterStand = stand;
            letzterBericht = bericht;
            letzteGrenzen = grenzen;
            Auswerten(stand, bericht, jetzt);
            DetailAktualisieren(neuerStand);
        }

        string besser = besterRang is null ? string.Empty : $" · zuletzt besser vor {Dauer(jetzt - zuletztBesser)}";
        Laufzeit = Pausiert ? $"angehalten nach {Dauer(jetzt)}" : $"läuft seit {Dauer(jetzt)}" + besser;
        RatBilden(jetzt);
        if (neuerStand)
        {
            PlanungsansichtNachziehen(erzwingen: false);
        }
    }

    /// <summary>Wertet den besten Plan aus: Zeilen je Stufe, Zusammenfassungen, Schritt.</summary>
    private void Auswerten(Planstand stand, Schrankenbericht? bericht, TimeSpan jetzt)
    {
        Stand st = Auswertung(stand.Bewertung, bericht);
        auswertung = st;
        var rang = (st.Harte + st.Ueber, st.SummeA, st.SummeB, st.SummeC);
        if (besterRang is null || Besser(rang, besterRang.Value))
        {
            besterRang = rang;
            zuletztBesser = jetzt;
        }

        // Ein eben gesetztes Ziel gilt schon, während es noch gespeichert wird.
        IReadOnlyDictionary<Kostenkriterium, int> grenzen = ausstehend is { } a
            ? Kriteriengrenzen.Mit(hauptfenster.Grenzen, a.Kriterium, a.Wert)
            : hauptfenster.Grenzen;
        var pflicht = new List<Normalkriterium>();
        var wuensche = new List<Normalkriterium>();
        var fein = new List<Normalkriterium>();
        if (st.Harte > 0)
        {
            Normalkriterium z = Zeile(null, "Spiele ohne gültigen Termin", Stufe.A);
            z.Anzahl = st.Harte;
            (z.Untergrenze, z.Urteil, z.Bestmoeglich, z.KannVerbessern, z.Ziel, z.ZielText) = (0, "wird zuerst behoben", false, false, null, string.Empty);
            pflicht.Add(z);
        }

        foreach (Qualitaetskriterium k in st.Kriterien)
        {
            if (k.Kriterium is not Kostenkriterium x || k.Anzahl is not int n)
            {
                continue;
            }

            Stufe stufe = StufeVon(k);
            int? ziel = grenzen.TryGetValue(x, out int g) ? g : null;
            if (stufe == Stufe.C && n == 0 && ziel is null)
            {
                continue;
            }

            Normalkriterium z = Zeile(x, k.Name, stufe);
            z.Anzahl = n;
            z.Ziel = ziel;
            ZeileBewerten(z, n, Untergrenze(bericht, x, stufe, st), stufe == Stufe.A ? st.ABest : stufe == Stufe.B && st.BBest, bericht is null);
            List<Normalkriterium> liste = stufe switch
            {
                Stufe.A => pflicht,
                Stufe.B => wuensche,
                _ => fein,
            };
            liste.Add(z);
        }

        // Im Feinschliff die größten Punkte, dazu alle mit Ziel.
        fein = [.. fein.Where(z => z.HatZiel).Concat(fein.Where(z => !z.HatZiel).OrderByDescending(z => z.Anzahl).Take(FeinschliffHoechstens))
            .OrderBy(z => st.Kriterien.ToList().FindIndex(q => q.Kriterium == z.Kriterium))];
        StufeSetzen(Pflicht, pflicht, PflichtText(st));
        StufeSetzen(Wuensche, wuensche, WunschText(st));
        StufeSetzen(Feinschliff, fein, string.Create(Deutsch, $"{Zahl(st.SummeC, "Schönheitsfehler", "Schönheitsfehler")}{(st.BBest ? " – wird jetzt geglättet" : " – kommt nach Pflicht und Wünschen")}"));
        Pflicht.Bestmoeglich = st.ABest;
        Wuensche.Bestmoeglich = st.BBest;
        Aenderungen = AenderungenText(pflicht.Concat(wuensche).Concat(fein));
        int neuePhase = (st.Harte > 0, st.ABest, st.BBest) switch
        {
            (true, _, _) => 0,
            (_, false, _) => 1,
            (_, _, false) => 2,
            _ => 3,
        };
        if (neuePhase != phase)
        {
            phase = neuePhase;
            Schritte = SchritteBilden(neuePhase);
        }
    }

    /// <summary>Setzt Zeilen und Zusammenfassung einer Stufe; die Liste nur neu, wenn sich die Kriterien ändern.</summary>
    private void StufeSetzen(Normalstufe stufe, List<Normalkriterium> liste, string zusammenfassung)
    {
        // Der Strich nur, wo sich seit der Entscheidung etwas geändert hat.
        foreach (Normalkriterium z in liste)
        {
            z.Vorher = vorherWerte.TryGetValue(z.Schluessel, out int v) && v != z.Anzahl ? v : null;
        }

        int maximum = Math.Max(1, liste.Select(z => Math.Max(z.Anzahl, z.Vorher ?? 0)).DefaultIfEmpty(0).Max());
        foreach (Normalkriterium z in liste)
        {
            z.Maximum = maximum;
        }

        if (!stufe.Zeilen.SequenceEqual(liste))
        {
            stufe.Zeilen = liste;
        }

        stufe.Zusammenfassung = zusammenfassung;
    }

    private Normalkriterium Zeile(Kostenkriterium? kriterium, string name, Stufe stufe)
    {
        string schluessel = kriterium?.ToString() ?? "OhneTermin";
        if (!zeilen.TryGetValue(schluessel, out Normalkriterium? z) || z.Stufe != stufe)
        {
            z = new Normalkriterium(kriterium, name, stufe, (Waehlen, Verbessern, ZielAufheben));
            zeilen[schluessel] = z;
        }

        return z;
    }

    /// <summary>Der Rat in Sätzen, je nach Schritt, Ziel und wie lange nichts mehr besser wurde.</summary>
    private void RatBilden(TimeSpan jetzt)
    {
        TimeSpan ruhe = jetzt - zuletztBesser;
        bool still = auswertung is not null && ruhe.TotalSeconds >= StillstandHinweisSekunden;
        (string Titel, string Text, bool Gut, bool Uebernehmen) rat = (auswertung, zielEntscheidung) switch
        {
            (_, _) when Pausiert => ("Angehalten", "Die Suche ruht. „Weiter“ setzt sie fort. Sie können den besten Plan auch jetzt übernehmen.", false, true),
            (null, _) => ("Ich suche einen ersten Plan", "Zuerst bekommt jedes Spiel einen gültigen Termin. Gleichzeitig rechnet HiGHS – ein mathematisches Verfahren – aus, wie gut ein Plan für diese Klasse höchstens werden kann.", false, false),
            ({ Harte: > 0 } st, _) => ("Ich suche einen ersten Plan", $"Noch {Zahl(st.Harte, "Spiel hat", "Spiele haben")} keinen gültigen Termin. Das dauert meist nur Sekunden.", false, false),
            (_, { } ziel) when ZielZeile(ziel.Kriterium) is { ZielErreicht: false } z && jetzt - ziel.Zeit > TimeSpan.FromSeconds(ZielWartenSekunden) =>
                ($"Ihr Ziel für {z.Name} ist noch nicht erreicht", $"Seit {Dauer(jetzt - ziel.Zeit)} versuche ich, {z.Name} auf höchstens {ziel.Wert} zu senken. Vielleicht geht das nicht, ohne anderes zu verschlechtern. Heben Sie das Ziel auf („Ziel aufheben“), oder warten Sie noch etwas.", false, false),
            (_, { } ziel) when ZielZeile(ziel.Kriterium) is { ZielErreicht: false } z =>
                ($"Ich arbeite an Ihrem Ziel: {z.Name} höchstens {ziel.Wert}", "Der senkrechte Strich in den Balken zeigt den Stand vor Ihrer Entscheidung – so sehen Sie, was sich dafür bei den anderen Kriterien ändert.", false, false),
            ({ ABest: false } st, _) => ("Jetzt kommt die Pflicht", PflichtRat(st, still, ruhe), false, still),
            ({ BBest: false } st, _) => ("Die Pflicht ist bestmöglich – jetzt die Wünsche der Vereine", WunschRat(st, still, ruhe), true, still),
            _ when still => ("Der Plan ist fertig", $"Pflicht und Wünsche sind bestmöglich, und seit {Dauer(ruhe)} wurde nichts mehr besser. Übernehmen Sie den Plan – oder wählen Sie ein Kriterium, das Ihnen besonders wichtig ist, und klicken Sie „Verbessern“.", true, true),
            _ => ("Pflicht und Wünsche sind bestmöglich", "Mehr geht dort nicht – das hat HiGHS bewiesen. Jetzt glätte ich den Feinschliff (Wechsel Heim/Auswärts, Abstände, Pausen). Sie können den Plan schon übernehmen.", true, true),
        };
        (RatTitel, RatText, RatGut, UebernehmenEmpfohlen) = rat;
    }

    private Normalkriterium? ZielZeile(Kostenkriterium k) => zeilen.GetValueOrDefault(k.ToString());

    /// <summary>Wählt ein Kriterium (oder hebt die Wahl auf) und zeigt seine Einzelheiten.</summary>
    private void Waehlen(Normalkriterium z)
    {
        Gewaehlt = ReferenceEquals(Gewaehlt, z) ? null : z;
        DetailAktualisieren(diagrammNeu: true);
    }

    /// <summary>
    /// „Verbessern“: ein engeres Ziel für das Kriterium (Grenze je Kriterium im Automodus). Ein Viertel weniger als jetzt, aber
    /// nicht unter das, was HiGHS als Untergrenze bewiesen hat; hat HiGHS einen Plan, in dem das Kriterium Vorrang hat, und ist
    /// der dort besser, nicht unter dessen Wert – der ist sicher erreichbar.
    /// </summary>
    private void Verbessern(Normalkriterium z)
    {
        if (z.Kriterium is not Kostenkriterium k || !z.KannVerbessern)
        {
            return;
        }

        int basis = Math.Min(z.Anzahl, z.Ziel ?? int.MaxValue);
        int unten = Untergrenze(letzterBericht, k, z.Stufe, auswertung ?? Stand.Leer) ?? 0;
        int ziel = basis - Math.Max(1, (int)Math.Ceiling(basis / 4.0));
        if (Vorrangwert(k) is int vorrang && vorrang < basis)
        {
            ziel = Math.Max(ziel, vorrang);
        }

        ziel = Math.Max(ziel, unten);
        if (ziel >= basis)
        {
            return;
        }

        ZielSetzen(z, k, ziel);
    }

    private void ZielAufheben(Normalkriterium z)
    {
        if (z.Kriterium is Kostenkriterium k)
        {
            ZielSetzen(z, k, null);
        }
    }

    /// <summary>Setzt oder löscht das Ziel; der Stand davor bleibt als Strich in den Balken stehen.</summary>
    private void ZielSetzen(Normalkriterium z, Kostenkriterium k, int? wert)
    {
        vorherWerte.Clear();
        foreach (Normalkriterium zeile in Stufen.SelectMany(s => s.Zeilen))
        {
            vorherWerte[zeile.Schluessel] = zeile.Anzahl;
        }

        zielEntscheidung = wert is int w ? (k, w, laufuhr.Elapsed) : null;
        ausstehend = (k, wert);
        z.Ziel = wert;
        if (letzterStand is { } stand)
        {
            Auswerten(stand, letzterBericht, laufuhr.Elapsed);
        }

        _ = GrenzeSetzenAsync(k, wert);
        RatBilden(laufuhr.Elapsed);
        DetailAktualisieren(diagrammNeu: false);
    }

    private async Task GrenzeSetzenAsync(Kostenkriterium k, int? wert)
    {
        try
        {
            await hauptfenster.GrenzeSetzenAsync(k, wert).ConfigureAwait(true);
        }
        finally
        {
            if (ausstehend is { } a && a.Kriterium == k && a.Wert == wert)
            {
                ausstehend = null;
            }

            letzteGrenzen = string.Empty;
        }
    }

    /// <summary>Die Verstöße des Kriteriums im Plan von HiGHS, in dem es Vorrang hat (nur Wünsche), sonst <c>null</c>.</summary>
    private int? Vorrangwert(Kostenkriterium k) => Vorrang(k)?.Anzahl;

    private (int Anzahl, string Name, IReadOnlyList<(string Name, int Vorher, int Nachher)> Folgen)? Vorrang(Kostenkriterium k)
    {
        if (auswertung is not { } st || hauptfenster.AlternativenHolen() is not { Count: > 0 } varianten
            || varianten.FirstOrDefault(v => v.Alternative.Kriterium == k) is not { Alternative: not null } paar)
        {
            return null;
        }

        IReadOnlyList<Qualitaetskriterium> dann = Planqualitaet.Kriterien(paar.Bewertung, hauptfenster.Einteilung.Vervollstaendigt());
        int nachher = dann.FirstOrDefault(q => q.Kriterium == k)?.Anzahl ?? 0;
        var folgen = new List<(string, int, int)>();
        foreach (Qualitaetskriterium q in st.Kriterien.Where(q => q.Kriterium is not null && q.Kriterium != k && q.Stufe[0] is 'A' or 'B'))
        {
            int vorher = q.Anzahl ?? 0;
            int neu = dann.FirstOrDefault(d => d.Kriterium == q.Kriterium)?.Anzahl ?? 0;
            if (neu != vorher)
            {
                folgen.Add((q.Name, vorher, neu));
            }
        }

        return (nachher, HauptfensterViewModel.Alternativname(paar.Alternative), folgen);
    }

    /// <summary>Das Feld rechts: Stand, Abwägung, betroffene Spiele und das passende Diagramm des gewählten Kriteriums.</summary>
    private void DetailAktualisieren(bool diagrammNeu)
    {
        if (Gewaehlt is not { } z || letzterStand is not { } stand)
        {
            DetailStand = string.Empty;
            DetailAbwaegung = string.Empty;
            DetailMeldungen = [];
            DetailDiagramm = null;
            DetailTeile = [];
            return;
        }

        DetailStand = DetailStandText(z);
        DetailAbwaegung = AbwaegungText(z);
        DetailMeldungen = [.. hauptfenster.Kriteriumsdetails(z.Kriterium is null, z.Kriterium, stand).Take(MeldungsgruppenHoechstens)];
        TimeSpan jetzt = laufuhr.Elapsed;
        if (z.Kriterium is not Kostenkriterium x || Kriteriumserklaerung.Diagramm(x) is not Diagrammteil teil)
        {
            DetailDiagramm = null;
            DetailTeile = [];
            return;
        }

        if (!diagrammNeu && DetailDiagramm is not null && jetzt - letztesDiagramm < AnsichtAbstand)
        {
            return;
        }

        letztesDiagramm = jetzt;
        Diagrammdaten? daten = hauptfenster.Diagramme(stand);
        bool passt = daten is not null && Diagrammzeichner.Teile(daten).Contains(teil);
        DetailDiagramm = passt ? daten : null;
        DetailTeile = passt ? [teil] : [];
    }

    /// <summary>Was es kosten würde, ein Wunsch-Kriterium bestmöglich zu machen (Plan von HiGHS mit Vorrang für es).</summary>
    private string AbwaegungText(Normalkriterium z)
    {
        if (z is not { Kriterium: Kostenkriterium k, Stufe: Stufe.B } || Vorrang(k) is not { } v || v.Anzahl >= z.Anzahl)
        {
            return string.Empty;
        }

        string folgen = v.Folgen.Count == 0
            ? "Bei Pflicht und Wünschen änderte sich sonst nichts."
            : "Dafür: " + string.Join(", ", v.Folgen.Select(f => string.Create(Deutsch, $"{f.Name} {f.Vorher} → {f.Nachher}"))) + ".";
        return string.Create(Deutsch, $"Hätte {z.Name} Vorrang, ginge es mit {v.Anzahl} statt {z.Anzahl}. ") + folgen;
    }

    private string DetailStandText(Normalkriterium z)
    {
        string text = z.Anzahl == 0
            ? "Im besten Plan gibt es keinen Verstoß."
            : $"Im besten Plan: {Zahl(z.Anzahl, "Verstoß", "Verstöße")}.";
        int? unten = z.Kriterium is Kostenkriterium k ? Untergrenze(letzterBericht, k, z.Stufe, auswertung ?? Stand.Leer) : null;
        if (z.Anzahl > 0 && unten is int u)
        {
            text += u > 0
                ? $" Weniger als {u} hat kein möglicher Plan – das hat HiGHS bewiesen."
                : " Rechnerisch ginge es bis 0 – ob das zusammen mit allem anderen klappt, ist offen.";
        }

        if (z.Bestmoeglich && z.Anzahl > 0 && !(unten is int g && z.Anzahl <= g))
        {
            text += " Die Stufe ist insgesamt bestmöglich: Weniger hier hieße mehr bei einem anderen Kriterium der Stufe.";
        }

        if (z.Ziel is int ziel)
        {
            text += z.ZielErreicht ? $" Ihr Ziel (höchstens {ziel}) ist erreicht." : $" Ihr Ziel: höchstens {ziel}.";
        }
        else if (z.KannVerbessern)
        {
            text += " Mit „Verbessern“ setzen Sie ein Ziel: Das Programm versucht dann, hier weniger Verstöße zu erreichen, und Sie sehen, was es an anderer Stelle kostet.";
        }

        return text;
    }

    /// <summary>Terminplan bzw. Diagramme während der Planung: der beste Plan bis jetzt (höchstens alle drei Sekunden neu).</summary>
    private void PlanungsansichtNachziehen(bool erzwingen)
    {
        if (!angemeldet || Reiter == 0 || letzterStand is null)
        {
            return;
        }

        TimeSpan jetzt = laufuhr.Elapsed;
        if (!erzwingen && jetzt - letzteAnsicht < AnsichtAbstand)
        {
            return;
        }

        letzteAnsicht = jetzt;
        AnsichtenZeigen(PlanQuelle.Laufend);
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
    /// <param name="Bericht">Der Bericht von HiGHS, oder <c>null</c>.</param>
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
        bool BBest,
        Schrankenbericht? Bericht)
    {
        /// <summary>Holt eine leere Auswertung (nichts bewiesen).</summary>
        public static Stand Leer { get; } = new([], 0, 0, 0, 0, 0, null, null, false, false, null);
    }
}
