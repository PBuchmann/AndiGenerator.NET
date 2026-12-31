// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using K = AndiGenerator.Engine.Inseln.Kostenkriterium;

namespace AndiGenerator.Application;

/// <summary>
/// Die Einteilung der Kriterien in A, B und C je Verband (Peter, 20.12.2026; Doku/VERBANDSPROFILE.md). Der RTTVR hat die
/// Standardeinteilung. Für die Verbände des Meinl-Generators gilt dessen Einteilung: schwere Verletzungen in A, leichte in B
/// oder C. Kriterien, die Meinl für einen Verband nicht prüft, zählen dort nicht (<see cref="Unberuecksichtigt(Verband)"/>).
/// Dort stehen alle Sperrtermine in A (DTTB seit 22.12.2026, die übrigen seit 25.12.2026), auch die von Mannschaften mit vielen:
/// Meinl wertet jedes Spiel auf einem Sperrtermin als schwere Verletzung. Der Mindestabstand ist überall ein Wunsch.
/// </summary>
public static class Verbandsprofil
{
    private static readonly K[] Vorn = [K.WechselFenster, K.WechselSerie];

    /// <summary>Die Einteilung der Kriterien für einen Verband.</summary>
    /// <param name="verband">Der Verband.</param>
    /// <returns>Die vollständige Einteilung.</returns>
    public static Stufeneinteilung Einteilung(Verband verband)
    {
        ArgumentNullException.ThrowIfNull(verband);
        return verband.Kennung switch
        {
            "bttv" => Bilden(
                [K.VereinsinterneSpieleAmAnfang, K.Hallenbelegung, K.Heimkoppel, K.Sperrtermine, K.SperrtermineViele, K.SechzigKilometerRegel],
                [K.Auswaertskoppel, K.HeimkoppelWennMoeglich, K.UngleichHeimAuswaerts, K.DreiTageAbstand, K.ParalleleSpiele],
                [K.Pflichtspieltage, K.GleicheHeimtermine, K.Ausweichtermine]),
            "battv" => Bilden(
                [K.VereinsinterneSpieleAmAnfang, K.Hallenbelegung, K.Pflichtspieltage, K.GleicheHeimtermine, K.Sperrtermine, K.SperrtermineViele, K.SechzigKilometerRegel],
                [K.UngleichHeimAuswaerts, K.DreiTageAbstand, K.Ausweichtermine],
                [K.ParalleleSpiele, K.Heimkoppel, K.HeimkoppelWennMoeglich, K.Auswaertskoppel]),
            "dttb" => Bilden(
                [K.VereinsinterneSpieleAmAnfang, K.Hallenbelegung, K.Pflichtspieltage, K.Heimkoppel, K.Sperrtermine, K.SperrtermineViele, K.SechzigKilometerRegel],
                [K.Auswaertskoppel, K.HeimkoppelWennMoeglich, K.UngleichHeimAuswaerts, K.DreiTageAbstand, K.Ausweichtermine],
                [K.ParalleleSpiele, K.GleicheHeimtermine]),
            "httv" => Bilden(
                [K.VereinsinterneSpieleAmAnfang, K.Hallenbelegung, K.Pflichtspieltage, K.GleicheHeimtermine, K.Sperrtermine, K.SperrtermineViele, K.SechzigKilometerRegel],
                [K.UngleichHeimAuswaerts, K.DreiTageAbstand, K.Ausweichtermine],
                [K.ParalleleSpiele, K.Heimkoppel, K.HeimkoppelWennMoeglich, K.Auswaertskoppel]),
            "ttvwh" => Bilden(
                [K.VereinsinterneSpieleAmAnfang, K.Hallenbelegung, K.Heimkoppel, K.Sperrtermine, K.SperrtermineViele, K.SechzigKilometerRegel],
                [K.Auswaertskoppel, K.HeimkoppelWennMoeglich, K.UngleichHeimAuswaerts, K.DreiTageAbstand],
                [K.Pflichtspieltage, K.ParalleleSpiele, K.GleicheHeimtermine, K.Ausweichtermine]),
            _ => Stufeneinteilung.Standard.Vervollstaendigt(),
        };
    }

    /// <summary>
    /// Ob beim Plan „Heim und Auswärts im Wechsel“ der Wechsel auch vor den Koppeln steht (Peter, 26.12.2026): nur beim RTTVR. In der
    /// Verbandsliga Süd-West kosteten 6 erfüllte Heimkoppeln mehr 14 Verstöße beim Wechsel und 15 Spiele auf Sperrterminen, und der Plan
    /// war kaum anders als „Ausgewogen“. Bei den übrigen Verbänden und in allen anderen Plänen gehen die Koppeln vor.
    /// </summary>
    /// <param name="verband">Der Verband.</param>
    /// <returns><c>true</c> beim RTTVR.</returns>
    public static bool WechselVorKoppeln(Verband verband)
    {
        ArgumentNullException.ThrowIfNull(verband);
        return verband == Verband.Rttvr;
    }

    /// <summary>
    /// Ob die Staffel nach „zusammen mit“ und „im Wechsel mit“ geplant wird (Peter, 25.12.2026): Im HTTV ist das ein eigenes Verfahren,
    /// immer für die ganze Staffel. Erkannt an den Wünschen in der click-TT-Datei.
    /// </summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <returns><c>true</c>, wenn eine Mannschaft einen solchen Wunsch hat.</returns>
    public static bool NachVereinswuenschen(Staffel staffel)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        return staffel.Mannschaften.SelectMany(m => m.Nachbarmannschaften).Any(n => n.Wunsch != Vereinswunsch.Keiner);
    }

    /// <summary>
    /// Die Einteilung für eine Planung nach „zusammen mit“ und „im Wechsel mit“ (<see cref="NachVereinswuenschen"/>), gleich für alle
    /// Verbände: Beide Wünsche und die Sperrtermine sind Pflicht; Wünsche sind Ausweichtermine, gleich viele Heim- und Auswärtsspiele und
    /// der Mindestabstand. Koppeln und parallele Spiele zählen nicht (<see cref="OhneBeiVereinswuenschen"/>). Nach der Pflicht wird mit den
    /// Preisen des Meinl-Generators gewertet (<see cref="Meinlwertung"/>).
    /// </summary>
    /// <returns>Die vollständige Einteilung.</returns>
    public static Stufeneinteilung EinteilungNachVereinswuenschen() => Bilden(
        [K.VereinsinterneSpieleAmAnfang, K.Hallenbelegung, K.Pflichtspieltage, K.GleicheHeimtermine, K.Sperrtermine, K.SperrtermineViele, K.SechzigKilometerRegel],
        [K.Ausweichtermine, K.UngleichHeimAuswaerts, K.DreiTageAbstand],
        [K.ParalleleSpiele, K.Heimkoppel, K.HeimkoppelWennMoeglich, K.Auswaertskoppel]) with { Meinl = Meinlwerte.JeWoche };

    /// <summary>
    /// Die Einteilung, mit der nach der Pflicht nur die Preise des Meinl-Generators zählen (Peter, 27.12.2026: „alle Verbände außer RTTVR
    /// dürfen gerne wie Meinl bewertet werden“), solange der Staffelleiter keinen guten Plan für die Vereine wählt (<see cref="Gewaehlt"/>),
    /// und nur, wo die Preise ermittelt sind.
    /// </summary>
    /// <param name="verband">Der Verband.</param>
    /// <returns>Die Einteilung, oder <c>null</c>, solange die Wertung des Verbands nicht bekannt ist.</returns>
    public static Stufeneinteilung? EinteilungWieMeinl(Verband verband)
    {
        ArgumentNullException.ThrowIfNull(verband);
        return verband.Kennung switch
        {
            "battv" => Einteilung(verband) with { Meinl = Meinlwerte.Mindestabstand, MeinlHoechstpause = 21 },
            "httv" => Einteilung(verband) with { Meinl = Meinlwerte.JeWoche },
            "bttv" or "dttb" or "ttvwh" => Einteilung(verband) with { Meinl = Meinlwerte.Mindestabstand },
            _ => null,
        };
    }

    /// <summary>Der Maßstab der Punkte im Meinl-Generator für eine Klasse (28.12.2026).</summary>
    /// <param name="verband">Der Verband.</param>
    /// <param name="staffel">Die Staffel: In BTTV, DTTB und TTVWH kosten leichte Verstöße in Klassen mit Koppelterminen weniger.</param>
    /// <returns>Der Maßstab.</returns>
    public static Meinlmassstab Massstab(Verband verband, Staffel staffel)
    {
        ArgumentNullException.ThrowIfNull(verband);
        return verband.Kennung switch
        {
            _ when NachVereinswuenschen(staffel) => Meinlmassstab.Standard,
            "bttv" => Meinlmassstab.Bttv(HatKoppeln(staffel)),
            "dttb" => Meinlmassstab.Dttb(HatKoppeln(staffel)),
            "ttvwh" => Meinlmassstab.Ttvwh(HatKoppeln(staffel)),
            _ => Meinlmassstab.Standard,
        };
    }

    /// <summary>Ob eine Mannschaft der Klasse Koppeltermine oder Auswärtskoppeln hat.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <returns><c>true</c>, wenn es welche gibt.</returns>
    public static bool HatKoppeln(Staffel staffel)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        return staffel.Mannschaften.Any(m => m.Auswaertskoppeln.Count > 0 || m.Heimspieltermine.Any(h => h.Koppelung != Terminkoppelung.Keine));
    }

    /// <summary>
    /// Die Einteilung nach der Wahl des Staffelleiters (Peter, 28.12.2026): Beachtet er parallele Spiele, ein guter Plan für die Vereine
    /// mit ihnen und dem Mindestabstand unter den Wünschen; sonst die Wertung des Meinl-Generators, damit sich die Pläne vergleichen
    /// lassen, oder die Einteilung des Verbands, wo diese Wertung nicht bekannt ist.
    /// </summary>
    /// <param name="verband">Der Verband.</param>
    /// <param name="paralleleBeachten">Ob parallele Spiele zählen; <c>null</c> = wie beim Verband.</param>
    /// <returns>Die Einteilung.</returns>
    public static Stufeneinteilung Gewaehlt(Verband verband, bool? paralleleBeachten) => GuterPlan(verband, paralleleBeachten)
        ? MitVorrang(MitParallelen(Einteilung(verband), true), verband)
        : EinteilungWieMeinl(verband) ?? Einteilung(verband);

    /// <summary>
    /// Der Verband, dessen Abstände und Mindestspiele gelten: beim Verfahren „zusammen/im Wechsel mit“ immer der HTTV, auch wenn ein
    /// anderer gewählt ist (Peter, 25.12.2026) – dafür ist die Wertung ermittelt.
    /// </summary>
    /// <param name="gewaehlt">Der gewählte Verband.</param>
    /// <param name="nachVereinswuenschen">Ob nach „zusammen mit“ und „im Wechsel mit“ geplant wird.</param>
    /// <returns>Der Verband.</returns>
    public static Verband Wirksam(Verband gewaehlt, bool nachVereinswuenschen) => nachVereinswuenschen ? Verband.Finden("httv") : gewaehlt;

    /// <summary>Die Kostenarten, die bei einer Planung nach „zusammen mit“ und „im Wechsel mit“ nicht zählen.</summary>
    /// <returns>Die Kostenarten.</returns>
    public static IReadOnlyList<MannschaftsKostenart> OhneBeiVereinswuenschen() =>
        [MannschaftsKostenart.ParalleleSpiele, MannschaftsKostenart.Heimkoppel, MannschaftsKostenart.Auswaertskoppel];

    /// <summary>
    /// Die Kostenarten, die der Verband nicht prüft (Peter, 22.12.2026; vorher standen sie ganz hinten in C): Sie werden weder
    /// gerechnet noch angezeigt. Pflichtspieltage bleiben überall, auch bei BTTV und TTVWH: Sie zählen nur, wenn in der Staffel welche
    /// eingetragen sind, und dürfen dann nicht stillschweigend wegfallen.
    /// </summary>
    /// <param name="verband">Der Verband.</param>
    /// <returns>Die Kostenarten; leer beim RTTVR.</returns>
    public static IReadOnlyList<MannschaftsKostenart> Unberuecksichtigt(Verband verband)
    {
        ArgumentNullException.ThrowIfNull(verband);
        return verband.Kennung switch
        {
            "bttv" => [MannschaftsKostenart.GleicheHeimtermine, MannschaftsKostenart.Ausweichtermine],
            "battv" or "httv" => [MannschaftsKostenart.ParalleleSpiele, MannschaftsKostenart.Heimkoppel, MannschaftsKostenart.Auswaertskoppel],
            "dttb" => [MannschaftsKostenart.ParalleleSpiele, MannschaftsKostenart.GleicheHeimtermine],
            "ttvwh" => [MannschaftsKostenart.ParalleleSpiele, MannschaftsKostenart.GleicheHeimtermine, MannschaftsKostenart.Ausweichtermine],
            _ => [],
        };
    }

    /// <summary>Wie <see cref="Unberuecksichtigt(Verband)"/>, mit der Wahl des Staffelleiters für parallele Spiele.</summary>
    /// <param name="verband">Der Verband.</param>
    /// <param name="paralleleBeachten">Ob parallele Spiele zählen; <c>null</c> = wie beim Verband.</param>
    /// <returns>Die Kostenarten.</returns>
    public static IReadOnlyList<MannschaftsKostenart> Unberuecksichtigt(Verband verband, bool? paralleleBeachten)
    {
        ArgumentNullException.ThrowIfNull(verband);
        IEnumerable<MannschaftsKostenart> uebrige = Unberuecksichtigt(verband).Where(a => a != MannschaftsKostenart.ParalleleSpiele);
        return [.. verband.Kennung == "bttv" || GuterPlan(verband, paralleleBeachten) ? uebrige : uebrige.Prepend(MannschaftsKostenart.ParalleleSpiele)];
    }

    /// <summary>
    /// Ob ein guter Plan für die Vereine gesucht wird statt eines, der sich mit denen des Meinl-Generators vergleichen lässt (Peter,
    /// 28.12.2026: in allen Klassen vorausgewählt). Beim RTTVR immer, der Meinl-Generator kennt ihn nicht.
    /// </summary>
    /// <param name="verband">Der Verband.</param>
    /// <param name="gewaehlt">Die Wahl des Staffelleiters; <c>null</c> = nichts gewählt.</param>
    /// <returns><c>true</c> für einen guten Plan.</returns>
    public static bool GuterPlan(Verband verband, bool? gewaehlt)
    {
        ArgumentNullException.ThrowIfNull(verband);
        return verband == Verband.Rttvr || gewaehlt != false;
    }

    /// <summary>
    /// Ob Spiele zur selben Zeit wie eine Nachbarmannschaft beim Verband zählen, wenn der Staffelleiter nichts wählt (Peter, 27.12.2026:
    /// „Standard wie Meinl“). Im BaTTV und HTTV zeigt Meinl sie an, berechnet aber keine Punkte; DTTB und TTVWH prüfen sie nicht.
    /// </summary>
    /// <param name="verband">Der Verband.</param>
    /// <returns><c>true</c>, wenn sie zählen.</returns>
    public static bool ParalleleZaehlen(Verband verband) => !Unberuecksichtigt(verband).Contains(MannschaftsKostenart.ParalleleSpiele);

    /// <summary>
    /// Stellt lange Serien und zu enge Spiele beim „Besten Plan“ vor die parallelen Spiele (Peter, 28.12.2026), nicht beim RTTVR: Ihm sind
    /// die Wechsel mit den Nachbarmannschaften wichtig.
    /// </summary>
    /// <param name="einteilung">Die Einteilung mit parallelen Spielen unter den Wünschen.</param>
    /// <param name="verband">Der Verband.</param>
    /// <returns>Dieselbe Einteilung mit diesem Vorrang.</returns>
    public static Stufeneinteilung MitVorrang(Stufeneinteilung einteilung, Verband verband)
    {
        ArgumentNullException.ThrowIfNull(einteilung);
        return verband == Verband.Rttvr ? einteilung : einteilung with { Vorrang = Vorgabenvorrang.VorParallelen };
    }

    /// <summary>Stellt parallele Spiele zu den Wünschen der Vereine, wenn der Staffelleiter sie beachten will und der Verband sie nicht prüft.</summary>
    /// <param name="einteilung">Die Einteilung des Verbands.</param>
    /// <param name="paralleleBeachten">Ob parallele Spiele zählen; <c>null</c> = wie beim Verband.</param>
    /// <returns>Die Einteilung.</returns>
    public static Stufeneinteilung MitParallelen(Stufeneinteilung einteilung, bool? paralleleBeachten)
    {
        ArgumentNullException.ThrowIfNull(einteilung);
        return paralleleBeachten == true && einteilung.StufeVon(K.ParalleleSpiele) == Stufe.C
            ? einteilung with { B = [K.ParalleleSpiele, .. einteilung.B], C = [.. einteilung.C.Where(k => k != K.ParalleleSpiele)] }
            : einteilung;
    }

    /// <summary>
    /// Die Abstände zwischen zwei Spielen einer Mannschaft je Verband (Peter, 20.12.2026; Voreinstellungen des Meinl-Generators):
    /// mindestens 5 Tage, beim HTTV statt dessen höchstens ein Spiel je Woche, und 14 Stunden zwischen Heim- und Auswärtsspiel; der
    /// RTTVR wie bisher 4 Tage (höchstens drei dazwischen) ohne Mindestpause.
    /// </summary>
    /// <param name="verband">Der Verband.</param>
    /// <returns>Mindestabstand in Tagen, ob höchstens ein Spiel je Woche sein soll, und die Mindestpause in Stunden.</returns>
    public static (int Mindestabstand, bool WochenendeDazwischen, int MindestpauseHeimAuswaerts) Abstaende(Verband verband)
    {
        ArgumentNullException.ThrowIfNull(verband);
        return verband.Kennung switch
        {
            "httv" => (5, true, 14),
            "bttv" or "battv" or "dttb" or "ttvwh" => (5, false, 14),
            _ => (Berechnungsoptionen.StandardMindestabstand, false, 0),
        };
    }

    /// <summary>Ob die Abstände die eines Verbandsprofils sind (nicht vom Staffelleiter eingestellt): Sie wechseln mit dem Profil.</summary>
    /// <param name="mindestabstand">Mindestabstand in Tagen.</param>
    /// <param name="wochenendeDazwischen">Höchstens ein Spiel je Woche.</param>
    /// <param name="mindestpause">Mindestpause zwischen Heim- und Auswärtsspiel in Stunden.</param>
    /// <returns><c>true</c>, wenn ein Verband genau diese Abstände hat.</returns>
    public static bool SindAbstaendeEinesProfils(int mindestabstand, bool wochenendeDazwischen, int mindestpause) =>
        Verband.Alle.Any(v => Abstaende(v) == (mindestabstand, wochenendeDazwischen, mindestpause));

    /// <summary>
    /// Ob eine gespeicherte Einteilung der Kriterien die eines Verbandsprofils ist, bis auf die Wechselregel (ein Rest aus einem
    /// früheren Profil, keine eigene Einteilung des Staffelleiters).
    /// </summary>
    /// <param name="einteilung">Die gespeicherte Einteilung.</param>
    /// <returns><c>true</c>, wenn ein Verband genau so einteilt.</returns>
    public static bool IstEinteilungEinesProfils(Stufeneinteilung einteilung)
    {
        ArgumentNullException.ThrowIfNull(einteilung);

        // Wo die 60-km-Regel steht, zählt dabei nicht: Bis zum 31.12.2026 stand sie in jedem Profil in C.
        static string Text(Stufeneinteilung e) => (e.Vervollstaendigt() with
        {
            A = [.. e.Vervollstaendigt().A.Where(k => k != K.SechzigKilometerRegel)],
            C = [.. e.Vervollstaendigt().C.Where(k => k != K.SechzigKilometerRegel)],
        }).Text();
        string text = Text(einteilung);
        return Verband.Alle.Select(Einteilung)
            .Concat(Verband.Alle.Select(v => MitParallelen(Einteilung(v), true)))
            .Concat(Verband.Alle.Select(EinteilungWieMeinl).OfType<Stufeneinteilung>())
            .Append(EinteilungNachVereinswuenschen())
            .Any(p => Text(p with { Wechsel = einteilung.Wechsel, Vorrang = einteilung.Vorrang }) == text);
    }

    /// <summary>
    /// Die Mindestspiele des Verbands als Pflichtspielzeiten (Peter, 20.12.2026; Voreinstellungen des Meinl-Generators): DTTB und
    /// HTTV je Zweimonatsblock (September/Oktober bis März/April) 3 Spiele, BaTTV je Monat (Oktober und April 2, sonst 1). Jeder
    /// Zeitraum ist auf die Saison begrenzt; ohne Mindestspiele (RTTVR, BTTV, TTVWH) ist die Liste leer.
    /// </summary>
    /// <param name="verband">Der Verband.</param>
    /// <param name="beginn">Erster Tag der Saison.</param>
    /// <param name="ende">Letzter Tag der Saison.</param>
    /// <returns>Die Zeiträume, nach Beginn geordnet.</returns>
    public static IReadOnlyList<Pflichtspielzeit> Mindestspielzeiten(Verband verband, DateOnly beginn, DateOnly ende)
    {
        ArgumentNullException.ThrowIfNull(verband);
        (int Monat, int Monate, int Anzahl)[] bloecke = verband.Kennung switch
        {
            "dttb" or "httv" => [(9, 2, 3), (11, 2, 3), (1, 2, 3), (3, 2, 3)],
            "battv" => [(9, 1, 1), (10, 1, 2), (11, 1, 1), (12, 1, 1), (1, 1, 1), (2, 1, 1), (3, 1, 1), (4, 1, 2)],
            _ => [],
        };
        var zeiten = new List<Pflichtspielzeit>();
        for (int jahr = beginn.Year; jahr <= ende.Year; jahr++)
        {
            foreach ((int monat, int monate, int anzahl) in bloecke)
            {
                var von = new DateOnly(jahr, monat, 1);
                DateOnly bis = von.AddMonths(monate).AddDays(-1);
                if (bis >= beginn && von <= ende)
                {
                    zeiten.Add(new Pflichtspielzeit(von < beginn ? beginn : von, bis > ende ? ende : bis, anzahl));
                }
            }
        }

        return zeiten.OrderBy(z => z.Von).ToList();
    }

    /// <summary>
    /// Die Pflichtspielzeiten ohne die Mindestspiele anderer Verbände (22.12.2026): Nach einem Wechsel des Verbands blieben sie in den
    /// gespeicherten Korrekturen stehen und galten zusätzlich. Entfernt wird nur ein vollständiger Satz eines anderen Verbands.
    /// </summary>
    /// <param name="vorhanden">Die eingetragenen Pflichtspielzeiten.</param>
    /// <param name="verband">Der gewählte Verband.</param>
    /// <param name="beginn">Erster Tag der Saison.</param>
    /// <param name="ende">Letzter Tag der Saison.</param>
    /// <returns>Die Pflichtspielzeiten, die bleiben.</returns>
    public static IReadOnlyList<Pflichtspielzeit> OhneAndereVerbaende(IReadOnlyList<Pflichtspielzeit> vorhanden, Verband verband, DateOnly beginn, DateOnly ende)
    {
        ArgumentNullException.ThrowIfNull(vorhanden);
        HashSet<Pflichtspielzeit> fremde = [];
        foreach (Verband anderer in Verband.Alle)
        {
            IReadOnlyList<Pflichtspielzeit> satz = Mindestspielzeiten(anderer, beginn, ende);
            if (satz.All(vorhanden.Contains))
            {
                fremde.UnionWith(satz);
            }
        }

        fremde.ExceptWith(Mindestspielzeiten(verband, beginn, ende));
        return [.. vorhanden.Where(z => !fremde.Contains(z))];
    }

    /// <summary>
    /// Bildet eine Einteilung: A und B wie genannt, C beginnt mit dem Heim-/Auswärtswechsel und folgt dann der Reihenfolge des
    /// <see cref="Stufeneinteilung.Standard"/>; die nicht geprüften Kriterien stehen ganz hinten.
    /// </summary>
    private static Stufeneinteilung Bilden(K[] a, K[] b, K[] hinten)
    {
        List<K> c = [.. Vorn, .. Stufeneinteilung.Standard.Vervollstaendigt().C, .. Stufeneinteilung.Standard.A, .. Stufeneinteilung.Standard.B];
        c = c.Distinct().Where(k => !a.Contains(k) && !b.Contains(k) && !hinten.Contains(k)).Concat(hinten).ToList();
        return new Stufeneinteilung(a, b, c).Vervollstaendigt();
    }
}
