// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Engine.Turniere;
using AndiGenerator.Rendering;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Abwägen im Stern (Peter, 25.11.2026): Soll- und Kann-Kriterien wurden bisher nur innerhalb ihrer Kategorie verbessert. Der
/// Stern zeigt je Kriterium, wie weit es ohne Nachteil, mit kleinem und großem Preis und bestenfalls geht – jeder Punkt ist ein
/// gerechneter Plan, Muss bleibt immer geschützt. Ein Klick zeigt, was der Plan gewinnt und was er kostet; „Diesen Plan
/// nehmen“ übernimmt ihn. Gerechnet wird im Hintergrund, sobald die Bewertung erscheint.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    private static readonly int Stufenzahl = Enum.GetValues<Sternstufe>().Length;

    private readonly Dictionary<Kostenkriterium, Nachoptimierversuch> versuche = [];
    private readonly Dictionary<Kostenkriterium, int> untenMitMuss = [];
    private readonly List<IReadOnlyList<Spiel>> highsPlaene = [];
    private readonly Dictionary<Kostenkriterium, List<Sternpunkt>> sternPunkte = [];
    private readonly Dictionary<Kostenkriterium, int> sternErledigt = [];
    private readonly List<(string Text, IReadOnlyList<Spiel> Plan)> verlauf = [];
    private IReadOnlyList<Kostenkriterium> tauschKriterien = [];
    private IReadOnlyList<Kettenschritt> letzteKette = [];
    private IReadOnlyList<Kostenkriterium> sternAchsen = [];
    private Dictionary<Kostenkriterium, int> sternBasis = [];
    private Planbewertung? sternBasisBewertung;
    private IReadOnlyList<Spiel> sternPlan = [];
    private Sternsuche? sternSuche;
    private Sternbild? sternbild;
    private Sternpunkt? sternGewaehlt;
    private string sternStatus = string.Empty;
    private double sternAnteil;
    private string sternTitel = string.Empty;
    private string sternText = string.Empty;
    private string sternBegruendung = string.Empty;
    private string sternMeldung = string.Empty;
    private IReadOnlyList<Sternzeile> sternzeilen = [];
    private Diagrammdaten? sternVorherDaten;
    private Diagrammdaten? sternNachherDaten;
    private IReadOnlyList<Diagrammteil> sternTeile = [];
    private IReadOnlyList<string> erfuellteKriterien = [];
    private IReadOnlyList<Kriteriumskarte> kriteriumskarten = [];
    private IReadOnlyList<string> heldzeilen = [];
    private string heldtitel = string.Empty;
    private bool mussErfuellt;
    private int verlaufAktuell;
    private IReadOnlyList<Aenderungsstand> aenderungen = [];
    private IRelayCommand<Sternpunkt?>? sternWaehlenCommand;
    private IAsyncRelayCommand? sternNehmenCommand;
    private IRelayCommand? sternZurueckCommand;
    private IAsyncRelayCommand<Aenderungsstand?>? standZurueckCommand;

    /// <summary>Holt oder setzt die Zeitgrenze je Rechnung des Sterns (Tests: kürzer).</summary>
    public Laufzeitregel SternRegel { get; set; } = Sternsuche.Regel;

    /// <summary>Holt den Stern: Achsen, Punkte und den gewählten Punkt.</summary>
    public Sternbild? Sternbild
    {
        get => sternbild;
        private set => SetProperty(ref sternbild, value);
    }

    /// <summary>Holt, wie weit der Stern gerechnet ist („12 von 40 Rechnungen · 3 gleichzeitig“ oder „fertig“).</summary>
    public string SternStatus
    {
        get => sternStatus;
        private set => SetProperty(ref sternStatus, value);
    }

    /// <summary>Holt den gerechneten Anteil (0 bis 1).</summary>
    public double SternAnteil
    {
        get => sternAnteil;
        private set => SetProperty(ref sternAnteil, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob der Stern noch gerechnet wird.</summary>
    public bool SternRechnet => sternSuche is not null;

    /// <summary>Holt den gewählten Punkt, oder <c>null</c>.</summary>
    public Sternpunkt? SternGewaehlt
    {
        get => sternGewaehlt;
        private set
        {
            if (SetProperty(ref sternGewaehlt, value))
            {
                OnPropertyChanged(nameof(HatSternwahl));
                OnPropertyChanged(nameof(KeineSternwahl));
                SternNehmenCommand.NotifyCanExecuteChanged();
                SternZurueckCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob ein Punkt gewählt ist.</summary>
    public bool HatSternwahl => SternGewaehlt is not null;

    /// <summary>Holt einen Wert, der angibt, ob kein Punkt gewählt ist (dann steht dort, wie man den Stern liest).</summary>
    public bool KeineSternwahl => SternGewaehlt is null;

    /// <summary>Holt die Überschrift zum gewählten Punkt.</summary>
    public string SternTitel
    {
        get => sternTitel;
        private set => SetProperty(ref sternTitel, value);
    }

    /// <summary>Holt, was der gewählte Punkt gewinnt und kostet, in einem Satz.</summary>
    public string SternText
    {
        get => sternText;
        private set => SetProperty(ref sternText, value);
    }

    /// <summary>Holt die Begründung des Kriteriums im Plan jetzt (bewiesen, versucht, nur im Tausch, offen).</summary>
    public string SternBegruendung
    {
        get => sternBegruendung;
        private set => SetProperty(ref sternBegruendung, value);
    }

    /// <summary>Holt je Kriterium vorher und nachher zum gewählten Punkt.</summary>
    public IReadOnlyList<Sternzeile> Sternzeilen
    {
        get => sternzeilen;
        private set => SetProperty(ref sternzeilen, value);
    }

    /// <summary>Holt das Diagramm des Plans jetzt (zum Vergleich), oder <c>null</c>.</summary>
    public Diagrammdaten? SternVorherDaten
    {
        get => sternVorherDaten;
        private set => SetProperty(ref sternVorherDaten, value);
    }

    /// <summary>Holt das Diagramm des gewählten Plans, oder <c>null</c>.</summary>
    public Diagrammdaten? SternNachherDaten
    {
        get => sternNachherDaten;
        private set
        {
            if (SetProperty(ref sternNachherDaten, value))
            {
                OnPropertyChanged(nameof(HatSternDiagramm));
            }
        }
    }

    /// <summary>Holt den Teil der Diagramme, der zum Kriterium des Punkts gehört.</summary>
    public IReadOnlyList<Diagrammteil> SternTeile
    {
        get => sternTeile;
        private set => SetProperty(ref sternTeile, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob es zum gewählten Punkt ein Diagramm gibt.</summary>
    public bool HatSternDiagramm => SternNachherDaten is not null && SternTeile.Count > 0;

    /// <summary>Holt die Meldung nach dem Übernehmen eines Plans.</summary>
    public string SternMeldung
    {
        get => sternMeldung;
        private set
        {
            if (SetProperty(ref sternMeldung, value))
            {
                OnPropertyChanged(nameof(HatSternMeldung));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es eine Meldung gibt.</summary>
    public bool HatSternMeldung => SternMeldung.Length > 0;

    /// <summary>Holt die Liste „Ihre Änderungen“: der beste gefundene Plan und die übernommenen Vorschläge.</summary>
    public IReadOnlyList<Aenderungsstand> Aenderungen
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

    /// <summary>Holt einen Wert, der angibt, ob ein Vorschlag übernommen wurde (dann steht die Liste da).</summary>
    public bool HatAenderungen => Aenderungen.Count > 1;

    /// <summary>Holt einen Wert, der angibt, ob alle Muss-Kriterien erfüllt sind (grüner Streifen).</summary>
    public bool MussErfuellt
    {
        get => mussErfuellt;
        private set => SetProperty(ref mussErfuellt, value);
    }

    /// <summary>Holt, was der Plan ganz erfüllt (in Sätzen, z. B. „Alle Hallen passen“).</summary>
    public IReadOnlyList<string> ErfuellteKriterien
    {
        get => erfuellteKriterien;
        private set => SetProperty(ref erfuellteKriterien, value);
    }

    /// <summary>Holt die Überschrift, die den Plan anpreist (Peter, 26.11.2026).</summary>
    public string Heldtitel
    {
        get => heldtitel;
        private set => SetProperty(ref heldtitel, value);
    }

    /// <summary>Holt die drei Sätze zu Pflicht, Wünschen und Feinschliff, in Alltagsworten.</summary>
    public IReadOnlyList<string> Heldzeilen
    {
        get => heldzeilen;
        private set => SetProperty(ref heldzeilen, value);
    }

    /// <summary>Holt die Kriterien mit Verstößen für den Klassenleiter erklärt, mit dem, was noch ginge (Peter, 26.11.2026).</summary>
    public IReadOnlyList<Kriteriumskarte> Kriteriumskarten
    {
        get => kriteriumskarten;
        private set
        {
            if (SetProperty(ref kriteriumskarten, value))
            {
                OnPropertyChanged(nameof(Artkarte));
                OnPropertyChanged(nameof(HatArtkarte));
            }
        }
    }

    /// <summary>Holt den Befehl, der einen Punkt im Stern wählt (<c>null</c> = keinen).</summary>
    public IRelayCommand<Sternpunkt?> SternWaehlenCommand => sternWaehlenCommand ??= new RelayCommand<Sternpunkt?>(SternWaehlen);

    /// <summary>Holt den Befehl „Diesen Plan nehmen“.</summary>
    public IAsyncRelayCommand SternNehmenCommand => sternNehmenCommand ??= new AsyncRelayCommand(SternNehmenAsync, () => SternGewaehlt is not null);

    /// <summary>Holt den Befehl „Zurück zum Plan“ (kein Punkt gewählt).</summary>
    public IRelayCommand SternZurueckCommand => sternZurueckCommand ??= new RelayCommand(() => SternWaehlen(null), () => SternGewaehlt is not null);

    /// <summary>Holt den Befehl „Zu diesem Stand zurück“ (macht einen früheren Stand wieder zum aktuellen Plan).</summary>
    public IAsyncRelayCommand<Aenderungsstand?> StandZurueckCommand => standZurueckCommand ??= new AsyncRelayCommand<Aenderungsstand?>(StandZurueckAsync);

    private static string Stufentext(Sternstufe stufe) => stufe switch
    {
        Sternstufe.OhneNachteil => "ohne Nachteil",
        Sternstufe.KleinerPreis => "kleiner Preis",
        Sternstufe.GrosserPreis => "großer Preis",
        _ => "bestenfalls",
    };

    /// <summary>Was die Probleme einer Stufe sind, in Worten („1 × gemeinsame Auswärtsfahrt nicht erfüllt“).</summary>
    private static string Probleme(IEnumerable<Kostenkriterium> kriterien, IReadOnlyDictionary<Kostenkriterium, int> werte) =>
        string.Join(", ", kriterien.Where(k => werte.GetValueOrDefault(k) > 0).Select(k => Kriteriumserklaerung.Problem(k, werte[k])));

    /// <summary>Wie oft im Plan, im Schnitt je Mannschaft und wo am meisten (für Kriterien, die je Mannschaft zählen).</summary>
    private static (string Lage, string Beispiel) Lage(Planbewertung b, Kostenkriterium k, int n, int mannschaften)
    {
        string gesamt = Kriteriumserklaerung.Problem(k, n);
        if ((int)k >= (int)Kostenkriterium.VereinsinterneSpieleAmAnfang)
        {
            return (gesamt, string.Empty);
        }

        int[] jeMannschaft = [.. b.Mannschaften.Select((m, t) => b.Anzahl(t, (Domain.Optionen.MannschaftsKostenart)(int)k))];
        int hoechst = jeMannschaft.Max();
        if (hoechst <= 0)
        {
            return (gesamt, string.Empty);
        }

        int wo = Array.IndexOf(jeMannschaft, hoechst);
        double schnitt = (double)jeMannschaft.Sum() / mannschaften;
        string lage = schnitt >= 1.5
            ? string.Create(Deutsch, $"{gesamt} – im Schnitt {schnitt:0} je Mannschaft.")
            : string.Create(Deutsch, $"{gesamt} – bei {jeMannschaft.Count(x => x > 0)} von {mannschaften} Mannschaften.");
        return (lage, string.Create(Deutsch, $"Am meisten: {b.Mannschaften[wo].Name} ({hoechst}-mal)."));
    }

    /// <summary>Was die Suche über die Kriterien weiß: Untergrenzen „Muss + Kriterium“, Tausch und die Pläne von HiGHS.</summary>
    private void KriterienwissenMerken(Suchstand st)
    {
        highsPlaene.Clear();
        foreach (Highsstand h in st.Highs.Where(h => h.Kriterium is not null))
        {
            // Versuche, ein Kann-Kriterium hochzustufen, zählen für sich (Peter, 15.12.2026).
            if (h.Hoch is Stufe hoch)
            {
                if (h.Fertig && h.Plan.Count > 0)
                {
                    highsHoch[(h.Kriterium!.Value, hoch)] = h.Plan;
                }

                continue;
            }

            if (h.SchrankeA is int a)
            {
                untenMitMuss[h.Kriterium!.Value] = a;
            }

            if (h.Plan.Count > 0)
            {
                highsPlaene.Add(h.Plan);
                highsJeKriterium[h.Kriterium!.Value] = h.Plan;
            }
        }

        tauschKriterien = st.Tausch;
    }

    /// <summary>Beim Übernehmen: Was die Kette beim Rechnen versucht hat, zählt für die Begründung.</summary>
    private void ErgebniswissenUebernehmen()
    {
        versuche.Clear();
        foreach (Kettenschritt schritt in letzteKette.Where(x => x.Fertig && x.Start is not null))
        {
            versuche[schritt.Kriterium] = new Nachoptimierversuch(schritt.Start!.Value, schritt.Erreicht ?? schritt.Start.Value, BeimRechnen: true);
        }
    }

    /// <summary>Beginnt den Stern für den Plan der Bewertung (ein laufender endet).</summary>
    private void SternStarten(Plansitzung s, IReadOnlyList<Spiel> plan, Planbewertung bewertung)
    {
        SternBeenden();
        sternPlan = plan;
        sternBasisBewertung = bewertung;
        sternBasis = Zaehlen(bewertung);
        sternPunkte.Clear();
        sternErledigt.Clear();
        sternAchsen = [];
        SternWaehlen(null);
        Stand st = Auswertung(bewertung);
        MussErfuellt = st.Harte == 0 && st.SummeA == 0;
        ErfuellteKriterien = Normalurteil.GutGeloest(st.Kriterien, bewertung, plan.Count);
        HeldBauen(st);
        AenderungenBauen();
        SternAnteil = 0;
        Sternsuche? neu = Sternsuche.Starten(s.Staffel, s.Optionen, basisEinteilung, plan, [.. highsPlaene], SternRegel, [Sternstufe.KleinerPreis, Sternstufe.GrosserPreis]);
        sternSuche = neu;
        OnPropertyChanged(nameof(SternRechnet));
        SternAnteil = 0;
        SternbildBauen();
        if (neu is null)
        {
            SternStatus = "Auf diesem Rechner fehlt HiGHS – der Stern lässt sich nicht rechnen.";
            return;
        }

        SternStatus = "Der Stern wird gerechnet …";
        _ = SternVerfolgenAsync(neu, s);
    }

    /// <summary>Holt fertige Rechnungen ab, bis der Stern fertig ist oder ein neuer beginnt.</summary>
    private async Task SternVerfolgenAsync(Sternsuche suche, Plansitzung s)
    {
        try
        {
            while (ReferenceEquals(sternSuche, suche))
            {
                await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(true);
                if (!ReferenceEquals(sternSuche, suche) || !ReferenceEquals(hauptfenster.Sitzung, s))
                {
                    break;
                }

                bool fertig = suche.Fertig;
                IReadOnlyList<Sternrechnung> neu = suche.Abholen();
                foreach (Sternrechnung r in neu)
                {
                    SternAufnehmen(s, r);
                }

                int gesamt = suche.Gesamt;
                SternAnteil = gesamt > 0 ? Math.Min(1, (double)suche.Erledigt / gesamt) : 0;
                if (fertig)
                {
                    sternSuche = null;
                    OnPropertyChanged(nameof(SternRechnet));
                    SternAnteil = 1;
                    SternStatus = sternPunkte.Values.Sum(p => p.Count) == 0
                        ? "Fertig: Kein Kriterium lässt sich verbessern, ohne Muss zu verletzen."
                        : string.Create(Deutsch, $"Fertig · {suche.Erledigt} Rechnungen · jeder Punkt ist ein gerechneter Plan");
                    SternbildBauen();
                    break;
                }

                SternStatus = gesamt < 0
                    ? "Der Stern wird gerechnet …"
                    : string.Create(Deutsch, $"Wird gerechnet: {suche.Erledigt} von {gesamt} Rechnungen · {suche.Gleichzeitig} gleichzeitig");
                if (neu.Count > 0 || sternAchsen.Count == 0)
                {
                    SternbildBauen();
                }
            }
        }
        finally
        {
            _ = Task.Run(suche.Dispose, CancellationToken.None);
        }
    }

    /// <summary>
    /// Nimmt eine Rechnung auf: Die Bewertung entscheidet, ob der Plan das Kriterium wirklich verbessert und Muss schützt; „ohne
    /// Nachteil“ gilt nur, wenn auch kein anderes Kriterium schlechter wird (sonst „kleiner Preis“).
    /// </summary>
    private void SternAufnehmen(Plansitzung s, Sternrechnung r)
    {
        Kostenkriterium k = r.Kriterium;
        sternErledigt[k] = sternErledigt.GetValueOrDefault(k) + 1;
        if (!sternAchsen.Contains(k))
        {
            sternAchsen = [.. sternAchsen, k];
        }

        if (r.Plan.Count == 0 || sternBasisBewertung is not { } basisB)
        {
            return;
        }

        Planbewertung b = s.Bewerten(r.Plan);
        Dictionary<Kostenkriterium, int> werte = Zaehlen(b);
        Stand vor = Auswertung(basisB);
        Stand nach = Auswertung(b);
        bool mussGeschuetzt = nach.Harte <= vor.Harte && basisEinteilung.A.All(a => werte.GetValueOrDefault(a) <= sternBasis.GetValueOrDefault(a));
        if (!mussGeschuetzt || werte.GetValueOrDefault(k) >= sternBasis.GetValueOrDefault(k))
        {
            return;
        }

        bool ohneNachteil = basisEinteilung.B.Concat(basisEinteilung.C).All(j => j == k || werte.GetValueOrDefault(j) <= sternBasis.GetValueOrDefault(j));
        Sternstufe stufe = (r.Stufe, ohneNachteil) switch
        {
            (_, true) => Sternstufe.OhneNachteil,
            (Sternstufe.OhneNachteil, false) => Sternstufe.KleinerPreis,
            _ => r.Stufe,
        };
        if (!sternPunkte.TryGetValue(k, out List<Sternpunkt>? liste))
        {
            sternPunkte[k] = liste = [];
        }

        liste.Add(new Sternpunkt(k, stufe, werte, r.Plan));
    }

    /// <summary>Der Stern aus den Punkten bis jetzt: Achsen erst Soll, dann Kann (je in der Reihenfolge der Einteilung).</summary>
    private void SternbildBauen()
    {
        if (sternBasisBewertung is not { } basisB)
        {
            Sternbild = null;
            return;
        }

        // Soll-Kriterien, die irgendwo Verstöße haben (im Plan oder als Preis eines Punkts), und die Achsen des Sterns.
        var mitVerstoss = new HashSet<Kostenkriterium>(sternBasis.Where(e => e.Value > 0).Select(e => e.Key));
        mitVerstoss.UnionWith(sternPunkte.Values.SelectMany(l => l).SelectMany(p => p.Werte.Where(e => e.Value > 0).Select(e => e.Key)));

        // Kann-Kriterien mit Verstößen im Plan (das sind die Achsen, die der Stern rechnet – so steht er schon vor der ersten
        // Rechnung vollständig da) und die, die der Stern rechnet.
        List<Kostenkriterium> achsen =
        [
            .. basisEinteilung.B.Where(k => Stufeneinteilung.HatAnzahl(k) && (sternAchsen.Contains(k) || mitVerstoss.Contains(k))),
            .. basisEinteilung.C.Where(k => Stufeneinteilung.HatAnzahl(k) && (sternAchsen.Contains(k) || sternBasis.GetValueOrDefault(k) > 0)),
        ];
        Stand vor = Auswertung(basisB);
        bool laeuft = sternSuche is not null;
        Sternbild = new Sternbild(
            [
                .. achsen.Select(k =>
                {
                    List<Sternpunkt> punkte = sternPunkte.TryGetValue(k, out List<Sternpunkt>? l) ? l : [];

                    // Je Wert der Punkt mit der kleinsten Stufe (der günstigste), von der Achsenmitte nach außen.
                    List<Sternpunkt> gezeigt = [.. punkte.GroupBy(p => p.Wert).Select(g => g.OrderBy(p => p.Stufe).First()).OrderByDescending(p => p.Wert)];
                    return new Sternachsenbild(
                        k,
                        Planqualitaet.Name(k),
                        basisEinteilung.B.Contains(k) ? Stufe.B : Stufe.C,
                        sternBasis.GetValueOrDefault(k),
                        gezeigt,
                        laeuft && sternBasis.GetValueOrDefault(k) > 0 && sternErledigt.GetValueOrDefault(k) < Stufenzahl,
                        Achsenhinweis(k, vor));
                }),
            ],
            SternGewaehlt);
        KartenBauen(basisB, vor);
    }

    /// <summary>Preist den Plan an (Peter, 26.11.2026): der beste gefundene, mit dem, was bewiesen ist, in Alltagsworten.</summary>
    private void HeldBauen(Stand st)
    {
        if (st.Harte > 0)
        {
            Heldtitel = "Der Spielplan ist noch nicht spielbar";
            Heldzeilen = [string.Create(Deutsch, $"{st.Harte} Spiele haben keinen gültigen Termin – bitte im Terminplan prüfen.")];
            return;
        }

        Heldtitel = verlaufAktuell == 0
            ? "Ihr Spielplan ist fertig – der beste, den das Programm gefunden hat"
            : "Ihr Spielplan ist fertig – mit Ihren Änderungen";
        string pflicht = "Alle Pflichtregeln eingehalten – Hallen, Spieltage, Termine.";
        if (st.SummeA > 0)
        {
            string bewiesen = st.ABest ? " – das schafft kein Spielplan besser (geprüft)." : ".";
            pflicht = $"Pflichtregeln: {Probleme(basisEinteilung.A, sternBasis)}{bewiesen}";
        }

        string wuensche = "Alle Wünsche der Vereine erfüllt.";
        if (st.SummeB > 0)
        {
            string bewiesen = st.BBest ? " – weniger schafft kein Spielplan (geprüft)." : ".";
            wuensche = $"Wünsche der Vereine: {Probleme(basisEinteilung.B, sternBasis)} offen{bewiesen}";
        }

        Heldzeilen = [pflicht, wuensche, "Feinschliff – gleichmäßig verteilt, Heim und Auswärts im Wechsel – so gut, wie es in der Rechenzeit ging. Ein Klick auf eine Art unter den Tachos zeigt, wo sie vorkommt und ob noch etwas ginge."];
    }

    /// <summary>
    /// Die Kriterien für den Klassenleiter (Peter, 26.11.2026): Ziel, Erklärung, wie oft und wo am meisten, und was noch ginge –
    /// je Stufe der günstigste Plan, der das Kriterium verbessert, mit dem Preis in Worten.
    /// </summary>
    private void KartenBauen(Planbewertung basisB, Stand vor)
    {
        int mannschaften = Math.Max(1, basisB.Mannschaften.Count);
        bool laeuft = sternSuche is not null;
        List<Kostenkriterium> mitVerstoss =
        [
            .. basisEinteilung.A.Concat(basisEinteilung.B).Concat(basisEinteilung.C)
                .Where(k => Stufeneinteilung.HatAnzahl(k) && sternBasis.GetValueOrDefault(k) > 0)
                .Distinct(),
        ];
        Kriteriumskarten =
        [
            .. mitVerstoss.Select(k =>
            {
                int n = sternBasis.GetValueOrDefault(k);
                Stufe gewicht = basisEinteilung.StufeVon(k);
                (string lage, string beispiel) = Lage(basisB, k, n, mannschaften);
                List<Verbesserungsangebot> angebote = gewicht == Stufe.A ? [] : Angebote(k, n);
                string hinweis = gewicht switch
                {
                    Stufe.A => "Pflicht wird nie gegen etwas anderes getauscht.",
                    _ when angebote.Count > 0 => string.Empty,
                    _ when laeuft && sternBasis.GetValueOrDefault(k) > 0 && sternErledigt.GetValueOrDefault(k) < 2 => "Wird geprüft …",
                    Stufe.B when Achsenhinweis(k, vor) is { Length: > 0 } h => "Weniger geht nicht – " + h + ".",
                    _ => "Weniger ging nicht, ohne etwas Wichtigeres zu verschlechtern.",
                };
                return new Kriteriumskarte(k, gewicht, Kriteriumserklaerung.Ziel(k), Kriteriumserklaerung.Text(k), lage, beispiel, angebote, hinweis);
            }),
        ];
    }

    /// <summary>Je Stufe der günstigste Plan, der das Kriterium verbessert, mit dem Preis in Worten.</summary>
    private List<Verbesserungsangebot> Angebote(Kostenkriterium k, int n)
    {
        if (!sternPunkte.TryGetValue(k, out List<Sternpunkt>? punkte))
        {
            return [];
        }

        var liste = new List<Verbesserungsangebot>();
        int bisher = n;
        foreach (Sternpunkt p in punkte.OrderBy(p => p.Stufe).ThenBy(p => p.Wert))
        {
            // Je Stufe nur, wenn sie mehr bringt als die günstigere davor.
            if (p.Wert >= bisher)
            {
                continue;
            }

            bisher = p.Wert;
            string preis = Preis(p);

            // Kostet eine größere Verbesserung dasselbe, gilt nur sie.
            liste.RemoveAll(x => x.Preis == preis);
            liste.Add(new Verbesserungsangebot(string.Create(Deutsch, $"{n} → {p.Wert} – dafür {preis}"), p) { Preis = preis });
        }

        return liste;
    }

    /// <summary>Was ein Plan kostet, in Worten: die Kriterien, die schlechter werden (wichtige zuerst).</summary>
    private string Preis(Sternpunkt p)
    {
        List<string> teile =
        [
            .. p.Werte
                .Where(e => e.Key != p.Kriterium && e.Value > sternBasis.GetValueOrDefault(e.Key))
                .OrderBy(e => basisEinteilung.StufeVon(e.Key))
                .ThenByDescending(e => e.Value - sternBasis.GetValueOrDefault(e.Key))
                .Take(3)
                .Select(e => Kriteriumserklaerung.Problem(e.Key, e.Value - sternBasis.GetValueOrDefault(e.Key)) + " mehr"),
        ];
        return teile.Count == 0 ? "nichts anderes wird schlechter" : string.Join(", ", teile);
    }

    /// <summary>Was unter dem Namen einer Achse steht: die bewiesene Grenze eines Soll-Kriteriums, wenn HiGHS sie kennt.</summary>
    private string Achsenhinweis(Kostenkriterium k, Stand vor)
    {
        if (!basisEinteilung.B.Contains(k) || sternBasis.GetValueOrDefault(k) == 0 || !untenMitMuss.TryGetValue(k, out int mitMuss) || vor.Harte > 0)
        {
            return string.Empty;
        }

        int bestenfalls = Math.Max(0, mitMuss - vor.SummeA);
        return bestenfalls < sternBasis.GetValueOrDefault(k) ? string.Create(Deutsch, $"bewiesen bestenfalls {bestenfalls}") : "bewiesen bestmöglich";
    }

    /// <summary>Wählt einen Punkt: was er gewinnt und kostet, seine Begründung und das Diagramm vorher und nachher.</summary>
    private void SternWaehlen(Sternpunkt? p)
    {
        SternGewaehlt = p;
        if (Sternbild is { } bild)
        {
            Sternbild = bild with { Gewaehlt = p };
        }

        if (p is null || sternBasisBewertung is not { } basisB || hauptfenster.Sitzung is not Plansitzung s)
        {
            SternTitel = string.Empty;
            SternText = string.Empty;
            SternBegruendung = string.Empty;
            Sternzeilen = [];
            SternVorherDaten = null;
            SternNachherDaten = null;
            SternTeile = [];
            return;
        }

        Kostenkriterium k = p.Kriterium;
        int vorher = sternBasis.GetValueOrDefault(k);
        SternTitel = string.Create(Deutsch, $"Vorschlag: {Kriteriumserklaerung.Ziel(k)} – {vorher} → {p.Wert}");
        static int Summe(IEnumerable<Kostenkriterium> ks, IReadOnlyDictionary<Kostenkriterium, int> w) => ks.Sum(j => w.GetValueOrDefault(j));
        int sollVor = Summe(basisEinteilung.B, sternBasis);
        int sollNach = Summe(basisEinteilung.B, p.Werte);
        int kannVor = Summe(basisEinteilung.C.Where(j => j != k), sternBasis);
        int kannNach = Summe(basisEinteilung.C.Where(j => j != k), p.Werte);
        SternText = string.Create(
            Deutsch,
            $"Die Pflichtregeln bleiben, wie sie sind. Offene Wünsche der Vereine: {sollVor} → {sollNach}; übriger Feinschliff: {kannVor} → {kannNach} Verstöße ({Stufentext(p.Stufe)}).");

        Stand vor = Auswertung(basisB);
        Stufe gewicht = basisEinteilung.B.Contains(k) ? Stufe.B : Stufe.C;
        var lage = new Begruendungslage(vor.SummeA, vor.SummeB, vor.UntenA, vor.ABest ? vor.UntenB : null, untenMitMuss, tauschKriterien);
        SternBegruendung = "Im Plan jetzt: " + Kriteriumsbegruendung.Bilden(k, gewicht, vorher, lage, versuche.GetValueOrDefault(k)).Text;

        List<Kostenkriterium> zeilen =
        [
            .. basisEinteilung.A.Where(j => Stufeneinteilung.HatAnzahl(j) && (sternBasis.GetValueOrDefault(j) > 0 || p.Werte.GetValueOrDefault(j) > 0)),
            .. Sternbild?.Achsen.Select(a => a.Kriterium) ?? [],
        ];
        Sternzeilen =
        [
            .. zeilen.Distinct().Select(j =>
            {
                int v = sternBasis.GetValueOrDefault(j);
                int n = p.Werte.GetValueOrDefault(j);
                Stufe g = basisEinteilung.StufeVon(j);
                string unterschied = (g, n - v) switch
                {
                    (Stufe.A, <= 0) => "geschützt",
                    (_, 0) => "±0",
                    (_, > 0) => string.Create(Deutsch, $"+{n - v}"),
                    _ => string.Create(Deutsch, $"−{v - n}"),
                };
                return new Sternzeile(g, Kriteriumserklaerung.Ziel(j), v == n ? v.ToString(Deutsch) : string.Create(Deutsch, $"{v} → {n}"), unterschied, n < v, n > v, j == k);
            }),
        ];

        // Das Diagramm des Kriteriums vorher und nachher; das große Diagramm unten zeigt es für den Plan jetzt.
        if (Kriteriumserklaerung.Diagramm(k) is Diagrammteil teil)
        {
            SternTeile = [teil];
            SternVorherDaten = hauptfenster.Diagramme(new Planstand(sternPlan, basisB));
            SternNachherDaten = hauptfenster.Diagramme(new Planstand(p.Plan, s.Bewerten(p.Plan)));
            Diagramme?.Zeigen(teil);
        }
        else
        {
            SternTeile = [];
            SternVorherDaten = null;
            SternNachherDaten = null;
        }
    }

    /// <summary>Übernimmt den Plan des gewählten Punkts; danach rechnet der Stern von ihm aus neu.</summary>
    private async Task SternNehmenAsync()
    {
        if (SternGewaehlt is not { } p || hauptfenster.Sitzung is not Plansitzung s)
        {
            return;
        }

        string aenderung = string.Create(Deutsch, $"{Kriteriumserklaerung.Ziel(p.Kriterium)} {sternBasis.GetValueOrDefault(p.Kriterium)} → {p.Wert} – dafür {Preis(p)}");
        await SichernAsync(s, p.Plan).ConfigureAwait(true);
        if (!ReferenceEquals(hauptfenster.Sitzung, s) || Seite != Normalseite.Ergebnis)
        {
            return;
        }

        // Wie im Browser: Wer nach einem „Zurück“ etwas Neues übernimmt, verwirft die Stände dahinter.
        if (verlauf.Count == 0)
        {
            verlauf.Add(("Bester gefundener Plan", sternPlan));
        }

        verlauf.RemoveRange(verlaufAktuell + 1, verlauf.Count - verlaufAktuell - 1);
        verlauf.Add((aenderung, p.Plan));
        verlaufAktuell = verlauf.Count - 1;
        ErgebnisAufbauen(s, p.Plan);
        SternMeldung = "Übernommen: " + aenderung + ". Der Plan ist gespeichert; unten steht neu, was jetzt noch geht.";
    }

    /// <summary>Macht einen früheren Stand wieder zum aktuellen Plan (gespeichert wie beim Übernehmen); die Liste bleibt.</summary>
    private async Task StandZurueckAsync(Aenderungsstand? e)
    {
        if (e is null || e.Aktuell || e.Nummer < 1 || e.Nummer > verlauf.Count || hauptfenster.Sitzung is not Plansitzung s)
        {
            return;
        }

        await SichernAsync(s, e.Plan).ConfigureAwait(true);
        if (!ReferenceEquals(hauptfenster.Sitzung, s) || Seite != Normalseite.Ergebnis)
        {
            return;
        }

        verlaufAktuell = e.Nummer - 1;
        ErgebnisAufbauen(s, e.Plan);
        SternMeldung = verlaufAktuell == 0
            ? "Zurück zum besten gefundenen Plan. Der Plan ist gespeichert."
            : "Zurück zu: " + e.Text + ". Der Plan ist gespeichert.";
    }

    /// <summary>Beginnt die Liste „Ihre Änderungen“ neu (nach einer Planung oder mit einer anderen Staffel).</summary>
    private void VerlaufLeeren()
    {
        verlauf.Clear();
        verlaufAktuell = 0;
        Aenderungen = [];
    }

    /// <summary>Die Liste „Ihre Änderungen“ aus dem Verlauf (erst, wenn etwas übernommen wurde).</summary>
    private void AenderungenBauen() =>
        Aenderungen = [.. verlauf.Select((v, i) => new Aenderungsstand(i + 1, v.Text, i == verlaufAktuell, v.Plan))];

    /// <summary>Beendet einen laufenden Stern (andere Staffel, neue Planung, anderer Plan).</summary>
    private void SternBeenden()
    {
        sternSuche?.Beenden();
        sternSuche = null;
        OnPropertyChanged(nameof(SternRechnet));
        SternMeldung = string.Empty;
    }
}
