// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Einteilung der Kriterien in die Stufen A, B und C für den Automodus; der Staffelleiter legt sie selbst fest (Vorgabe
/// Peter). Die Reihenfolge innerhalb von C ist die Wichtigkeit: Beim Glätten wird beim ersten C-Kriterium begonnen. Nicht
/// genannte Kriterien gehören zu C und kommen nach den genannten in der Reihenfolge von <see cref="Standard"/>. Kriterien ohne
/// Anzahl (Spieltagslänge und -überlappung) gehören immer zu C.
/// </summary>
/// <param name="A">Kriterien der Stufe A.</param>
/// <param name="B">Kriterien der Stufe B.</param>
/// <param name="C">Kriterien der Stufe C, wichtigstes zuerst.</param>
public sealed record Stufeneinteilung(IReadOnlyList<Kostenkriterium> A, IReadOnlyList<Kostenkriterium> B, IReadOnlyList<Kostenkriterium> C)
{
    /// <summary>So viele Tage zu langer Pausen zählen im Feinschliff wie ein gewöhnlicher Verstoß (siehe <see cref="Feingewicht"/>).</summary>
    public const int Verstossgewicht = 4;

    /// <summary>
    /// Was ein Kriterium aus <see cref="Voran"/> wiegt: so viel wie hundert lange Serien. So viele hat kein brauchbarer Plan, also gibt der
    /// Löser dafür nie eine Koppel auf.
    /// </summary>
    public const int Vorangewicht = 5000;

    /// <summary>Anzahl der Kriterien.</summary>
    public static readonly int AnzahlKriterien = Enum.GetValues<Kostenkriterium>().Length;

    /// <summary>
    /// Namen entfernter Kriterien, die gespeicherte Einteilungen noch nennen dürfen (sie werden überlesen): die
    /// Heim/Auswärts-Bilanz (27.–29.10.2026, ersetzt durch den steigend zählenden Wechsel H/A).
    /// </summary>
    private static readonly string[] Entfernt = ["HeimAuswaertsBilanz"];

    /// <summary>Umbenannte Kriterien: Die „Serie über 3“ vom 30.11.2026 ist der Heim/Auswärts-Wechsel im Fenster (01.12.2026).</summary>
    private static readonly Dictionary<string, Kostenkriterium> Umbenannt = new(StringComparer.OrdinalIgnoreCase)
    {
        ["LangeSerie"] = Kostenkriterium.WechselFenster,
    };

    /// <summary>
    /// Gets die Standard-Einteilung (vereinsinterne Spiele am Anfang zuerst – die Wettspielordnung setzt sie voraus): A
    /// vereinsinterne Spiele am Anfang, Hallenbelegung, Pflichtspieltage, Auswärtskoppel, Sperrtermine (von Mannschaften mit
    /// wenigen, Peter, 15.12.2026: Meinl sieht sie als Pflicht), kein Spiel unter der Woche bei Gegnern, für die das gesperrt ist (60-km-Regel,
    /// Peter, 31.12.2026, ebenso); B parallele Spiele, Heimkoppel (unbedingt), Sperrtermine von
    /// Mannschaften mit vielen (<see cref="Sperrterminregel"/>), Ausweichtermine; C nach Wichtigkeit: Heim/Auswärts-Wechsel
    /// im Fenster, Heim/Auswärts ausgeglichen, Abstände, Spielverteilung, übrige (Heimkoppel „wenn möglich“ nach den gleichen Heimterminen), zuletzt die
    /// Spieltage. Vorgabe Peter: Auswärtskoppel nach A, parallele Spiele nach B, Heimkoppel „wenn möglich“ nach C.
    /// </summary>
    public static Stufeneinteilung Standard { get; } = new(
        [Kostenkriterium.VereinsinterneSpieleAmAnfang, Kostenkriterium.Hallenbelegung, Kostenkriterium.Pflichtspieltage, Kostenkriterium.Auswaertskoppel, Kostenkriterium.Sperrtermine, Kostenkriterium.SechzigKilometerRegel],
        [Kostenkriterium.ParalleleSpiele, Kostenkriterium.Heimkoppel, Kostenkriterium.SperrtermineViele, Kostenkriterium.Ausweichtermine],
        [
            Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie, Kostenkriterium.UngleichHeimAuswaerts, Kostenkriterium.DreiTageAbstand,
            Kostenkriterium.ZweiSpieleProWoche, Kostenkriterium.Spielverteilung, Kostenkriterium.AbstandHeimAuswaerts,
            Kostenkriterium.GleicheHeimtermine, Kostenkriterium.HeimkoppelWennMoeglich,
            Kostenkriterium.Setzliste, Kostenkriterium.Spieltaglaenge,
            Kostenkriterium.Spieltagueberlappung, Kostenkriterium.LetzterSpieltagLaenge, Kostenkriterium.LetzterSpieltagUeberlappung,
        ]);

    /// <summary>
    /// Gets die Einteilung des normalen Modus: wie <see cref="Standard"/>, der Heim/Auswärts-Wechsel vorn in C nach beiden
    /// Wechselregeln (<see cref="Wechsel"/>).
    /// </summary>
    public static Stufeneinteilung Normalmodus => Standard;

    /// <summary>
    /// Holt die Wünsche, die der Löser zusammen mit den wichtigsten Vorgaben senkt, aber immer vor ihnen (01.01.2027, nur für seine Rechnung,
    /// nicht gespeichert): Nacheinander bewies er in der Verbandsliga Süd-West auf zwei CPUs auch nach sechs Minuten nicht, wie viele Koppeln
    /// gehen, zusammen ist der beste Plan für Koppeln, Serien und enge Spiele nach zwei bis drei Minuten bewiesen.
    /// </summary>
    public IReadOnlyCollection<Kostenkriterium> Voran { get; init; } = [];

    /// <summary>
    /// Gets die gewählte Wechselregel (Peter, 14.12.2026): <see cref="Wechselregel.Automatisch"/> wählt nach der Klasse
    /// (<see cref="Wechselregeln.Wirksam"/>). Gespeichert als <c>W:Streng</c> bzw. <c>W:Fenster</c> am Ende des Texts.
    /// </summary>
    public Wechselregel Wechsel { get; init; }

    /// <summary>Gets, was unter den Vorgaben vorgeht; gespeichert als <c>V:VorParallelen</c> am Ende des Texts.</summary>
    public Vorgabenvorrang Vorrang { get; init; }

    /// <summary>
    /// Gets a value indicating whether die Verstöße gleichmäßig auf die Mannschaften verteilt werden sollen (<see cref="Gerechtigkeit"/>);
    /// gespeichert als <c>G:Ja</c> am Ende des Texts.
    /// </summary>
    public bool Gerecht { get; init; }

    /// <summary>
    /// Gets a value indicating whether nach den Preisen des Meinl-Generators gewertet wird (<see cref="Meinlwertung"/>, Peter, 25.12.2026;
    /// nur beim Verfahren „zusammen/im Wechsel mit“); gespeichert als <c>M:Ja</c> am Ende des Texts.
    /// </summary>
    public bool WieMeinl => Meinl != Meinlwerte.Nein;

    /// <summary>
    /// Gets ob und mit welchen Preisen für enge Spiele wie im Meinl-Generator gewertet wird; gespeichert als <c>M:Ja</c> (je Woche) oder
    /// mit der Höchstpause (Mindestabstand).
    /// </summary>
    public Meinlwerte Meinl { get; init; }

    /// <summary>
    /// Gets die Tage, über denen eine Pause in der Wertung des Meinl-Generators zählt: 14, beim BaTTV 21 (Peter, 27.12.2026), mit
    /// Mindestabstand gespeichert als <c>M:21</c>.
    /// </summary>
    public int MeinlHoechstpause { get; init; } = Meinlwertung.StandardHoechstpause;

    /// <summary>
    /// Gets die Kriterien der Stufe C (Güte) mit ihren Punkten je Verstoß, wenn die Einteilung vier Stufen hat (Peter, 28.12.2026); was sonst
    /// in <see cref="C"/> steht, ist dann Stufe D (Feinschliff). <c>null</c> = drei Stufen. Gespeichert als <c>Q:WechselSerie=50,…</c>.
    /// </summary>
    public Punktliste? Guete { get; init; }

    /// <summary>Gets geänderte Punkte im Feinschliff, oder <c>null</c> für die üblichen; gespeichert als <c>F:WechselFenster=6,…</c>.</summary>
    public Punktliste? Feinschliff { get; init; }

    /// <summary>Gets a value indicating whether die Einteilung den Feinschliff als Stufe D trennt.</summary>
    public bool VierStufen => Guete is not null;

    /// <summary>
    /// Die Einteilung einer Staffel: die gespeicherte, sonst der <see cref="Standard"/>. Der Heim/Auswärts-Wechsel steht nach beiden
    /// Wechselregeln vorn in C (Peter, 14.12.2026: als Wunsch in B tauschte die Suche Sperrtermine gegen Wechsel).
    /// </summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <returns>Die vollständige Einteilung.</returns>
    public static Stufeneinteilung FuerStaffel(Staffel staffel)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        return string.IsNullOrWhiteSpace(staffel.Kriterienstufen)
            ? Standard.Vervollstaendigt()
            : AusText(staffel.Kriterienstufen).Vervollstaendigt();
    }

    /// <summary>Liest eine Einteilung wie <c>A:Hallenbelegung,ParalleleSpiele;B:Sperrtermine;C:DreiTageAbstand,Spielverteilung</c>.</summary>
    /// <param name="text">Der Text; nicht genannte Kriterien gehören zu C.</param>
    /// <returns>Die Einteilung; <c>null</c>, wenn der Text ungültig ist.</returns>
    public static Stufeneinteilung? Lesen(string text)
    {
        var listen = new List<Kostenkriterium>[] { [], [], [] };
        Wechselregel wechsel = Wechselregel.Automatisch;
        Vorgabenvorrang vorrang = Vorgabenvorrang.Gleich;
        bool gerecht = false;
        Meinlwerte meinl = Meinlwerte.Nein;
        int hoechstpause = Meinlwertung.StandardHoechstpause;
        Punktliste? guete = null;
        Punktliste? feinschliff = null;
        foreach (string teil in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (teil.StartsWith("Q:", StringComparison.OrdinalIgnoreCase) || teil.StartsWith("F:", StringComparison.OrdinalIgnoreCase))
            {
                if (Punktliste.Lesen(teil[2..]) is not { } punkte)
                {
                    return null;
                }

                (guete, feinschliff) = char.ToUpperInvariant(teil[0]) == 'Q' ? (punkte, feinschliff) : (guete, punkte);
                continue;
            }

            if (teil.Equals("G:Ja", StringComparison.OrdinalIgnoreCase))
            {
                gerecht = true;
                continue;
            }

            if (teil.Equals("M:Ja", StringComparison.OrdinalIgnoreCase))
            {
                meinl = Meinlwerte.JeWoche;
                continue;
            }

            string[] paar = teil.Split(':', 2);
            if (paar.Length == 2 && paar[0].Trim().Equals("M", StringComparison.OrdinalIgnoreCase))
            {
                if (!int.TryParse(paar[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out hoechstpause) || hoechstpause == 0)
                {
                    return null;
                }

                meinl = Meinlwerte.Mindestabstand;
                continue;
            }

            if (paar.Length == 2 && paar[0].Trim().Equals("W", StringComparison.OrdinalIgnoreCase))
            {
                if (!Enum.TryParse(paar[1].Trim(), true, out wechsel) || !Enum.IsDefined(wechsel))
                {
                    return null;
                }

                continue;
            }

            if (paar.Length == 2 && paar[0].Trim().Equals("V", StringComparison.OrdinalIgnoreCase))
            {
                if (!Enum.TryParse(paar[1].Trim(), true, out vorrang) || !Enum.IsDefined(vorrang))
                {
                    return null;
                }

                continue;
            }

            if (paar.Length != 2 || !Enum.TryParse(paar[0].Trim(), true, out Stufe stufe) || stufe is < Stufe.A or > Stufe.C)
            {
                return null;
            }

            foreach (string name in paar[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(n => !Entfernt.Contains(n, StringComparer.OrdinalIgnoreCase)))
            {
                if (!NameLesen(name, out Kostenkriterium k) || listen.Any(l => l.Contains(k)))
                {
                    return null;
                }

                if (Ersetzt(k))
                {
                    continue;
                }

                listen[(int)stufe].Add(k);
                if (!HatAnzahl(k) && stufe != Stufe.C)
                {
                    return null;
                }
            }
        }

        // Gespeicherte Einteilungen vor dem 15.12.2026 kennen die vielen Sperrtermine nicht: Sie kommen in die Stufe der
        // Sperrtermine, höchstens nach B (als Wunsch), in C direkt dahinter.
        if (!listen.Any(l => l.Contains(Kostenkriterium.SperrtermineViele)))
        {
            int stufe = Array.FindIndex(listen, l => l.Contains(Kostenkriterium.Sperrtermine));
            if (stufe is 0 or 1)
            {
                listen[1].Add(Kostenkriterium.SperrtermineViele);
            }
            else if (stufe == 2)
            {
                listen[2].Insert(listen[2].IndexOf(Kostenkriterium.Sperrtermine) + 1, Kostenkriterium.SperrtermineViele);
            }
        }

        // Vor dem 16.12.2026 zählten lange Serien im Heim/Auswärts-Wechsel: Sie kommen direkt dahinter.
        if (!listen.Any(l => l.Contains(Kostenkriterium.WechselSerie)) && Array.FindIndex(listen, l => l.Contains(Kostenkriterium.WechselFenster)) is int w and >= 0)
        {
            listen[w].Insert(listen[w].IndexOf(Kostenkriterium.WechselFenster) + 1, Kostenkriterium.WechselSerie);
        }

        return new Stufeneinteilung(listen[0], listen[1], listen[2]) { Wechsel = wechsel, Vorrang = vorrang, Gerecht = gerecht, Meinl = meinl, MeinlHoechstpause = hoechstpause, Guete = guete, Feinschliff = feinschliff }.Vervollstaendigt();
    }

    /// <summary>Liest den Namen eines Kriteriums, auch einen umbenannten (die „Serie über 3“ als <c>LangeSerie</c>).</summary>
    /// <param name="name">Der Name.</param>
    /// <param name="k">Das Kriterium.</param>
    /// <returns><c>true</c>, wenn es das Kriterium gibt.</returns>
    public static bool NameLesen(string name, out Kostenkriterium k) =>
        Umbenannt.TryGetValue(name, out k) || (Enum.TryParse(name, true, out k) && Enum.IsDefined(k));

    /// <summary>
    /// Liest eine gespeicherte Einteilung; leer oder ungültig ergibt den <see cref="Standard"/>. Namen entfernter Kriterien
    /// (die Heim/Auswärts-Bilanz) und ersetzter (der Wechsel H/A) werden überlesen.
    /// </summary>
    /// <param name="text">Der Text, z. B. aus den Spielplandaten.</param>
    /// <returns>Die vollständige Einteilung.</returns>
    public static Stufeneinteilung AusText(string? text) =>
        string.IsNullOrWhiteSpace(text) || Lesen(text) is not { } gelesen ? Standard : gelesen;

    /// <summary>
    /// Kriterien mit einer Anzahl von Verstößen (alle außer Spieltagslänge und -überlappung und dem ersetzten Wechsel H/A).
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns><c>true</c>, wenn es eine Anzahl hat.</returns>
    public static bool HatAnzahl(Kostenkriterium k) =>
        !Ersetzt(k) && (k <= Kostenkriterium.VereinsinterneSpieleAmAnfang || k >= Kostenkriterium.HeimkoppelWennMoeglich);

    /// <summary>
    /// Kriterien, die in den Stufen nicht mehr vorkommen: Der Wechsel H/A ist durch den Heim/Auswärts-Wechsel im Fenster
    /// ersetzt (<see cref="Kostenkriterium.WechselFenster"/>, Peter, 30.11. und 01.12.2026) und zählt nur noch in den Kosten wie im Original.
    /// Gespeicherte Einteilungen dürfen ihn noch nennen (er wird überlesen).
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns><c>true</c>, wenn es ersetzt ist.</returns>
    public static bool Ersetzt(Kostenkriterium k) => k == Kostenkriterium.WechselHeimAuswaerts;

    /// <summary>Die Kostenart, deren Gewichtung bestimmt, ob ein Kriterium zählt; Heimkoppel und Sperrtermine gelten für beide Arten.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Die Kostenart, oder <c>null</c> bei Kriterien des ganzen Plans.</returns>
    public static MannschaftsKostenart? Kostenart(Kostenkriterium k) => k switch
    {
        Kostenkriterium.HeimkoppelWennMoeglich => MannschaftsKostenart.Heimkoppel,
        Kostenkriterium.SperrtermineViele => MannschaftsKostenart.Sperrtermine,
        Kostenkriterium.WechselFenster or Kostenkriterium.WechselSerie => MannschaftsKostenart.WechselHeimAuswaerts,
        < Kostenkriterium.VereinsinterneSpieleAmAnfang => (MannschaftsKostenart)(int)k,
        _ => null,
    };

    /// <summary>
    /// Ob ein Kriterium zählt: nicht, wenn seine Kostenart in den Optionen auf „nicht berücksichtigen“ steht (Peter, 22.12.2026: so
    /// lässt das Verbandsprofil Kriterien weg, die der Verband nicht prüft). Heimkoppel und Sperrtermine gelten für beide Arten.
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <returns><c>true</c>, wenn es berücksichtigt wird.</returns>
    public static bool Beruecksichtigt(Kostenkriterium k, Berechnungsoptionen optionen)
    {
        ArgumentNullException.ThrowIfNull(optionen);
        return Kostenart(k) is not { } a || optionen.Fuer(a) != Gewichtung.NichtBeruecksichtigen;
    }

    /// <summary>
    /// Die Verstöße und Kosten je Kriterium einer Bewertung (wie der Automodus): Anzahlen je Mannschafts-Kostenart über alle
    /// Mannschaften, vereinsinterne Spiele am Anfang je Spiel davor; Spielverteilung und Spieltage nach
    /// <see cref="Planbewertung.Zusatz"/>; der ersetzte Wechsel H/A zählt nicht (<see cref="Ersetzt"/>).
    /// </summary>
    /// <param name="bewertung">Die Bewertung eines Plans.</param>
    /// <returns>Anzahl und Kosten je Kriterium (Index = <see cref="Kostenkriterium"/>).</returns>
    public static (double[] Anzahl, double[] Kosten) Anzahlen(Planbewertung bewertung)
    {
        ArgumentNullException.ThrowIfNull(bewertung);
        double[] anzahl = new double[AnzahlKriterien];
        double[] kosten = new double[AnzahlKriterien];
        for (int k = 0; k < (int)Kostenkriterium.VereinsinterneSpieleAmAnfang; k++)
        {
            // Nicht berücksichtigte Kostenarten zählen nicht (die Kostentabelle rechnet sie wie das Original trotzdem aus).
            if (!bewertung.SichtbareKostenarten.Contains((MannschaftsKostenart)k))
            {
                continue;
            }

            anzahl[k] = bewertung.Mannschaften.Sum(m => Math.Max(0, m.JeKostenart[k].Anzahl));
            kosten[k] = bewertung.Mannschaften.Sum(m => m.JeKostenart[k].Kosten);
        }

        anzahl[(int)Kostenkriterium.VereinsinterneSpieleAmAnfang] = bewertung.VereinsinterneSpieleAmAnfang > 0 ? bewertung.VereinsinterneAnzahl : 0;
        kosten[(int)Kostenkriterium.VereinsinterneSpieleAmAnfang] = bewertung.VereinsinterneSpieleAmAnfang;
        kosten[(int)Kostenkriterium.Spieltaglaenge] = bewertung.LaengeSpieltage;
        kosten[(int)Kostenkriterium.Spieltagueberlappung] = bewertung.UeberlappungSpieltage;
        kosten[(int)Kostenkriterium.LetzterSpieltagLaenge] = bewertung.LaengeLetzterSpieltag;
        kosten[(int)Kostenkriterium.LetzterSpieltagUeberlappung] = bewertung.UeberlappungLetzterSpieltag;
        if (bewertung.Zusatz is { } z)
        {
            int verteilung = (int)Kostenkriterium.Spielverteilung;
            anzahl[verteilung] = kosten[verteilung] > 0 ? z.Spielverteilung.Sum() : 0;
            anzahl[(int)Kostenkriterium.Spieltaglaenge] = bewertung.LaengeSpieltage > 0 ? z.SpieltageLaenge : 0;
            anzahl[(int)Kostenkriterium.Spieltagueberlappung] = bewertung.UeberlappungSpieltage > 0 ? z.SpieltageUeberlappung : 0;
            anzahl[(int)Kostenkriterium.LetzterSpieltagLaenge] = bewertung.LaengeLetzterSpieltag > 0 || z.WieMeinl ? z.LetzterLaenge : 0;
            anzahl[(int)Kostenkriterium.LetzterSpieltagUeberlappung] = bewertung.UeberlappungLetzterSpieltag > 0 ? z.LetzterUeberlappung : 0;

            // Heim/Auswärts-Wechsel im Fenster (Peter, 01.12.2026), nur wenn der Wechsel H/A zählt.
            if (z.WechselFenster is { } serien && bewertung.SichtbareKostenarten.Contains(MannschaftsKostenart.WechselHeimAuswaerts))
            {
                anzahl[(int)Kostenkriterium.WechselFenster] = serien.Sum();
                anzahl[(int)Kostenkriterium.WechselSerie] = z.WechselSerie?.Sum() ?? 0;
            }

            // Abstand H/A: Gegner außerhalb des Solls statt der größten Abweichung (Peter, 28.11.2026).
            if (z.HinRueckAusserhalb is { } hinRueck)
            {
                anzahl[(int)Kostenkriterium.AbstandHeimAuswaerts] = hinRueck.Sum();
            }

            // Heimkoppel nur „unbedingt“, „wenn möglich“ für sich (Peter, 12.11.2026).
            if (z.Koppeln is { } koppeln && bewertung.SichtbareKostenarten.Contains(MannschaftsKostenart.Heimkoppel))
            {
                anzahl[(int)Kostenkriterium.Heimkoppel] = koppeln.Sum(x => x.Hart);
                anzahl[(int)Kostenkriterium.HeimkoppelWennMoeglich] = koppeln.Sum(x => x.Weich);
            }

            // Sperrtermine von Mannschaften mit vielen als Wunsch für sich (Peter, 15.12.2026).
            if (z.VieleSperrtermine is { } viele && bewertung.SichtbareKostenarten.Contains(MannschaftsKostenart.Sperrtermine))
            {
                int s = (int)Kostenkriterium.Sperrtermine;
                for (int t = 0; t < bewertung.Mannschaften.Count && t < viele.Count; t++)
                {
                    if (viele[t])
                    {
                        Kostenzelle zelle = bewertung.Mannschaften[t].JeKostenart[s];
                        anzahl[s] -= Math.Max(0, zelle.Anzahl);
                        kosten[s] -= zelle.Kosten;
                        anzahl[(int)Kostenkriterium.SperrtermineViele] += Math.Max(0, zelle.Anzahl);
                        kosten[(int)Kostenkriterium.SperrtermineViele] += zelle.Kosten;
                    }
                }
            }
        }

        // Der Wechsel H/A ist durch den Wechsel im Fenster ersetzt (Peter, 30.11. und 01.12.2026); seine Kosten wie im Original
        // trägt jetzt dieser (sein Gewicht steuert ihn, und der Ausgleich misst an den Kosten).
        WechselkostenTeilen(kosten[(int)Kostenkriterium.WechselHeimAuswaerts], anzahl, kosten);
        anzahl[(int)Kostenkriterium.WechselHeimAuswaerts] = 0;
        kosten[(int)Kostenkriterium.WechselHeimAuswaerts] = 0;
        return (anzahl, kosten);
    }

    /// <summary>Text zum Speichern, z. B. <c>A:Hallenbelegung,ParalleleSpiele;B:Sperrtermine;C:…</c>; mit <see cref="Lesen"/> lesbar.</summary>
    /// <returns>Der Text.</returns>
    public string Text() =>
        $"A:{string.Join(',', A)};B:{string.Join(',', B)};C:{string.Join(',', Vervollstaendigt().C)}" + (Wechsel == Wechselregel.Automatisch ? string.Empty : $";W:{Wechsel}")
        + (Vorrang == Vorgabenvorrang.Gleich ? string.Empty : $";V:{Vorrang}")
        + (Gerecht ? ";G:Ja" : string.Empty)
        + (Guete is { } q ? $";Q:{q.Text()}" : string.Empty)
        + (Feinschliff is { } f ? $";F:{f.Text()}" : string.Empty)
        + MeinlText();

    /// <summary>Stufe eines Kriteriums.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>A, B oder C.</returns>
    public Stufe StufeVon(Kostenkriterium k)
    {
        if (A.Contains(k))
        {
            return Stufe.A;
        }

        return B.Contains(k) ? Stufe.B : Stufe.C;
    }

    /// <summary>
    /// Stuft ein Kriterium um: Rückt es nach unten (A → B, B → C), kommt es an die erste Stelle der neuen Stufe, rückt es
    /// nach oben (C → B, B → A), ans Ende. Kriterien ohne Anzahl (Spieltage) bleiben in C.
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="stufe">Die neue Stufe.</param>
    /// <returns>Die neue Einteilung (unverändert, wenn nicht möglich).</returns>
    public Stufeneinteilung Einstufen(Kostenkriterium k, Stufe stufe)
    {
        if (Ersetzt(k) || (!HatAnzahl(k) && stufe != Stufe.C) || StufeVon(k) == stufe)
        {
            return this;
        }

        bool nachUnten = stufe > StufeVon(k);
        var listen = new[] { A.Where(x => x != k).ToList(), B.Where(x => x != k).ToList(), Vervollstaendigt().C.Where(x => x != k).ToList() };
        listen[(int)stufe].Insert(nachUnten ? 0 : listen[(int)stufe].Count, k);
        return Neu(listen[0], listen[1], listen[2]);
    }

    /// <summary>
    /// Setzt ein Kriterium direkt vor oder hinter ein anderes (Ziehen und Ablegen): Es übernimmt dessen Stufe. Kriterien
    /// ohne Anzahl (Spieltage) bleiben in C.
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="nachbar">Das Kriterium, neben das es kommt.</param>
    /// <param name="davor"><c>true</c> = davor, sonst dahinter.</param>
    /// <returns>Die neue Einteilung (unverändert, wenn nicht möglich).</returns>
    public Stufeneinteilung Platzieren(Kostenkriterium k, Kostenkriterium nachbar, bool davor)
    {
        Stufeneinteilung voll = Vervollstaendigt();
        Stufe ziel = voll.StufeVon(nachbar);
        if (k == nachbar || Ersetzt(k) || Ersetzt(nachbar) || (!HatAnzahl(k) && ziel != Stufe.C))
        {
            return this;
        }

        var listen = new[] { voll.A.Where(x => x != k).ToList(), voll.B.Where(x => x != k).ToList(), voll.C.Where(x => x != k).ToList() };
        List<Kostenkriterium> liste = listen[(int)ziel];
        int index = liste.IndexOf(nachbar);
        liste.Insert(davor ? index : index + 1, k);
        return Neu(listen[0], listen[1], listen[2]);
    }

    /// <summary>
    /// Wie viel ein Verstoß bei einer Vorgabe (nach den Wünschen, vor dem Feinschliff) wiegt: sonst 1. Stehen parallele Spiele nicht unter den Wünschen, sondern hinter den Koppeln, wiegt eine lange
    /// Serie wie fünf und ein zu enges Spiel wie drei davon (28.12.2026): Parallele Spiele sind oft viel mehr, und gleich gewichtet tauschte
    /// die Suche Serien dagegen ein (Verbandsoberliga, DTTB, je 5 Minuten auf zwei Kernen, stets eine offene Koppel: 14 bis 29 lange Serien und
    /// 54 bis 64 parallele Spiele, danach 4 bis 17 und 61 bis 89). Mit <see cref="Vorgabenvorrang.VorParallelen"/> wiegen beide zehnmal so
    /// viel: Dagegen kommen parallele Spiele praktisch nicht an.
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Das Gewicht.</returns>
    public int Vorgabengewicht(Kostenkriterium k) => (Vorrang, k) switch
    {
        _ when Voran.Contains(k) => Vorangewicht,
        _ when Guete is { } q => q.Punkte(k) ?? 1,
        (Vorgabenvorrang.Gleich, Kostenkriterium.WechselSerie or Kostenkriterium.UngleichHeimAuswaerts) when StufeVon(Kostenkriterium.ParalleleSpiele) == Stufe.C => 5,
        (Vorgabenvorrang.Gleich, Kostenkriterium.DreiTageAbstand) when StufeVon(Kostenkriterium.ParalleleSpiele) == Stufe.C => 3,
        (Vorgabenvorrang.VorParallelen, Kostenkriterium.WechselSerie or Kostenkriterium.UngleichHeimAuswaerts) => 50,
        (Vorgabenvorrang.VorParallelen, Kostenkriterium.DreiTageAbstand) => 30,
        (Vorgabenvorrang.VorParallelen, Kostenkriterium.Ausweichtermine) => 3,
        _ => 1,
    };

    /// <summary>
    /// Was bei einer Vorgabe jeder Verstoß nach dem ersten einer Mannschaft zusätzlich zu <see cref="Vorgabengewicht"/> wiegt (Peter,
    /// 28.12.2026): Ausweichtermine sind für den Notfall. Einer je Mannschaft kostet wenig, jeder weitere doppelt so viel wie eine lange Serie.
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Das Gewicht; 0, wenn alle gleich zählen.</returns>
    public int Wiederholungsgewicht(Kostenkriterium k) => Guete is { } q ? q.Weitere(k) : KlassischesWiederholungsgewicht(k);

    /// <summary>
    /// Wie viel ein Verstoß im Feinschliff nach dieser Einteilung wiegt: die eingestellten Punkte (<see cref="Feinschliff"/>), sonst das
    /// übliche <see cref="Feingewicht"/>.
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Die Punkte.</returns>
    public int Feinpunkte(Kostenkriterium k) => WieMeinl ? Meinlwertung.Preis(k, Meinl) : Feinschliff?.Punkte(k) ?? Feingewicht(k);

    /// <summary>Position eines Kriteriums innerhalb seiner Stufe (0 = wichtigstes).</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Die Position.</returns>
    public int Position(Kostenkriterium k)
    {
        Stufeneinteilung voll = Vervollstaendigt();
        return voll.StufeVon(k) switch
        {
            Stufe.A => voll.A.ToList().IndexOf(k),
            Stufe.B => voll.B.ToList().IndexOf(k),
            _ => voll.C.ToList().IndexOf(k),
        };
    }

    /// <summary>Verschiebt ein Kriterium innerhalb seiner Stufe um eine Stelle nach oben (−1) oder unten (+1).</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="richtung">−1 oder +1.</param>
    /// <returns>Die neue Einteilung (unverändert am Rand der Stufe).</returns>
    public Stufeneinteilung Verschieben(Kostenkriterium k, int richtung)
    {
        Stufeneinteilung voll = Vervollstaendigt();
        var listen = new[] { voll.A.ToList(), voll.B.ToList(), voll.C.ToList() };
        List<Kostenkriterium> liste = listen[(int)voll.StufeVon(k)];
        int alt = liste.IndexOf(k);
        int neu = alt + Math.Sign(richtung);
        if (alt < 0 || neu < 0 || neu >= liste.Count)
        {
            return this;
        }

        (liste[alt], liste[neu]) = (liste[neu], liste[alt]);
        return Neu(listen[0], listen[1], listen[2]);
    }

    /// <summary>Die Stufe eines Kriteriums mit dem Feinschliff als eigener Stufe D (<see cref="VierStufen"/>).</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>A, B, C oder D; ohne Trennung höchstens C.</returns>
    public Stufe StufeMitFeinschliff(Kostenkriterium k)
    {
        Stufe stufe = StufeVon(k);
        return stufe == Stufe.C && Guete is { } q && q.Punkte(k) is null ? Stufe.D : stufe;
    }

    /// <summary>
    /// Stuft ein Kriterium in einer Einteilung mit vier Stufen um. In C und D bekommt es seine üblichen Punkte, bis man sie ändert
    /// (<see cref="MitPunkten"/>).
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="ziel">Die neue Stufe.</param>
    /// <returns>Die neue Einteilung (unverändert, wenn nicht möglich).</returns>
    public Stufeneinteilung Umstufen(Kostenkriterium k, Stufe ziel)
    {
        if (Guete is not { } q || Ersetzt(k) || (!HatAnzahl(k) && ziel != Stufe.D) || StufeMitFeinschliff(k) == ziel)
        {
            return this;
        }

        Stufeneinteilung neu = Einstufen(k, ziel == Stufe.D ? Stufe.C : ziel);
        return neu with { Guete = ziel == Stufe.C ? q.Mit(k, KlassischesVorgabengewicht(k), KlassischesWiederholungsgewicht(k)) : q.Ohne(k) };
    }

    /// <summary>Ändert, wie viele Punkte ein Verstoß in Stufe C oder D zählt; in A und B zählt jeder gleich.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="punkte">Die Punkte, 1 bis <see cref="Punktliste.Hoechstens"/>.</param>
    /// <param name="weitere">Was jeder weitere Verstoß derselben Mannschaft zusätzlich zählt (nur Stufe C), oder 0.</param>
    /// <returns>Die neue Einteilung (unverändert, wenn nicht möglich).</returns>
    public Stufeneinteilung MitPunkten(Kostenkriterium k, int punkte, int weitere = 0) => StufeMitFeinschliff(k) switch
    {
        _ when WieMeinl => this,
        Stufe.C when Guete is { } q => this with { Guete = q.Mit(k, punkte, weitere) },
        Stufe.D => this with { Feinschliff = (Feinschliff ?? Punktliste.Leer).Mit(k, punkte, 0) },
        _ => this,
    };

    /// <summary>Die Stufe jedes Kriteriums als Feld.</summary>
    /// <returns>Stufe je Kriterium, Index = Enumwert.</returns>
    public Stufe[] AlsFeld()
    {
        var stufen = new Stufe[AnzahlKriterien];
        Array.Fill(stufen, Stufe.C);
        foreach (Kostenkriterium k in A)
        {
            stufen[(int)k] = Stufe.A;
        }

        foreach (Kostenkriterium k in B)
        {
            stufen[(int)k] = Stufe.B;
        }

        return stufen;
    }

    /// <summary>
    /// Zählt die Verstöße einer Bewertung nach dieser Einteilung (wie der Automodus): Anzahlen je Mannschafts-Kostenart über
    /// alle Mannschaften, vereinsinterne Spiele am Anfang je Spiel davor; Spielverteilung und Spieltage nach
    /// <see cref="Planbewertung.Zusatz"/> (zu lange Pausen, zu lange bzw. überlappende Spieltage, Heim/Auswärts-Wechsel im Fenster).
    /// </summary>
    /// <param name="bewertung">Die Bewertung eines Plans.</param>
    /// <returns>Harte Fehler, Verstöße A, B und C, Kosten der Stufe C (ohne Ausreißer).</returns>
    public Stufenwert Zaehlen(Planbewertung bewertung)
    {
        ArgumentNullException.ThrowIfNull(bewertung);
        Stufe[] stufen = AlsFeld();
        (double[] anzahl, double[] kosten) = Anzahlen(bewertung);
        double[] jeStufe = new double[3];
        double c = 0;
        for (int k = 0; k < AnzahlKriterien; k++)
        {
            jeStufe[(int)stufen[k]] += ImVergleich(
                stufen[k],
                (Kostenkriterium)k,
                Meinlwertung.EngeSpiele(stufen[k], (Kostenkriterium)k, Meinl, anzahl[k], bewertung.Zusatz?.DichteTage?.Sum()),
                Meinl,
                Feinpunkte((Kostenkriterium)k));
            c += stufen[k] == Stufe.C ? kosten[k] : 0;
        }

        int harte = (int)Math.Round((bewertung.NichtTerminiert + bewertung.UngueltigeSpiele + bewertung.SpieleAnSpielfreienTagen) / (10.0 * RefPlan.MaxKostenOhneHartenFehler));
        return new Stufenwert(harte, (int)jeStufe[0], (int)jeStufe[1], 0, (int)jeStufe[2], c);
    }

    /// <summary>
    /// Alle Kriterien der Stufe C nach Wichtigkeit: die genannten, dann die übrigen in der Reihenfolge des Standards; ohne
    /// ersetzte Kriterien (<see cref="Ersetzt"/>).
    /// </summary>
    /// <returns>Die Einteilung mit vollständiger C-Liste.</returns>
    public Stufeneinteilung Vervollstaendigt()
    {
        IEnumerable<Kostenkriterium> rest = Standard.C.Concat(Standard.A).Concat(Standard.B).Concat(Enum.GetValues<Kostenkriterium>());
        List<Kostenkriterium> c = C.Concat(rest).Distinct().Where(k => !Ersetzt(k) && !A.Contains(k) && !B.Contains(k)).ToList();
        return this with { C = c };
    }

    /// <summary>
    /// Was die Verstöße eines Kriteriums in der Summe seiner Stufe zählen: in C nach ihrem <see cref="Feingewicht"/>, in Pflicht und
    /// Wünschen jeder gleich.
    /// </summary>
    /// <param name="stufe">Die Stufe des Kriteriums.</param>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="anzahl">Seine Verstöße.</param>
    /// <param name="meinl">Nach den Preisen des Meinl-Generators, in Tagen zu langer Pause (<see cref="WieMeinl"/>).</param>
    /// <param name="feinpunkte">Was ein Verstoß im Feinschliff wiegt (<see cref="Feinpunkte"/>).</param>
    /// <returns>Der Beitrag zur Summe.</returns>
    internal static double ImVergleich(Stufe stufe, Kostenkriterium k, double anzahl, Meinlwerte meinl, int feinpunkte) => (stufe, meinl) switch
    {
        (not Stufe.C, _) => anzahl,
        (_, Meinlwerte.Nein) => Math.Ceiling(anzahl * feinpunkte / Verstossgewicht),
        _ => anzahl * Meinlwertung.Preis(k, meinl),
    };

    /// <summary>
    /// Wie viel ein Verstoß im Feinschliff (C) wiegt, gemessen an einem Tag zu langer Pause (Peter, 23.12.2026): Zweimal hintereinander
    /// auswärts oder drei Wochen Pause fallen den Vereinen auf, ein etwas engerer Abstand von Hin- und Rückspiel kaum.
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="meinl">Nach den Preisen des Meinl-Generators (<see cref="WieMeinl"/>).</param>
    /// <returns>Das Gewicht.</returns>
    internal static int Feingewicht(Kostenkriterium k, Meinlwerte meinl = Meinlwerte.Nein) => k switch
    {
        _ when meinl != Meinlwerte.Nein => Meinlwertung.Preis(k, meinl),
        Kostenkriterium.Spielverteilung or Kostenkriterium.AbstandHeimAuswaerts => 1,
        Kostenkriterium.WechselFenster or Kostenkriterium.WechselSerie => 6,
        _ => Verstossgewicht,
    };

    /// <summary>
    /// Verteilt die Kosten des Wechsels H/A wie im Original auf den Wechsel im Fenster und die langen Serien, im Verhältnis ihrer
    /// Verstöße (Peter, 16.12.2026: so kostet ein Verstoß bei beiden gleich viel, zusammen wie vorher).
    /// </summary>
    /// <param name="wechselKosten">Die Kosten des Wechsels H/A.</param>
    /// <param name="anzahl">Die Verstöße je Kriterium (Fenster und Serien schon gezählt).</param>
    /// <param name="kosten">Die Kosten je Kriterium; Fenster und Serien werden gesetzt.</param>
    internal static void WechselkostenTeilen(double wechselKosten, double[] anzahl, double[] kosten)
    {
        double fenster = anzahl[(int)Kostenkriterium.WechselFenster];
        double serie = anzahl[(int)Kostenkriterium.WechselSerie];
        double anteil = fenster + serie > 0 ? serie / (fenster + serie) : 0;
        kosten[(int)Kostenkriterium.WechselSerie] = wechselKosten * anteil;
        kosten[(int)Kostenkriterium.WechselFenster] = wechselKosten - kosten[(int)Kostenkriterium.WechselSerie];
    }

    /// <summary>Eine neue Einteilung mit denselben Einstellungen (Wechselregel).</summary>
    private Stufeneinteilung Neu(IReadOnlyList<Kostenkriterium> a, IReadOnlyList<Kostenkriterium> b, IReadOnlyList<Kostenkriterium> c) => this with { A = a, B = b, C = c };

    private int KlassischesWiederholungsgewicht(Kostenkriterium k) => Vorrang == Vorgabenvorrang.VorParallelen && k == Kostenkriterium.Ausweichtermine && StufeVon(k) == Stufe.C ? 97 : 0;

    private int KlassischesVorgabengewicht(Kostenkriterium k) => (this with { Guete = null }).Vorgabengewicht(k);

    private string MeinlText()
    {
        if (!WieMeinl)
        {
            return string.Empty;
        }

        return Meinl == Meinlwerte.JeWoche ? ";M:Ja" : string.Create(CultureInfo.InvariantCulture, $";M:{MeinlHoechstpause}");
    }
}
