// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Presentation;

/// <summary>
/// Hauptfenster: untere Schranke aus HiGHS (MIGRATIONSPLAN O7) für die Spalte „Bestmöglich“ der Qualitätsansicht und den
/// Automodus – HiGHS rechnet nebenher; Schranke und Plan gehen in die laufende Generierung, sobald sie da sind.
/// </summary>
public sealed partial class HauptfensterViewModel
{
    /// <summary>Ohne geöffnete Staffel: keine Schranke, kein Grund.</summary>
    private static readonly Schrankenbericht KeineSchranke = new(0, 0, [], [], []);

    /// <summary>
    /// Versuch (Peter, 07.11.2026): Gedächtnis der Schranke, solange die Staffel offen ist – leer beim Öffnen einer Staffel; ändern
    /// sich Daten oder Optionen, beginnt es von selbst leer. Abschaltbar in den Programmeinstellungen (<c>versuch-szenarien=nein</c>).
    /// </summary>
    private readonly Schrankenvorrat schrankenvorrat = new();

    /// <summary>Wofür die Schranke berechnet wurde bzw. wird (Staffel und Optionen als Objekte, Einteilung als Text).</summary>
    private (Staffel? Staffel, Berechnungsoptionen? Optionen, string Einteilung) schrankeFuer;

    /// <summary>
    /// Nach dem Speichern der Grenzen je Kriterium: die neue Staffel (Neu) gilt für die Schranke wie die bisherige (Alt) – die
    /// Grenzen ändern das Modell von HiGHS nicht. Sonst begann die Schranke bei jeder Grenze von vorn (Peter, 09.11.2026).
    /// </summary>
    private (Staffel? Neu, Staffel? Alt) gleicheSchranke;

    /// <summary>
    /// Während eine Grenze je Kriterium gespeichert wird: die Staffel davor. Die Sitzung hat dann schon die neue Staffel, die
    /// Zuordnung in <see cref="gleicheSchranke"/> kommt aber erst danach – fragte die Qualitätsansicht dazwischen nach der Schranke,
    /// begann HiGHS sonst von vorn (Peter, 15.11.2026: unter Last im Test „Neustart_uebernimmt_die_fertige_Schranke_sofort“).
    /// </summary>
    private Staffel? grenzeVon;

    /// <summary>Die Schranke; <c>null</c>, solange sie berechnet wird.</summary>
    private Schrankenbericht? schranke = KeineSchranke;

    /// <summary>Die Alternativen in B der Schranke mit ihrer Bewertung (im Hintergrund bewertet).</summary>
    private IReadOnlyList<(Planalternative Alternative, Planbewertung Bewertung)> alternativen = [];

    /// <summary>Woran HiGHS gerade rechnet (leer, wenn nicht gerechnet wird).</summary>
    private string schrankeFortschritt = string.Empty;

    /// <summary>Letzter Fortschritt von HiGHS für den Leitstand (auch, wenn er erst während der Rechnung geöffnet wird).</summary>
    private Schrankenfortschritt? highsFortschritt;

    /// <summary>Seit wann HiGHS am Schritt <see cref="highsFortschritt"/> rechnet (Zeitstempel).</summary>
    private long highsSeit;
    private volatile string loesername = "HiGHS";

    /// <summary>Bricht die laufende Rechnung ab, wenn eine neue beginnt (andere Staffel, Optionen oder Einteilung).</summary>
    private CancellationTokenSource? schrankeAbbruch;

    /// <summary>Bricht die Suche nach einem anderen Plan ab (Stopp oder neuer Start).</summary>
    private CancellationTokenSource? andererPlanAbbruch;

    /// <summary>
    /// Die Kriterien, die das Modell von HiGHS für die Staffel und Optionen nicht kennt (für <see cref="ModellUnbekannt"/>);
    /// <c>null</c>, solange nicht bestimmt oder ohne Modell.
    /// </summary>
    private (Staffel? Staffel, Berechnungsoptionen? Optionen, IReadOnlyList<Kostenkriterium>? Unbekannt) modellUnbekannt;

    /// <summary>Holt den Namen des Lösers: CP-SAT neben der Generierung, HiGHS davor (oder wo es CP-SAT nicht gibt).</summary>
    internal string Loesername => loesername;

    /// <summary>Holt einen Wert, der angibt, ob der Löser gerade rechnet (Leitstand).</summary>
    internal bool LoeserRechnet => schranke is null || highsFortschritt is not null;

    /// <summary>Holt, woran HiGHS gerade rechnet, z. B. <c>A3 Parallele Spiele</c>; leer, wenn nicht gerechnet wird.</summary>
    internal string SchrankeFortschritt => schrankeFortschritt;

    /// <summary>
    /// Holt die Kriterien, die HiGHS für die geöffnete Staffel nicht kennt: Sie bleiben in C (keine Grenze, keine Varianten – in A
    /// oder B ergäben sie keinen Sinn); leer, wenn HiGHS alle kennt; <c>null</c>, wenn HiGHS fehlt oder es noch nicht bestimmt ist.
    /// </summary>
    internal IReadOnlyList<Kostenkriterium>? ModellUnbekannt =>
        sitzung is Plansitzung s && ReferenceEquals(modellUnbekannt.Staffel, SchrankenStaffel(s.Staffel)) && ReferenceEquals(modellUnbekannt.Optionen, s.Optionen) ? modellUnbekannt.Unbekannt : null;

    /// <summary>Name einer Alternative, z. B. <c>Vorrang Heimkoppel (bestmöglich)</c>, <c>Plan B optimal</c> oder <c>Plan B1–B7 optimal</c>.</summary>
    /// <param name="alternative">Die Alternative.</param>
    /// <returns>Der Name.</returns>
    internal static string Alternativname(Planalternative alternative) => alternative switch
    {
        { Kriterium: null } => alternative.Name,
        { Bewiesen: true } => $"Vorrang {alternative.Name} (bestmöglich)",
        _ => $"Vorrang {alternative.Name}",
    };

    /// <summary>Warum ein Kriterium in C bleibt (HiGHS kennt es für diese Staffel nicht); leer, wenn es nach A oder B darf.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Der Grund oder leer.</returns>
    internal string NurCGrund(Kostenkriterium k) =>
        ModellUnbekannt?.Contains(k) == true
            ? "HiGHS kennt dieses Kriterium für diese Staffel nicht: In A oder B gäbe es dafür weder Grenze noch Varianten – es bleibt in C."
            : string.Empty;

    /// <summary>
    /// Holt die untere Schranke für die geöffnete Staffel und die gespeicherte Einteilung. Ist sie noch nicht berechnet,
    /// beginnt die Rechnung im Hintergrund; danach werden die Qualitätsansichten erneuert und – im Automodus – Schranke und
    /// Plan in die laufende Generierung übernommen.
    /// </summary>
    /// <returns>
    /// Der Bericht mit den Stufen in der Rangfolge (ohne Stufen: der Grund in den Hinweisen); <c>null</c>, solange er
    /// berechnet wird.
    /// </returns>
    internal Schrankenbericht? SchrankeHolen()
    {
        if (sitzung is not Plansitzung s)
        {
            return KeineSchranke;
        }

        Stufeneinteilung einteilung = Einteilung.Vervollstaendigt();
        (Staffel, Berechnungsoptionen, string) schluessel = (SchrankenStaffel(s.Staffel), s.Optionen, einteilung.Text());
        if (!ReferenceEquals(schrankeFuer.Staffel, schluessel.Item1) || !ReferenceEquals(schrankeFuer.Optionen, s.Optionen) || schrankeFuer.Einteilung != schluessel.Item3)
        {
            schrankeFuer = schluessel;
            schranke = null;
            schrankeAbbruch?.Cancel();
            schrankeAbbruch?.Dispose();
            schrankeAbbruch = new CancellationTokenSource();
            _ = SchrankeBerechnenAsync(schluessel, einteilung, schrankeAbbruch.Token);
        }

        return schranke;
    }

    /// <summary>Holt die Alternativen in B der aktuellen Schranke mit ihrer Bewertung (leer, solange keine).</summary>
    /// <returns>Die Alternativen.</returns>
    internal IReadOnlyList<(Planalternative Alternative, Planbewertung Bewertung)> AlternativenHolen() => schranke is null ? [] : alternativen;

    /// <summary>Bewertet die Varianten in B eines Berichts (im Rechen-Thread).</summary>
    private static List<(Planalternative Alternative, Planbewertung Bewertung)> Bewerten(Schrankenbericht bericht, (Staffel Staffel, Berechnungsoptionen Optionen, string Einteilung) schluessel) =>
        (bericht.Alternativen ?? [])
            .Select(x => (x, Referenzbewertung.Bewerten(schluessel.Staffel with { BestehenderSpielplan = x.Plan }, schluessel.Optionen)))
            .ToList();

    /// <summary>Die Staffel, für die die Schranke gilt: nach geänderten Grenzen die bisherige (siehe <see cref="gleicheSchranke"/>).</summary>
    private Staffel SchrankenStaffel(Staffel staffel)
    {
        Staffel s = Volatile.Read(ref grenzeVon) is { } vorher && !ReferenceEquals(staffel, vorher) ? vorher : staffel;
        return ReferenceEquals(s, gleicheSchranke.Neu) && gleicheSchranke.Alt is { } alt ? alt : s;
    }

    /// <summary>
    /// Automodus: Schranke und Plan aus HiGHS in die laufende Generierung übernehmen. Ist die Schranke noch nicht berechnet,
    /// beginnt die Rechnung; übernommen wird dann, sobald sie fertig ist.
    /// </summary>
    private void HighsEinspielen()
    {
        if (!Laeuft || !dienst.Automodus || SchrankeHolen() is not { Stufen.Count: > 0 } bericht)
        {
            return;
        }

        // Nur bewiesene Schranken (Summe je Stufe): Sie beenden das Drängen der Stufe. Die Alternativen in B werden ebenfalls
        // angeboten – ist eine nach Stufen besser (oft weniger B-Verstöße als der Plan der Summe), wird sie bester Plan.
        dienst.HighsEinspielen(bericht.Plan, bericht.SchrankeA, bericht.SchrankeB);
        foreach (Planalternative alternative in bericht.Alternativen ?? [])
        {
            dienst.PlanAnbieten(alternative.Plan, $"Alternative aus HiGHS ({Alternativname(alternative)})");
        }
    }

    /// <summary>
    /// Start der Generierung im Automodus. Ist die Schranke schon fertig (Neustart ohne Änderung, oder aus dem Gedächtnis), bekommt
    /// der neue Lauf nur ihre Grenzen, nicht ihren alten Plan: HiGHS sucht einen anderen Plan mit denselben Werten in A und B
    /// (zufällig gewichtetes C, eigener Startwert; der alte Plan nur als Startlösung) – sonst landete jeder Neustart wieder auf derselben Insel (Peter, 08.11.2026).
    /// Rechnet HiGHS noch, geht alles wie bisher.
    /// </summary>
    private void BeimStartEinspielen()
    {
        andererPlanAbbruch?.Cancel();
        andererPlanAbbruch?.Dispose();
        andererPlanAbbruch = null;
        if (Laeuft && dienst.Automodus && Optimierungsdienst.WieNormalmodus(Einteilung))
        {
            // Der Löser rechnet bis zum Ende mit; die Abkühlsuche beginnt ohnehin mit anderen Plänen.
            schrankeFuer = (null, null, string.Empty);
            HighsEinspielen();
            return;
        }

        if (!Laeuft || !dienst.Automodus || sitzung is not Plansitzung s || schrankeFortschritt.Length > 0
            || SchrankeHolen() is not { Stufen.Count: > 0, SummeA.Gefunden: int a, SummeB.Gefunden: int b } bericht)
        {
            HighsEinspielen();
            return;
        }

        int ohneTermin = bericht.Stufen.FirstOrDefault(x => x.Stufe == "A1")?.Gefunden ?? 0;
        dienst.HighsEinspielen([], bericht.SchrankeA, bericht.SchrankeB);
        andererPlanAbbruch = new CancellationTokenSource();
        _ = AndererPlanAsync(s, Einteilung.Vervollstaendigt(), (ohneTermin, a, b), bericht.Plan, schrankeFuer, andererPlanAbbruch.Token);
    }

    /// <summary>Sucht im Hintergrund einen anderen Plan mit denselben Werten in A und B und bietet ihn dem Automodus an.</summary>
    private async Task AndererPlanAsync(Plansitzung s, Stufeneinteilung einteilung, (int OhneTermin, int A, int B) werte, IReadOnlyList<Spiel> start, (Staffel? Staffel, Berechnungsoptionen? Optionen, string Einteilung) schluessel, CancellationToken abbruch)
    {
        void Anbieten(IReadOnlyList<Spiel> plan, bool fertig) => oberflaeche.AufOberflaeche(() =>
        {
            if (!abbruch.IsCancellationRequested && Laeuft && dienst.Automodus && ReferenceEquals(schrankeFuer.Staffel, schluessel.Staffel)
                && ReferenceEquals(schrankeFuer.Optionen, schluessel.Optionen) && schrankeFuer.Einteilung == schluessel.Einteilung)
            {
                dienst.PlanAnbieten(plan, fertig ? "Anderer Plan aus HiGHS (Neustart)" : "Anderer Plan aus HiGHS (Zwischenstand)", inselnNachziehen: fertig);
            }
        });

        try
        {
            IReadOnlyList<Spiel>? plan = await Task.Run(() => Stufenschranke.AndererPlan(s.Staffel, s.Optionen, einteilung, werte, start, () => abbruch.IsCancellationRequested, p => Anbieten(p, false)), CancellationToken.None).ConfigureAwait(false);
            if (plan is { Count: > 0 })
            {
                Anbieten(plan, true);
            }
        }
        catch (Exception fehler) when (fehler is InvalidOperationException or ArgumentException or DllNotFoundException or EntryPointNotFoundException)
        {
            // Ohne anderen Plan rechnen Inseln und Teilneuplanung wie bisher.
            Trace.TraceWarning("Anderer Plan aus HiGHS: " + fehler.Message);
        }
    }

    /// <summary>
    /// Fortschritt von HiGHS (aus dem Rechen-Thread): in die Qualitätsansichten und in den Leitstand. Im Automodus geht der
    /// Plan des letzten Schritts gleich an die Generierung – ist er besser, wird er sofort bester Plan.
    /// </summary>
    private void FortschrittMelden(Schrankenfortschritt f, (Staffel Staffel, Berechnungsoptionen Optionen, string Einteilung) schluessel, CancellationToken abbruch)
    {
        // Sind A und B fertig, kommen Schranken und Varianten in B schon vor der Stufe C (hier im Rechen-Thread bewertet).
        IReadOnlyList<(Planalternative Alternative, Planbewertung Bewertung)>? zwischen = f.Zwischenbericht is { } z ? Bewerten(z, schluessel) : null;
        oberflaeche.AufOberflaeche(() =>
        {
            // Ein veralteter Lauf (inzwischen andere Staffel, Optionen oder Einteilung) meldet nichts mehr.
            if (!Aktuell(schluessel, abbruch))
            {
                return;
            }

            if (f.Zwischenbericht is { } bericht && zwischen is not null)
            {
                dienst.HighsVorrang = false;
                schranke = bericht;
                alternativen = zwischen;
                HighsEinspielen();
                foreach (QualitaetAnsichtViewModel qualitaet in ansichten.OfType<QualitaetAnsichtViewModel>())
                {
                    qualitaet.VerfahrenGeaendert();
                }
            }

            // Ein besserer Plan mitten in einem Schritt: nur anbieten.
            if (f.NurPlan)
            {
                if (f.Plan is { Count: > 0 } neu && Laeuft && dienst.Automodus)
                {
                    dienst.PlanAnbieten(neu, $"HiGHS ({f.Text})", inselnNachziehen: false);
                }

                return;
            }

            // Stufe A fertig: Die Teilneuplanung wartet nicht länger (sie senkt B meist schneller als die weiteren Schritte).
            if (f.AFertig)
            {
                dienst.HighsVorrang = false;
            }

            // Stufe A bewiesen: Der Automodus hört sofort auf, A zu drängen (nicht erst nach Stufe B).
            if (f.SchrankeA is int a && Laeuft && dienst.Automodus)
            {
                dienst.HighsEinspielen([], a, null);
            }

            if (f.Plan is { Count: > 0 } plan && Laeuft && dienst.Automodus)
            {
                dienst.PlanAnbieten(plan, $"Zwischenplan aus HiGHS (vor {f.Text})");
            }

            if (highsFortschritt?.Text != f.Text)
            {
                highsSeit = Stopwatch.GetTimestamp();
            }

            schrankeFortschritt = f.Text;
            highsFortschritt = f;
            foreach (QualitaetAnsichtViewModel qualitaet in ansichten.OfType<QualitaetAnsichtViewModel>())
            {
                qualitaet.FortschrittZeigen();
            }
        });
    }

    /// <summary>Die rechte Hälfte der Kachel „Berechnete Pläne“: woran HiGHS gerade rechnet; <c>null</c> außerhalb des Automodus.</summary>
    /// <param name="stand">Der Stand der Generierung.</param>
    /// <returns>Die Anzeige.</returns>
    private Highsanzeige? HighsanzeigeBilden(Optimierungsstand stand)
    {
        if (stand.Lenkung is null)
        {
            return null;
        }

        TimeSpan seit = highsFortschritt is null ? TimeSpan.Zero : Stopwatch.GetElapsedTime(highsSeit);
        return Highsanzeige.Bilden(
            Stufenschranke.Verfuegbar,
            stand.Pausiert,
            highsFortschritt,
            seit,
            Stufenschranke.Laufzeit,
            schranke is not null && highsFortschritt is null,
            stand.Teilneuplanung);
    }

    /// <summary>Liest, ob der Versuch mit Gedächtnis und Szenarien an ist (Programmeinstellungen; ohne Datei: an).</summary>
    private bool SzenarienVersuchen()
    {
        try
        {
            return Programmeinstellungen.Laden(eigeneBasis).VersuchSzenarien;
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            return Programmeinstellungen.Standard.VersuchSzenarien;
        }
    }

    /// <summary>
    /// Gibt an, ob ein Lauf für die aktuelle Staffel, Optionen und Einteilung rechnet. Ein abgebrochener zählt nicht mehr: Beim Start
    /// ersetzt CP-SAT die Vorabrechnung von HiGHS für dieselbe Einteilung, und deren Meldungen überschrieben sonst seine.
    /// </summary>
    private bool Aktuell((Staffel Staffel, Berechnungsoptionen Optionen, string Einteilung) schluessel, CancellationToken abbruch) =>
        !abbruch.IsCancellationRequested && ReferenceEquals(schrankeFuer.Staffel, schluessel.Staffel) && ReferenceEquals(schrankeFuer.Optionen, schluessel.Optionen) && schrankeFuer.Einteilung == schluessel.Einteilung;

    private async Task SchrankeBerechnenAsync((Staffel Staffel, Berechnungsoptionen Optionen, string Einteilung) schluessel, Stufeneinteilung einteilung, CancellationToken abbruch)
    {
        Schrankenbericht ergebnis;
        IReadOnlyList<(Planalternative, Planbewertung)> bewertet = [];
        try
        {
            // Erst, was das Modell nicht kennt (schnell): Das zeigt die Qualitätsansicht beim Einstufen schon, bevor die
            // Schranke da ist.
            if (!ReferenceEquals(modellUnbekannt.Staffel, schluessel.Staffel) || !ReferenceEquals(modellUnbekannt.Optionen, schluessel.Optionen))
            {
                IReadOnlyList<Kostenkriterium>? unbekannt = await Task.Run(() => Stufenschranke.Unbekannt(schluessel.Staffel, schluessel.Optionen), CancellationToken.None).ConfigureAwait(false);
                oberflaeche.AufOberflaeche(() =>
                {
                    if (!Aktuell(schluessel, abbruch))
                    {
                        return;
                    }

                    modellUnbekannt = (schluessel.Staffel, schluessel.Optionen, unbekannt);
                    foreach (QualitaetAnsichtViewModel qualitaet in ansichten.OfType<QualitaetAnsichtViewModel>())
                    {
                        qualitaet.VerfahrenGeaendert();
                    }
                });
            }

            // Vorrang für HiGHS, bis A und B fertig sind (die Teilneuplanung wartet); Startlösung ist der beste Plan der Generierung.
            dienst.HighsVorrang = true;

            // Neben der Generierung mit Abkühlsuche senkt der Löser auch C und D, wie im normalen Modus.
            bool mitrechnen = dienst.Laeuft && dienst.Automodus && Optimierungsdienst.WieNormalmodus(einteilung);
            loesername = mitrechnen && Cpsatbruecke.Verfuegbar ? "CP-SAT" : "HiGHS";
            Schrankenvorrat? vorrat = SzenarienVersuchen() ? schrankenvorrat : null;
            ergebnis = await Task.Run(
                () => mitrechnen
                    ? Stufenschranke.Mitrechnen(schluessel.Staffel, schluessel.Optionen, einteilung, f => FortschrittMelden(f, schluessel, abbruch), () => abbruch.IsCancellationRequested || !dienst.Laeuft, dienst.BesterPlan, dienst.AbkuehlenSteht)
                    : Stufenschranke.Berechnen(schluessel.Staffel, schluessel.Optionen, einteilung, f => FortschrittMelden(f, schluessel, abbruch), () => abbruch.IsCancellationRequested, dienst.BesterPlan, vorrat),
                CancellationToken.None).ConfigureAwait(false);

            // Die Varianten gleich hier bewerten (nicht im Bedienfaden).
            bewertet = Bewerten(ergebnis, schluessel);
        }
        catch (Exception fehler) when (fehler is InvalidOperationException or ArgumentException or DllNotFoundException or EntryPointNotFoundException)
        {
            ergebnis = new Schrankenbericht(0, 0, [], ["Die Berechnung ist fehlgeschlagen: " + fehler.Message], []);
        }

        oberflaeche.AufOberflaeche(() =>
        {
            // Ein veralteter Lauf ändert nichts mehr (auch nicht die Anzeige des neuen).
            if (!Aktuell(schluessel, abbruch))
            {
                return;
            }

            dienst.HighsVorrang = false;
            highsFortschritt = null;
            schranke = ergebnis;
            alternativen = bewertet;
            schrankeFortschritt = string.Empty;
            HighsEinspielen();
            foreach (QualitaetAnsichtViewModel qualitaet in ansichten.OfType<QualitaetAnsichtViewModel>())
            {
                qualitaet.VerfahrenGeaendert();
            }
        });
    }
}
