// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Das Verbandsprofil (Peter, 19.12.2026): Es bestimmt Kriterien, Abstände und Mindestspiele. Seit dem 26.12.2026 ist es bei jedem
/// Öffnen der erste Punkt der Einrichtung, in beiden Modi, mit einer Auswahlliste; vorgewählt ist das zuletzt gewählte
/// (<see cref="Programmeinstellungen"/>). Ein Wechsel – dort oder in den Einstellungen – entfernt alles, was das vorige Profil in die
/// Staffel eingetragen hat.
/// </summary>
public sealed partial class HauptfensterViewModel
{
    private Verband? sitzungsverband;
    private bool abstaendeVomProfil;
    private bool normalTrotzVereinswuenschen;

    /// <summary>Holt den zuletzt gewählten Verband (ohne Wahl der <see cref="Verband.Standard"/>).</summary>
    internal Verband GewaehlterVerband
    {
        get
        {
            try
            {
                return Programmeinstellungen.Laden(eigeneBasis).GewaehlterVerband;
            }
            catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
            {
                return Verband.Standard;
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob „Heim und Auswärts im Wechsel“ den Wechsel vor die Koppeln stellt (<see cref="Verbandsprofil.WechselVorKoppeln"/>).</summary>
    internal bool WechselVorKoppeln => Verbandsprofil.WechselVorKoppeln(AktiverVerband);

    /// <summary>
    /// Holt die Einteilung, mit der sich die Strafpunkte des Meinl-Generators nachrechnen lassen, oder <c>null</c>: nur für Verbände mit
    /// bekannten Preisen; in Klassen mit Koppelterminen nur in BTTV, DTTB und TTVWH (BaTTV und HTTV werten Koppeln nicht).
    /// </summary>
    internal Stufeneinteilung? ZumVergleichMitMeinl
    {
        get
        {
            if (sitzung is not Plansitzung s
                || (AktiverVerband.Kennung is not ("bttv" or "dttb" or "ttvwh") && Verbandsprofil.HatKoppeln(s.Staffel)))
            {
                return null;
            }

            return NachVereinswuenschen(s.Staffel) ? Verbandsprofil.EinteilungNachVereinswuenschen() : Verbandsprofil.EinteilungWieMeinl(AktiverVerband);
        }
    }

    /// <summary>Holt den Maßstab der Punkte des Meinl-Generators für die geöffnete Staffel.</summary>
    internal Meinlmassstab Meinlmassstab => sitzung is Plansitzung s ? Verbandsprofil.Massstab(AktiverVerband, s.Staffel) : Meinlmassstab.Standard;

    /// <summary>Holt einen Wert, der angibt, ob sich statt eines guten Plans die Wertung des Meinl-Generators wählen lässt (nicht beim RTTVR und nicht bei „zusammen/im Wechsel mit“).</summary>
    internal bool ParalleleWaehlbar => sitzung is Plansitzung s && !NachVereinswuenschen(s.Staffel) && Verbandsprofil.EinteilungWieMeinl(AktiverVerband) is not null;

    /// <summary>Holt einen Wert, der angibt, ob „Guter Plan“ gilt: die Wahl des Staffelleiters, sonst der Standard des Verbands.</summary>
    internal bool ParalleleBeachten => sitzung is Plansitzung s && !NachVereinswuenschen(s.Staffel) && Verbandsprofil.GuterPlan(AktiverVerband, s.Optionen.ParalleleBeachten);

    /// <summary>Holt den Verband, nach dem die geöffnete Staffel geplant wird: der in der Einrichtung gewählte, sonst der gespeicherte.</summary>
    private Verband AktiverVerband => sitzungsverband ?? GewaehlterVerband;

    /// <summary>Die Startbelegungen des Expertenmodus für die geöffnete Staffel.</summary>
    /// <returns>Die Startbelegungen; leer ohne Staffel.</returns>
    internal IReadOnlyList<Startbelegung> Startbelegungen() => sitzung is Plansitzung s ? StartbelegungenFuer(s) : [];

    /// <summary>Wechselt das Verbandsprofil (Einstellungen): gespeichert und sofort auf die geöffnete Staffel angewendet.</summary>
    /// <param name="verband">Der Verband.</param>
    /// <returns>Erledigt, wenn das Profil gilt.</returns>
    internal Task VerbandWaehlenAsync(Verband verband)
    {
        ArgumentNullException.ThrowIfNull(verband);
        if (sitzung is Plansitzung s)
        {
            return ProfilAnwendenAsync(s, verband, eigeneEinteilung: false, parallele: null);
        }

        VerbandSpeichern(verband);
        return Task.CompletedTask;
    }

    /// <summary>Wählt, ob Spiele zur selben Zeit wie eine Nachbarmannschaft zählen (Einstellungen): gespeichert und sofort angewendet.</summary>
    /// <param name="beachten">Ob sie zählen; <c>null</c> = wie im Verbandsprofil.</param>
    /// <returns><c>true</c>, wenn die Wahl übernommen wurde.</returns>
    internal bool ParalleleWaehlen(bool? beachten)
    {
        if (sitzung is not Plansitzung s)
        {
            return false;
        }

        string bisher = Sitzungstext(VerbandsEinteilung(s));
        bool vomProfil = bisher == Sitzungstext(Stufeneinteilung.FuerStaffel(s.Staffel).Vervollstaendigt());
        try
        {
            // Eine eigene Gewichtung „nicht berücksichtigen“ geht dabei verloren.
            if (beachten == true && s.Optionen.Fuer(MannschaftsKostenart.ParalleleSpiele) == Gewichtung.NichtBeruecksichtigen)
            {
                s.OptionenSpeichern(new KostenartGewichtungsziel(MannschaftsKostenart.ParalleleSpiele).Setzen(s.Optionen, Gewichtung.Normal));
            }

            s.ParalleleSpeichern(beachten == Verbandsprofil.GuterPlan(AktiverVerband, null) ? null : beachten);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            _ = oberflaeche.MeldenAsync("Einstellungen", "Die Optionen konnten nicht gespeichert werden:" + Environment.NewLine + fehler.Message);
            return false;
        }

        s.KostenartenWeglassenFuerDieseSitzung(OhneKostenarten(s));
        if (vomProfil)
        {
            s.KriterienstufenFuerDieseSitzung(Sitzungstext(VerbandsEinteilung(s)));
        }

        NachAenderung(s);
        return true;
    }

    /// <summary>Die Pflicht- und Mindestspiele als Zeilen der Einrichtung.</summary>
    private static List<string> Mindestspielzeilen(IReadOnlyList<Pflichtspielzeit> zeiten) =>
        [.. zeiten.Select(z => string.Create(Deutsch, $"  {z.Bezeichnung}: mindestens {z.Anzahl} {(z.Anzahl == 1 ? "Spiel" : "Spiele")}"))];

    private static List<string> Abstandszeilen(int tage, bool wochenende, int pause) =>
    [
        "Abstände",
        wochenende
            ? "  Höchstens ein Spiel je Woche (Montag bis Sonntag)"
            : string.Create(Deutsch, $"  Mindestens {tage} Tage zwischen zwei Spielen"),
        pause > 0
            ? string.Create(Deutsch, $"  Mindestens {pause} Stunden zwischen Heim- und Auswärtsspiel (sonst ungültiger Termin)")
            : "  Keine Mindestpause zwischen Heim- und Auswärtsspiel",
        string.Empty,
    ];

    /// <summary>
    /// Entfernt die gespeicherte Einteilung, wenn sie von einem anderen Profil stammt oder das Profil wechselt; die gewählte
    /// Wechselregel bleibt.
    /// </summary>
    private static void EinteilungsrestEntfernen(Plansitzung s, bool geaendert)
    {
        if (string.IsNullOrWhiteSpace(s.GespeicherteKriterienstufen))
        {
            return;
        }

        Stufeneinteilung gespeichert = Stufeneinteilung.AusText(s.GespeicherteKriterienstufen);
        string rest = Sitzungstext((Stufeneinteilung.Standard with { Wechsel = gespeichert.Wechsel }).Vervollstaendigt());
        if (rest != s.GespeicherteKriterienstufen && (geaendert || Verbandsprofil.IstEinteilungEinesProfils(gespeichert)))
        {
            s.KriterienstufenSpeichern(rest);
        }
    }

    /// <summary>
    /// Der Punkt „Verbandsprofil“ der Einrichtung: Auswahlliste der Verbände, darunter, was mit dem gewählten gilt und was vom
    /// vorigen gelöscht wird. Das Profil gilt gleich für diese Sitzung; in die Daten der Staffel kommt es erst mit dem Übernehmen.
    /// </summary>
    private Einrichtungsschritt ProfilschrittErstellen(Plansitzung neu, int nummer)
    {
        Verband bisher = GewaehlterVerband;
        sitzungsverband = bisher;
        normalTrotzVereinswuenschen = false;
        abstaendeVomProfil = Verbandsprofil.SindAbstaendeEinesProfils(neu.Optionen.Mindestabstand, neu.Optionen.WochenendeDazwischen, neu.Optionen.MindestpauseHeimAuswaerts);
        ProfilFuerSitzung(neu, HatEigeneEinteilung(neu));
        var schritt = new Einrichtungsschritt(
            nummer,
            "Verbandsprofil",
            Profiltext(neu, geaendert: false),
            Profildetails(neu, geaendert: false),
            Profiloptionen(neu, geaendert: false))
        {
            Verbaende = Verband.Alle,
            GewaehlterVerband = bisher,
        };
        ParalleleZeigen(schritt);
        schritt.Vorwaehlen(0);
        schritt.VerbandGeaendert += (_, _) =>
        {
            // Ein anderer Verband beginnt mit seinem Standard.
            neu.ParalleleFuerDieseSitzung(null);
            ProfilwahlZeigen(neu, schritt);
        };
        schritt.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Einrichtungsschritt.Auswahl))
            {
                ProfilwahlZeigen(neu, schritt);
            }
            else if (e.PropertyName == nameof(Einrichtungsschritt.ParalleleBeachten) && schritt.ParalleleBeachten != ParalleleBeachten)
            {
                neu.ParalleleFuerDieseSitzung(schritt.ParalleleBeachten == Verbandsprofil.GuterPlan(AktiverVerband, null) ? null : schritt.ParalleleBeachten);
                ProfilwahlZeigen(neu, schritt);
            }
        };
        return schritt;
    }

    /// <summary>Nach der Wahl eines anderen Verbands oder Verfahrens: für die Sitzung anwenden und den Punkt neu beschriften.</summary>
    private void ProfilwahlZeigen(Plansitzung s, Einrichtungsschritt schritt)
    {
        if (!ReferenceEquals(s, sitzung) || schritt.GewaehlterVerband is not Verband verband)
        {
            return;
        }

        bool geaendert = verband != GewaehlterVerband;
        bool eigene = HatEigeneEinteilung(s) && !geaendert;
        sitzungsverband = verband;
        normalTrotzVereinswuenschen = !eigene && schritt.Auswahl == 1 && Verbandsprofil.NachVereinswuenschen(s.Staffel);
        ProfilFuerSitzung(s, eigene && schritt.Auswahl == 0);

        // Auch nach dem Übernehmen lässt sich neu wählen; der Punkt ist dann wieder offen und gilt beim Abschließen.
        schritt.Zustand = Schrittzustand.Offen;
        schritt.Neufassen(Profiltext(s, geaendert), Profildetails(s, geaendert), Profiloptionen(s, geaendert));
        ParalleleZeigen(schritt);
    }

    private void ParalleleZeigen(Einrichtungsschritt schritt)
    {
        schritt.ParalleleWaehlbar = ParalleleWaehlbar;
        schritt.ParalleleBeachten = ParalleleBeachten;
    }

    /// <summary>Einrichtung: das gewählte Verbandsprofil übernehmen.</summary>
    private async Task<bool> ProfilschrittUebernehmenAsync(Plansitzung s, Einrichtungsschritt schritt)
    {
        if (!ReferenceEquals(s, sitzung) || schritt.GewaehlterVerband is not Verband verband)
        {
            return false;
        }

        bool eigene = HatEigeneEinteilung(s) && verband == GewaehlterVerband;
        normalTrotzVereinswuenschen = !eigene && schritt.Auswahl == 1 && Verbandsprofil.NachVereinswuenschen(s.Staffel);
        return await ProfilAnwendenAsync(s, verband, eigene && schritt.Auswahl == 0, s.Optionen.ParalleleBeachten).ConfigureAwait(true);
    }

    /// <summary>
    /// Wendet ein Verbandsprofil auf die Staffel an (Peter, 26.12.2026): Reste des vorigen gehen – seine Mindestspiele, Abstände und
    /// Einteilung der Kriterien, bei einem Wechsel auch eine eigene Einteilung und eigene Abstände –, dann gelten die des neuen.
    /// Zeiträume aus click-TT und selbst eingetragene bleiben.
    /// </summary>
    private async Task<bool> ProfilAnwendenAsync(Plansitzung s, Verband verband, bool eigeneEinteilung, bool? parallele)
    {
        bool geaendert = verband != GewaehlterVerband;
        VerbandSpeichern(verband);
        sitzungsverband = verband;
        try
        {
            EinteilungsrestEntfernen(s, geaendert);
            if (geaendert || abstaendeVomProfil)
            {
                abstaendeVomProfil = true;
                s.GespeicherteAbstaendeEntfernen();
            }

            s.ParalleleSpeichern(parallele);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            await oberflaeche.MeldenAsync("Verbandsprofil", "Das Profil konnte nicht gespeichert werden:" + Environment.NewLine + fehler.Message).ConfigureAwait(true);
            return false;
        }

        ProfilFuerSitzung(s, eigeneEinteilung);
        Datenbearbeitung bearbeitung = s.DatenBearbeiten();
        if (s.Staffel.Beginn is DateOnly beginn && s.Staffel.Ende is DateOnly ende
            && bearbeitung.MindestspieleAnwenden(WirksamerVerband(s.Staffel), beginn, ende)
            && !await UebernehmenAsync(s, bearbeitung).ConfigureAwait(true))
        {
            return false;
        }

        NachAenderung(s);
        optionenAnsicht?.Laden();
        return true;
    }

    /// <summary>Ob zur Staffel eine eigene Einteilung der Kriterien gespeichert ist (Expertenmodus) – nicht nur der Rest eines Profils.</summary>
    private bool HatEigeneEinteilung(Plansitzung s) =>
        IstExperte
        && !string.IsNullOrWhiteSpace(s.GespeicherteKriterienstufen)
        && Stufeneinteilung.Lesen(s.GespeicherteKriterienstufen) is Stufeneinteilung gespeichert
        && !Verbandsprofil.IstEinteilungEinesProfils(gespeichert);

    /// <summary>Rechnet in dieser Sitzung mit dem gewählten Profil, ohne etwas zu speichern.</summary>
    private void ProfilFuerSitzung(Plansitzung s, bool eigeneEinteilung)
    {
        if (abstaendeVomProfil)
        {
            ProfilabstaendeSetzen(s);
        }

        s.KostenartenWeglassenFuerDieseSitzung(OhneKostenarten(s));
        s.KriterienstufenFuerDieseSitzung(eigeneEinteilung ? Startbelegung.AusDreiStufen(Stufeneinteilung.AusText(s.GespeicherteKriterienstufen)).Text() : Sitzungstext(VerbandsEinteilung(s)));
    }

    private void ProfilabstaendeSetzen(Plansitzung s)
    {
        (int tage, bool wochenende, int pause) = Verbandsprofil.Abstaende(WirksamerVerband(s.Staffel));
        s.AbstaendeFuerDieseSitzung(tage, wochenende, pause);
    }

    private string Profiltext(Plansitzung s, bool geaendert)
    {
        if (HatEigeneEinteilung(s) && !geaendert)
        {
            return "Nach welchem Verbandsprofil wird geplant? Zu dieser Staffel ist außerdem eine eigene Einteilung der Kriterien gespeichert; ein Wechsel des Profils löscht sie.";
        }

        return Verbandsprofil.NachVereinswuenschen(s.Staffel)
            ? "Nach welchem Verbandsprofil wird geplant? In dieser Staffel gibt es die Wünsche „zusammen mit“ und „im Wechsel mit“. Dafür gibt es ein eigenes Verfahren für die ganze Staffel: Beide Wünsche sind Pflicht, Koppeln und parallele Spiele zählen nicht; B und C zählen zusammen. Abstände und Mindestspiele sind dann immer die des HTTV."
            : "Nach welchem Verbandsprofil wird geplant? Es bestimmt Abstände, Mindestspiele und Kriterien: A muss eingehalten werden, B sind die Wünsche der Vereine, C der Feinschliff.";
    }

    private IReadOnlyList<Einrichtungsoption> Profiloptionen(Plansitzung s, bool geaendert)
    {
        if (HatEigeneEinteilung(s) && !geaendert)
        {
            return
            [
                new Einrichtungsoption("Eigene Einteilung verwenden", "Kriterien wie bei der letzten Verwendung"),
                new Einrichtungsoption("Einteilung des Verbands verwenden", "nur für diese Sitzung; die eigene bleibt gespeichert"),
            ];
        }

        return Verbandsprofil.NachVereinswuenschen(s.Staffel)
            ?
            [
                new Einrichtungsoption("Zusammen/im Wechsel planen", "für die ganze Staffel"),
                new Einrichtungsoption("Normal planen", "nach dem Verbandsprofil, nur für diese Sitzung"),
            ]
            : [];
    }

    private List<string> Profildetails(Plansitzung s, bool geaendert)
    {
        var reste = new List<string>();
        (int Tage, bool Wochenende, int Pause) abstaende = (s.Optionen.Mindestabstand, s.Optionen.WochenendeDazwischen, s.Optionen.MindestpauseHeimAuswaerts);
        if (geaendert && !abstaendeVomProfil)
        {
            abstaende = Verbandsprofil.Abstaende(WirksamerVerband(s.Staffel));
            reste.Add("  Eigene Abstände");
        }

        if (geaendert && HatEigeneEinteilung(s))
        {
            reste.Add("  Eigene Einteilung der Kriterien");
        }

        Datenbearbeitung bearbeitung = s.DatenBearbeiten();
        IReadOnlyList<Pflichtspielzeit> vorher = bearbeitung.Pflichtspielzeiten();
        if (s.Staffel.Beginn is DateOnly beginn && s.Staffel.Ende is DateOnly ende)
        {
            bearbeitung.MindestspieleAnwenden(WirksamerVerband(s.Staffel), beginn, ende);
        }

        IReadOnlyList<Pflichtspielzeit> nachher = bearbeitung.Pflichtspielzeiten();
        reste.AddRange(Mindestspielzeilen([.. vorher.Except(nachher)]));
        List<string> zeilen = Abstandszeilen(abstaende.Tage, abstaende.Wochenende, abstaende.Pause);
        if (Stufeneinteilung.FuerStaffel(s.Staffel).WieMeinl)
        {
            zeilen.AddRange(["Wertung", "  Wie im Meinl-Generator: Seine Strafpunkte für diesen Plan sind vergleichbar", string.Empty]);
        }

        zeilen.Add("Mindestspiele und Pflichtspieltage");
        zeilen.AddRange(nachher.Count == 0 ? ["  keine"] : Mindestspielzeilen(nachher));
        zeilen.Add(string.Empty);
        if (reste.Count > 0)
        {
            zeilen.Add("Wird gelöscht (voriges Profil)");
            zeilen.AddRange(reste);
            zeilen.Add(string.Empty);
        }

        if (Verbandsprofil.NachVereinswuenschen(s.Staffel))
        {
            zeilen.Add("Wünsche der Mannschaften");
            zeilen.AddRange(Vereinswunschpruefung.Zeilen(s.Staffel, s.Optionen).Select(z => "  " + z));
            zeilen.Add(string.Empty);
        }

        zeilen.AddRange(Einteilungszeilen(Stufeneinteilung.FuerStaffel(s.Staffel), s.Optionen));
        return zeilen;
    }

    /// <summary>Ob nach „zusammen mit“ und „im Wechsel mit“ geplant wird: erkannt an den Wünschen und in der Einrichtung nicht abgewählt.</summary>
    private bool NachVereinswuenschen(Staffel staffel) => !normalTrotzVereinswuenschen && Verbandsprofil.NachVereinswuenschen(staffel);

    /// <summary>Der Verband, dessen Abstände und Mindestspiele gelten (<see cref="Verbandsprofil.Wirksam"/>).</summary>
    private Verband WirksamerVerband(Staffel staffel) => Verbandsprofil.Wirksam(AktiverVerband, NachVereinswuenschen(staffel));

    private IReadOnlyList<MannschaftsKostenart> OhneKostenarten(Plansitzung s)
    {
        // Im Expertenmodus lässt sich jede Startbelegung wählen; „Wie Meinl“ gibt parallelen Spielen von sich aus keinen Preis.
        bool? parallele = IstExperte ? true : s.Optionen.ParalleleBeachten;
        return NachVereinswuenschen(s.Staffel) ? Verbandsprofil.OhneBeiVereinswuenschen() : Verbandsprofil.Unberuecksichtigt(AktiverVerband, parallele);
    }

    /// <summary>Die Einteilung des Verfahrens „zusammen/im Wechsel mit“ oder des gewählten Verbands, mit der Wechselregel der Staffel.</summary>
    private Stufeneinteilung VerbandsEinteilung(Plansitzung s)
    {
        if (!IstExperte)
        {
            return VerbandsBasis(s);
        }

        // Der Expertenmodus beginnt mit einer Startbelegung (Peter, 28.12.2026), nach der Wahl in der Einrichtung.
        IReadOnlyList<Startbelegung> start = StartbelegungenFuer(s);
        return ((ParalleleBeachten ? null : start.FirstOrDefault(b => b.Einteilung.WieMeinl)) ?? start[0]).Einteilung.Vervollstaendigt();
    }

    private IReadOnlyList<Startbelegung> StartbelegungenFuer(Plansitzung s) =>
        Startbelegung.Fuer(s.Staffel, s.Optionen, AktiverVerband, normalTrotzVereinswuenschen);

    private Stufeneinteilung VerbandsBasis(Plansitzung s) =>
        ((NachVereinswuenschen(s.Staffel) ? Verbandsprofil.EinteilungNachVereinswuenschen() : Verbandsprofil.Gewaehlt(AktiverVerband, s.Optionen.ParalleleBeachten)) with { Wechsel = Stufeneinteilung.FuerStaffel(s.Staffel).Wechsel }).Vervollstaendigt();

    private void VerbandSpeichern(Verband verband)
    {
        try
        {
            (Programmeinstellungen.Laden(eigeneBasis) with { VerbandKennung = verband.Kennung }).Speichern(eigeneBasis);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            Statuszeile = "Das Verbandsprofil ließ sich nicht speichern: " + fehler.Message;
        }
    }
}
