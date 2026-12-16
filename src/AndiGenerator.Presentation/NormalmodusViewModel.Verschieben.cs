// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Kriterien verschieben (Peter, 29.11.2026): Unter den Tachos stehen alle Kriterien; mit ◀ wird eines wichtiger (Feinschliff →
/// Wunsch → Pflicht), mit ▶ weniger wichtig – auch mitten in der Rechnung, der Automodus macht ohne Neustart weiter. Gespeichert
/// wird das nicht (es gilt bis zur nächsten Staffel). Aus der Rechnung von HiGHS „Pflicht + Wunsch“ weiß das Programm, wo ein
/// Wunsch Pflicht werden kann: ohne Nachteil (grüner Pfeil – das Programm verschiebt dann selbst) oder mit Preis bei den
/// übrigen Wünschen (oranger Pfeil). Ein Klick auf ein Kriterium zeigt es mit „Verringern“: Das Programm versucht dann Schritt
/// für Schritt weniger Verstöße, ohne Pflicht und Wünsche zu verschlechtern, und rechnet dafür länger.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    private readonly Dictionary<Kostenkriterium, IReadOnlyList<Spiel>> highsJeKriterium = [];
    private readonly Dictionary<Kostenkriterium, (IReadOnlyList<Spiel> Plan, Dictionary<Kostenkriterium, int> Werte, int Harte)> highsBewertet = [];
    private readonly HashSet<Kostenkriterium> automatischVerschoben = [];
    private readonly HashSet<Kostenkriterium> vonHandZurueck = [];
    private IReadOnlyList<Spiel>? highsAlleInA;
    private (IReadOnlyList<Spiel> Plan, Dictionary<Kostenkriterium, int> Werte, int Harte)? alleInABewertet;
    private Stufeneinteilung? eigeneEinteilung;
    private string verschiebeMeldung = string.Empty;
    private string verringernMeldung = string.Empty;
    private string ausgleichText = string.Empty;
    private Task einteilungsauftrag = Task.CompletedTask;
    private IRelayCommand<Saisonart?>? linksCommand;
    private IRelayCommand<Saisonart?>? rechtsCommand;
    private IRelayCommand? verringernCommand;
    private IRelayCommand? artSchliessenCommand;

    /// <summary>Holt oder setzt, wie viel länger die Suche je „Verringern“ rechnet (Tests: kürzer).</summary>
    public TimeSpan VerringernDauer { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>Holt die gewählte Art als Schalter (mit Anzahl und Gewicht), oder <c>null</c>.</summary>
    public Saisonart? Artwahl => gewaehlteArt is Kostenkriterium k ? Saisongruppen.SelectMany(g => g.Arten).FirstOrDefault(a => a.Kriterium == k) : null;

    /// <summary>Holt einen Wert, der angibt, ob ein Kriterium gewählt ist.</summary>
    public bool HatArtwahl => Artwahl is not null;

    /// <summary>Holt die Zeile unter dem Namen des gewählten Kriteriums, z. B. „Wunsch der Vereine · 4 Verstöße“.</summary>
    public string ArtwahlZeile => Artwahl is { } a ? Kriteriumserklaerung.Stufenwort(a.Stufe) + " · " + Verstoesse(a.Anzahl) + GrenzeZusatz(a.Kriterium) : string.Empty;

    /// <summary>Holt die Erklärung des gewählten Kriteriums (beim Rechnen; in der Bewertung steht sie auf der Karte).</summary>
    public string ArtwahlErklaerung => gewaehlteArt is Kostenkriterium k && !HatArtkarte ? Kriteriumserklaerung.Text(k) : string.Empty;

    /// <summary>Holt einen Wert, der angibt, ob die Erklärung zu sehen ist.</summary>
    public bool HatArtwahlErklaerung => ArtwahlErklaerung.Length > 0;

    /// <summary>Holt den Hinweis am Knopf „Verringern“.</summary>
    public string VerringernHinweis => Seite == Normalseite.Ergebnis
        ? "Das Kriterium zählt beim Ausgleich doppelt: Das Programm rechnet vom Plan aus weiter und drückt es zuerst (bis etwa 2 Minuten, früher fertig, wenn nichts mehr geht)."
        : "Das Kriterium zählt beim Ausgleich doppelt, das Programm drückt es zuerst – die Rechenzeit verlängert sich dafür um 2 Minuten.";

    /// <summary>Holt die Meldung zum Verringern (was das Programm versucht und wie weit es ist).</summary>
    public string VerringernMeldung
    {
        get => verringernMeldung;
        private set
        {
            if (SetProperty(ref verringernMeldung, value))
            {
                OnPropertyChanged(nameof(HatVerringernMeldung));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es eine Meldung zum Verringern gibt.</summary>
    public bool HatVerringernMeldung => VerringernMeldung.Length > 0;

    /// <summary>
    /// Holt, was der Ausgleich gerade tut (Peter, 29.11.2026: ein ausgewogener Plan von allein), z. B. „Das Programm drückt gerade
    /// „Wechsel Heim/Auswärts“ auf höchstens 49 …“; leer, solange er nicht begonnen hat.
    /// </summary>
    public string AusgleichText
    {
        get => ausgleichText;
        private set
        {
            if (SetProperty(ref ausgleichText, value))
            {
                OnPropertyChanged(nameof(HatAusgleichText));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es einen Text zum Ausgleich gibt.</summary>
    public bool HatAusgleichText => AusgleichText.Length > 0;

    /// <summary>Holt die Meldung nach einem Verschieben (z. B. „Sperrtermine zu Pflicht verschoben – geht ohne Nachteil“).</summary>
    public string VerschiebeMeldung
    {
        get => verschiebeMeldung;
        private set
        {
            if (SetProperty(ref verschiebeMeldung, value))
            {
                OnPropertyChanged(nameof(HatVerschiebeMeldung));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es eine Meldung zum Verschieben gibt.</summary>
    public bool HatVerschiebeMeldung => VerschiebeMeldung.Length > 0;

    /// <summary>Holt den Befehl ◀: das Kriterium eine Stufe wichtiger machen.</summary>
    public IRelayCommand<Saisonart?> LinksCommand => linksCommand ??= new RelayCommand<Saisonart?>(a =>
    {
        if (a is { Vorschlag.Ziel: Stufe.A, Stufe: Stufe.C } && Variantensuche.Hochstufbar.Contains(a.Kriterium))
        {
            // Der Preis steht am Pfeil: ein Klick stellt alle Kann-Kriterien zusammen in die Pflicht (Peter, 16.12.2026).
            AlleHochstufen([.. Variantensuche.Hochstufbar.Where(k => basisEinteilung.StufeVon(k) == Stufe.C)], a.Vorschlag.Text, vonHand: true);
        }
        else if (a is { KannLinks: true })
        {
            Verschieben(a.Kriterium, a.Stufe - 1, vonHand: true);
        }
    });

    /// <summary>
    /// Holt den Befehl „Verringern“ für das gewählte Kriterium: beim Rechnen versucht der Hauptlauf ab sofort weniger und rechnet
    /// länger; in der Bewertung rechnet das Programm vom Plan aus weiter (Seite „Rechnen“) und kommt danach zur Bewertung zurück.
    /// </summary>
    public IRelayCommand VerringernCommand => verringernCommand ??= new RelayCommand(() =>
    {
        if (gewaehlteArt is not Kostenkriterium k)
        {
            return;
        }

        if (Seite == Normalseite.Planung && suche is { } laufend)
        {
            TimeSpan mehr = VerringernDauer;
            einteilungsauftrag = einteilungsauftrag.ContinueWith(_ => laufend.Verringern(k, mehr), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            VerringernMeldung = VerringernText(k);
        }
        else if (Seite == Normalseite.Ergebnis && hauptfenster.Sitzung is Plansitzung s && saisonPlan is { } plan)
        {
            Anmelden(s, (plan, k));
        }
    });

    /// <summary>Holt den Befehl, der die Wahl eines Kriteriums aufhebt (wieder alle Arten in der Matrix).</summary>
    public IRelayCommand ArtSchliessenCommand => artSchliessenCommand ??= new RelayCommand(() =>
    {
        ausgeblendet.Clear();
        ArtWaehlen(null);
        SaisonNeu(null);
    });

    /// <summary>Holt den Befehl ▶: das Kriterium eine Stufe weniger wichtig machen.</summary>
    public IRelayCommand<Saisonart?> RechtsCommand => rechtsCommand ??= new RelayCommand<Saisonart?>(a =>
    {
        if (a is { KannRechts: true })
        {
            Verschieben(a.Kriterium, a.Stufe + 1, vonHand: true);
        }
    });

    private static string Verstoesse(int n) => n == 0 ? "keine Verstöße" : Zahl(n, "Verstoß", "Verstöße");

    /// <summary>Was „Verringern“ gerade versucht, mit den Schritten des Hauptlaufs (z. B. „18 → 17 → 15“).</summary>
    private static string VerringernText(Kostenkriterium k, string schritte = "") => schritte.Length > 0
        ? $"Weniger „{Planqualitaet.Name(k)}“: Das Programm versucht Schritt für Schritt weniger Verstöße – bisher {schritte}."
        : $"„{Planqualitaet.Name(k)}“ zählt beim Ausgleich jetzt doppelt – das Programm drückt es zuerst.";

    /// <summary>
    /// Der Stand des Ausgleichs in Worten. Die Grenze einer Runde bleibt beim Wert zu ihrem Beginn, auch wenn der Plan schon
    /// besser ist (Peter, 16.12.2026: „auf 23 drücken“ bei 18 verwirrte) – dann nennt der Text den jetzigen Wert.
    /// </summary>
    private static string AusgleichBeschreiben(Ausgleichsstand? a, IReadOnlyDictionary<Kostenkriterium, int> jetzt)
    {
        if (a is not { Begonnen: true })
        {
            return string.Empty;
        }

        static string Namen(IEnumerable<Kostenkriterium> ks) => string.Join(", ", ks.Select(Planqualitaet.Name));
        string text = a switch
        {
            { Fertig: true } => "Ausgewogen: Kein Kriterium lässt sich mehr verbessern, ohne dass ein anderes dafür schlechter dasteht.",
            { Aktuell: Kostenkriterium k, Grenze: int g } when jetzt.TryGetValue(k, out int n) && g >= n => string.Create(Deutsch, $"Ausgleich: Das Programm drückt gerade „{Planqualitaet.Name(k)}“ (jetzt {n}) – immer das Kriterium, das am schlechtesten dasteht, ohne dass ein anderes darüber steigt."),
            { Aktuell: Kostenkriterium k, Grenze: int g } => string.Create(Deutsch, $"Ausgleich: Das Programm drückt gerade „{Planqualitaet.Name(k)}“ auf höchstens {g} – immer das Kriterium, das am schlechtesten dasteht, ohne dass ein anderes darüber steigt."),
            _ => "Ausgleich: Das Programm sucht einen ausgewogenen Plan.",
        };
        if (a.Ausgereizt.Count > 0)
        {
            text += " Ausgereizt: " + Namen(a.Ausgereizt) + ".";
        }

        if (a.Bevorzugt.Count > 0)
        {
            text += " Zählt mehr: " + Namen(a.Bevorzugt) + ".";
        }

        return text;
    }

    /// <summary>Verschiebt ein Kriterium: neue Einteilung für die laufende Suche und alle Anzeigen (nicht gespeichert).</summary>
    private void Verschieben(Kostenkriterium k, Stufe stufe, bool vonHand)
    {
        Stufeneinteilung neu = basisEinteilung.Einstufen(k, stufe).Vervollstaendigt();
        if (neu.Text() == basisEinteilung.Text())
        {
            return;
        }

        Stufe bisher = basisEinteilung.StufeVon(k);
        basisEinteilung = neu;
        eigeneEinteilung = neu;
        if (vonHand && stufe > bisher)
        {
            vonHandZurueck.Add(k);
        }

        // Wird ein Wunsch Pflicht, bekommt der Automodus den Plan von HiGHS „Pflicht + Wunsch“ dazu. Die Suche stellt sich im
        // Hintergrund um (Peter, 29.11.2026: die Anzeige sofort, auch wenn das Umstellen etwas dauert), der Reihe nach.
        IReadOnlyList<Spiel>? plan = stufe == Stufe.A && highsJeKriterium.TryGetValue(k, out IReadOnlyList<Spiel>? p) ? p : null;
        if (stufe == Stufe.A && Variantensuche.Hochstufbar.Contains(k))
        {
            plan ??= highsAlleInA;
        }

        if (suche is { } laufend)
        {
            einteilungsauftrag = einteilungsauftrag.ContinueWith(_ => laufend.EinteilungAendern(neu, plan), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            letzteVarianten = null;
        }

        string name = Planqualitaet.Name(k);
        string wohin = Kriteriumserklaerung.Stufenwort(stufe);
        string was = stufe == Stufe.A ? "Pflicht" : "Wunsch";
        VerschiebeMeldung = vonHand
            ? $"„{name}“ zählt jetzt als {wohin}."
            : $"„{name}“ ist jetzt {was} – das geht ohne Nachteil (nach der Rechnung von HiGHS). Mit ▶ zurück.";

        if (Seite == Normalseite.Ergebnis && hauptfenster.Sitzung is Plansitzung s && saisonPlan is { } bewertet)
        {
            // In der Bewertung: neu bewerten (Tachos, Karten, was noch ginge) – gerechnet wird erst mit „Von vorn planen“.
            saisonPlan = null;
            ErgebnisAufbauen(s, bewertet);
        }
        else
        {
            SaisonNeu(null);
        }
    }

    /// <summary>Vergisst die verschobenen Kriterien (andere Staffel).</summary>
    private void EinteilungVergessen()
    {
        eigeneEinteilung = null;
        GrenzenVergessen();
        vonHandZurueck.Clear();
        automatischVerschoben.Clear();
        VerschiebeMeldung = string.Empty;
        VerringernMeldung = string.Empty;
    }

    /// <summary>Beim Rechnen: den Stand des Verringerns aus dem Hauptlauf zeigen.</summary>
    private void VerringernVerfolgen(Suchstand st)
    {
        AusgleichText = AusgleichBeschreiben(st.Laeufe.FirstOrDefault(l => l.Art == Laufart.Basis)?.Ausgleich, saisonAnzahlen);
        if (VerringernMeldung.Length > 0 && st.Laeufe.FirstOrDefault(l => l.Art == Laufart.Basis) is { Auftrag.Weniger: Kostenkriterium k } l)
        {
            VerringernMeldung = VerringernText(k, l.Schritte);
        }
    }

    /// <summary>Meldet der Oberfläche, dass sich das gewählte Kriterium geändert haben kann.</summary>
    private void ArtwahlGeaendert()
    {
        OnPropertyChanged(nameof(Artwahl));
        OnPropertyChanged(nameof(HatArtwahl));
        OnPropertyChanged(nameof(ArtwahlZeile));
        OnPropertyChanged(nameof(ArtwahlErklaerung));
        OnPropertyChanged(nameof(HatArtwahlErklaerung));
        OnPropertyChanged(nameof(VerringernHinweis));
        OnPropertyChanged(nameof(IstWechselGewaehlt));
        OnPropertyChanged(nameof(WechselregelIndex));
        OnPropertyChanged(nameof(WechselregelText));
    }

    /// <summary>
    /// Je Wunsch der Vereine mit Verstößen: Kann er Pflicht werden? Verglichen wird der Plan von HiGHS „Pflicht + Wunsch“ mit dem
    /// Plan jetzt – Pflicht darf nicht schlechter werden, der Wunsch muss besser werden; werden die Wünsche zusammen nicht
    /// schlechter, geht es ohne Nachteil.
    /// </summary>
    private Dictionary<Kostenkriterium, Verschiebevorschlag> Vorschlaege()
    {
        var ergebnis = new Dictionary<Kostenkriterium, Verschiebevorschlag>();
        if (hauptfenster.Sitzung is not Plansitzung s)
        {
            return ergebnis;
        }

        static int Summe(IEnumerable<Kostenkriterium> ks, IReadOnlyDictionary<Kostenkriterium, int> w) => ks.Sum(j => w.GetValueOrDefault(j));
        int aJetzt = Summe(basisEinteilung.A, saisonAnzahlen) + saisonHarte;
        int bJetzt = Summe(basisEinteilung.B, saisonAnzahlen);
        foreach (Kostenkriterium k in basisEinteilung.B.Where(k => saisonAnzahlen.GetValueOrDefault(k) > 0))
        {
            if (!highsJeKriterium.TryGetValue(k, out IReadOnlyList<Spiel>? plan) || plan.Any(x => x.Zeitpunkt is null))
            {
                continue;
            }

            if (!highsBewertet.TryGetValue(k, out var bewertet) || !ReferenceEquals(bewertet.Plan, plan))
            {
                Planbewertung b = s.Bewerten(plan);
                bewertet = (plan, Zaehlen(b), HarteFehler(b));
                highsBewertet[k] = bewertet;
            }

            int vorher = saisonAnzahlen.GetValueOrDefault(k);
            int nachher = bewertet.Werte.GetValueOrDefault(k);
            if (bewertet.Harte > saisonHarte || Summe(basisEinteilung.A, bewertet.Werte) + bewertet.Harte > aJetzt || nachher >= vorher)
            {
                continue;
            }

            string name = Planqualitaet.Name(k);
            if (Summe(basisEinteilung.B, bewertet.Werte) <= bJetzt)
            {
                ergebnis[k] = new Verschiebevorschlag(true, string.Create(Deutsch, $"Zur Pflicht machen – geht ohne Nachteil: {vorher} → {nachher}, die übrigen Wünsche werden nicht schlechter."));
                continue;
            }

            List<string> preis =
            [
                .. basisEinteilung.B
                    .Where(j => j != k && bewertet.Werte.GetValueOrDefault(j) > saisonAnzahlen.GetValueOrDefault(j))
                    .Select(j => string.Create(Deutsch, $"{Planqualitaet.Name(j)} +{bewertet.Werte.GetValueOrDefault(j) - saisonAnzahlen.GetValueOrDefault(j)}")),
            ];
            ergebnis[k] = new Verschiebevorschlag(false, string.Create(Deutsch, $"Zur Pflicht machen: {name} {vorher} → {nachher}, dafür {string.Join(", ", preis)}."));
        }

        HochstufenPruefen(s, ergebnis);
        return ergebnis;
    }

    /// <summary>
    /// Kann-Kriterien in die Pflicht (Peter, 16.12.2026, <see cref="Variantensuche.Hochstufbar"/>): Der Plan von HiGHS „Pflicht +
    /// alle“ wird mit dem Plan jetzt verglichen (<see cref="Hochstufung"/>). Lohnt es (Pflicht gleich, Wünsche höchstens 10 %
    /// mehr), stuft das Programm alle zusammen hoch (grüner Pfeil); sonst zeigt der orange Pfeil den Preis.
    /// </summary>
    private void HochstufenPruefen(Plansitzung s, Dictionary<Kostenkriterium, Verschiebevorschlag> ergebnis)
    {
        Kostenkriterium[] kriterien = [.. Variantensuche.Hochstufbar.Where(k => basisEinteilung.StufeVon(k) == Stufe.C)];
        if (kriterien.Length == 0 || highsAlleInA is not { } plan || plan.Any(x => x.Zeitpunkt is null))
        {
            return;
        }

        if (alleInABewertet is not { } bewertet || !ReferenceEquals(bewertet.Plan, plan))
        {
            Planbewertung b = s.Bewerten(plan);
            bewertet = (plan, Zaehlen(b), HarteFehler(b));
            alleInABewertet = bewertet;
        }

        Hochstufungsergebnis h = Hochstufung.Pruefen(kriterien, basisEinteilung, saisonAnzahlen, saisonHarte, (bewertet.Werte, bewertet.Harte));
        string namen = string.Join(" und ", kriterien.Select(Planqualitaet.Name));
        string text = h.Lohnt
            ? $"Zur Pflicht machen ({namen}) – lohnt sich: {h.Preis()}."
            : $"Zur Pflicht machen ({namen}) – kostet: {h.Preis()}.";
        foreach (Kostenkriterium k in kriterien)
        {
            ergebnis[k] = new Verschiebevorschlag(h.Lohnt, text) { Ziel = Stufe.A };
        }
    }

    /// <summary>Beim Rechnen: Wünsche, die ohne Nachteil Pflicht werden können, verschiebt das Programm selbst (einmal je Wunsch).</summary>
    private void SelbstVerschieben(IReadOnlyDictionary<Kostenkriterium, Verschiebevorschlag> vorschlaege)
    {
        if (suche is null || Seite != Normalseite.Planung)
        {
            return;
        }

        Kostenkriterium? k = vorschlaege
            .Where(e => e.Value.OhneNachteil && !vonHandZurueck.Contains(e.Key) && !automatischVerschoben.Contains(e.Key))
            .Select(e => (Kostenkriterium?)e.Key)
            .FirstOrDefault();
        if (k is not Kostenkriterium wahl)
        {
            return;
        }

        // Kann-Kriterien kommen alle zusammen in die Pflicht, mit dem Plan von HiGHS dazu (Peter, 16.12.2026).
        if (Variantensuche.Hochstufbar.Contains(wahl))
        {
            AlleHochstufen([.. Variantensuche.Hochstufbar.Where(vorschlaege.ContainsKey)], vorschlaege[wahl].Text, vonHand: false);
            return;
        }

        automatischVerschoben.Add(wahl);
        Verschieben(wahl, vorschlaege[wahl].Ziel, vonHand: false);
    }

    /// <summary>Stellt die Kann-Kriterien zusammen in die Pflicht und gibt der Suche den Plan von HiGHS dazu.</summary>
    private void AlleHochstufen(IReadOnlyList<Kostenkriterium> kriterien, string preis, bool vonHand)
    {
        if (kriterien.Count == 0)
        {
            return;
        }

        Stufeneinteilung neu = kriterien.Aggregate(basisEinteilung, (e, k) => e.Einstufen(k, Stufe.A)).Vervollstaendigt();
        foreach (Kostenkriterium k in kriterien)
        {
            automatischVerschoben.Add(k);
        }

        basisEinteilung = neu;
        eigeneEinteilung = neu;
        if (suche is { } laufend)
        {
            IReadOnlyList<Spiel>? plan = highsAlleInA;
            einteilungsauftrag = einteilungsauftrag.ContinueWith(_ => laufend.EinteilungAendern(neu, plan), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            letzteVarianten = null;
        }

        string namen = string.Join(" und ", kriterien.Select(k => $"„{Planqualitaet.Name(k)}“"));
        VerschiebeMeldung = vonHand
            ? $"{namen} zählen jetzt als Pflicht – nach der Rechnung von HiGHS: {preis.Split(": ", 2)[^1]}"
            : $"{namen} sind jetzt Pflicht – das lohnt sich nach der Rechnung von HiGHS: {preis.Split(": ", 2)[^1]} Mit ▶ zurück.";
        if (Seite == Normalseite.Ergebnis && hauptfenster.Sitzung is Plansitzung s && saisonPlan is { } bewertet)
        {
            saisonPlan = null;
            ErgebnisAufbauen(s, bewertet);
        }
        else
        {
            SaisonNeu(null);
        }
    }
}
