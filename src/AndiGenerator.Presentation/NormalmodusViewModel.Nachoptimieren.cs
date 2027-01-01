// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Nachoptimieren auf der Seite „Ihr Plan“ (Peter, 29.12.2026 und 01.01.2027): Von einem beliebigen Plan der Liste aus sagt der Klassenleiter
/// je Ziel „Weniger davon“ oder „Halten“; das Programm sucht sofort einen Plan, der das einhält. Er steht oben in der Liste, der Ausgangspunkt
/// bleibt, und darüber steht, was die Änderung kostet.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    /// <summary>So viele Ziele nennt der Satz über den Preis.</summary>
    private const int Genannte = 4;

    private const string NochKeinPlan = "Sobald es einen Plan gibt, können Sie hier bei jedem Ziel weniger verlangen.";

    /// <summary>So lange ohne Verbesserung rechnet das Nachoptimieren, wenn der Preis bewiesen ist; sonst so lange wie ein gewöhnlicher Lauf.</summary>
    private static readonly TimeSpan Nachruhe = TimeSpan.FromSeconds(60);

    private (string Name, IReadOnlyList<Spiel> Plan, Planmerkmale Merkmale)? nachAusgang;
    private IReadOnlyList<Wunschgrenze> nachwuensche = [];
    private Nachoptimierung? nachsuche;
    private bool nachlauf;
    private IReadOnlyCollection<Kostenkriterium> nachbeweis = [];
    private bool nachUnmoeglich;
    private string nachsatz = NochKeinPlan;
    private IRelayCommand? wuenscheLoeschenCommand;
    private IRelayCommand<Zielzeile?>? wenigerCommand;
    private IRelayCommand<Zielzeile?>? haltenCommand;
    private IRelayCommand<Wunschgrenze?>? wunschWenigerCommand;
    private IRelayCommand<Wunschgrenze?>? wunschMehrCommand;
    private IRelayCommand<Wunschgrenze?>? wunschWegCommand;

    /// <summary>Holt die Wünsche.</summary>
    public IReadOnlyList<Wunschgrenze> Nachwuensche => nachwuensche;

    /// <summary>Holt einen Wert, der angibt, ob es Wünsche gibt.</summary>
    public bool HatNachwuensche => nachwuensche.Count > 0;

    /// <summary>Holt, was zu tun ist oder was die Wünsche kosten.</summary>
    public string Nachsatz
    {
        get => nachsatz;
        private set => SetProperty(ref nachsatz, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob sich der gezeigte Plan nachoptimieren lässt: Alle Spiele haben einen gültigen Termin.</summary>
    public bool KannNachoptimieren => gezeigterLauf is { Lauf.Plan.Count: > 0 } && Planstand?.Urteil?.Spielbar == true;

    /// <summary>Holt den Befehl, der alle Wünsche löscht; was gefunden ist, bleibt in der Liste, und der gezeigte Plan ist der neue Ausgangspunkt.</summary>
    public IRelayCommand WuenscheLoeschenCommand => wuenscheLoeschenCommand ??= new RelayCommand(() =>
    {
        if (nachsuche is not null)
        {
            WahlBeenden();
        }

        NachLeeren();
        ListeNeu();
    });

    /// <summary>Holt den Befehl „Weniger davon“ bei einem Ziel.</summary>
    public IRelayCommand<Zielzeile?> WenigerCommand => wenigerCommand ??= new RelayCommand<Zielzeile?>(z =>
    {
        if (z is { MitWunsch: true, WenigerGeht: true } && Anfangen(z) is { WenigerGeht: true } jetzt)
        {
            WunschSetzen((Wunsch(jetzt) with { Hoechstens = Math.Min(Wunsch(jetzt).Hoechstens, jetzt.Wert) }).Weniger());
        }
    });

    /// <summary>Holt den Befehl „Halten“ bei einem Ziel; ein zweiter Klick lässt es wieder los.</summary>
    public IRelayCommand<Zielzeile?> HaltenCommand => haltenCommand ??= new RelayCommand<Zielzeile?>(z =>
    {
        if (z is { MitWunsch: true } && Anfangen(z) is { } jetzt)
        {
            WunschSetzen(Wunsch(jetzt), weg: jetzt.Gewuenscht);
        }
    });

    /// <summary>Holt den Befehl, der einen Wunsch strenger macht.</summary>
    public IRelayCommand<Wunschgrenze?> WunschWenigerCommand => wunschWenigerCommand ??= new RelayCommand<Wunschgrenze?>(w =>
    {
        if (w is { KannWeniger: true })
        {
            WunschSetzen(w.Weniger());
        }
    });

    /// <summary>Holt den Befehl, der einen Wunsch lockert.</summary>
    public IRelayCommand<Wunschgrenze?> WunschMehrCommand => wunschMehrCommand ??= new RelayCommand<Wunschgrenze?>(w =>
    {
        if (w is not null)
        {
            WunschSetzen(w.Mehr());
        }
    });

    /// <summary>Holt den Befehl, der einen Wunsch streicht.</summary>
    public IRelayCommand<Wunschgrenze?> WunschWegCommand => wunschWegCommand ??= new RelayCommand<Wunschgrenze?>(w =>
    {
        if (w is not null)
        {
            WunschSetzen(w, weg: true);
        }
    });

    private static string Zahlen(Kostenkriterium k, int vorher, int nachher) =>
        $"{Laufvergleichsspalte.Kurzname(k)} {vorher.ToString("N0", Deutsch)} → {nachher.ToString("N0", Deutsch)}";

    /// <summary>Was sich bei den Zielen geändert hat, das Wichtigste zuerst: „Besser: … Dafür schlechter: …“.</summary>
    private static string Unterschied(Planmerkmale vorher, Planmerkmale nachher, IReadOnlyList<Kostenkriterium> reihenfolge)
    {
        (Kostenkriterium K, int Alt, int Neu)[] anders =
        [
            .. vorher.Anzahl.Keys.Union(nachher.Anzahl.Keys)
                .Select(k => (K: k, Alt: vorher.Anzahl.GetValueOrDefault(k), Neu: nachher.Anzahl.GetValueOrDefault(k)))
                .Where(z => z.Alt != z.Neu)
                .OrderBy(z => reihenfolge.Contains(z.K) ? reihenfolge.ToList().IndexOf(z.K) : int.MaxValue),
        ];
        string besser = Aufzaehlen([.. anders.Where(z => z.Neu < z.Alt).Select(z => Zahlen(z.K, z.Alt, z.Neu))]);
        string schlechter = Aufzaehlen([.. anders.Where(z => z.Neu > z.Alt).Select(z => Zahlen(z.K, z.Alt, z.Neu))]);
        return (besser.Length, schlechter.Length) switch
        {
            (0, 0) => "Nichts ändert sich.",
            (_, 0) => $"Besser: {besser}. Schlechter wird nichts.",
            (0, _) => $"Schlechter: {schlechter}.",
            _ => $"Besser: {besser}. Dafür schlechter: {schlechter}.",
        };
    }

    /// <summary>Die wichtigsten vier; alle stehen oben in der Liste.</summary>
    private static string Aufzaehlen(string[] teile) =>
        teile.Length <= Genannte + 1 ? string.Join(", ", teile) : string.Join(", ", teile.Take(Genannte)) + $" und {teile.Length - Genannte} weitere";

    /// <summary>Der Wunsch zu einem Ziel; ohne einen der, es so zu halten, wie es ist.</summary>
    private Wunschgrenze Wunsch(Zielzeile z) =>
        nachwuensche.FirstOrDefault(w => w.Kriterium == z.Kriterien[0]) ?? new Wunschgrenze(z.Kriterien[0], z.Farbe, z.Wert, z.Mindestens);

    /// <summary>Ob ein Plan alle Wünsche einhält.</summary>
    private bool WuenscheErfuellt(Planmerkmale m) => nachwuensche.All(w => m.Anzahl.GetValueOrDefault(w.Kriterium) <= w.Hoechstens);

    /// <summary>Die Wünsche, für die etwas besser werden muss als im Ausgangspunkt.</summary>
    private Wunschgrenze[] Neue() => nachAusgang is { } a ? [.. nachwuensche.Where(w => w.Hoechstens < a.Merkmale.Anzahl.GetValueOrDefault(w.Kriterium))] : [];

    /// <summary>Wie der gefundene Plan heißt; wo der Wunsch nicht ganz zu schaffen war, mit der Zahl, die er hat.</summary>
    private string Nachname(Planmerkmale? m) => string.Join(", ", Neue().Select(w => w.Planname(m?.Anzahl.GetValueOrDefault(w.Kriterium) ?? 0)));

    /// <summary>
    /// Vor dem ersten Wunsch: Der gezeigte Plan wird der Ausgangspunkt. Rechnet das Programm noch, endet die Rechnung, und ihr bester Plan
    /// bleibt in der Liste (Peter, 01.01.2027: „Da muss man immer hinkommen können“).
    /// </summary>
    /// <param name="z">Das angeklickte Ziel.</param>
    /// <returns>Dasselbe Ziel im Ausgangspunkt, oder <c>null</c>, wenn der Plan es inzwischen nicht mehr verfehlt.</returns>
    private Zielzeile? Anfangen(Zielzeile z)
    {
        if (HatNachwuensche)
        {
            return z;
        }

        if (wahlsuche is not null)
        {
            WahlBeenden();
            if (dieserLauf is null && wahlstand is { } stand)
            {
                LaufAufheben(stand, auchKurz: true);
            }

            ListeNeu();
        }

        if (gezeigterLauf is { Lauf: { Plan: { Count: > 0 } plan, Merkmale: { } m } })
        {
            nachAusgang = (Gespeicherter is { } l ? FruehererPlan.Bezeichnung(l, Heute) : "Ihr Plan", plan, m);
        }

        return Zielzeilen.FirstOrDefault(neu => neu.Kriterien.SequenceEqual(z.Kriterien));
    }

    private void NachLeeren()
    {
        nachAusgang = null;
        nachwuensche = [];
        nachlauf = false;
        Nachsatz = NochKeinPlan;
        OnPropertyChanged(nameof(Nachwuensche));
        OnPropertyChanged(nameof(HatNachwuensche));
    }

    private void NachGeaendert()
    {
        OnPropertyChanged(nameof(Nachwuensche));
        OnPropertyChanged(nameof(HatNachwuensche));
        ListeNeu();
        PlanbefehleMelden();
    }

    /// <summary>Ändert einen Wunsch und sucht mit allen zusammen neu.</summary>
    private void WunschSetzen(Wunschgrenze neu, bool weg = false)
    {
        bool geaendert = !weg && nachwuensche.Any(w => w.Kriterium == neu.Kriterium);
        nachwuensche = (weg, geaendert) switch
        {
            (true, _) => [.. nachwuensche.Where(w => w.Kriterium != neu.Kriterium)],
            (_, true) => [.. nachwuensche.Select(w => w.Kriterium == neu.Kriterium ? neu : w)],
            _ => [.. nachwuensche, neu],
        };
        NachRechnen();
        NachGeaendert();
    }

    /// <summary>
    /// Sucht einen Plan zu den Wünschen. Alle bekannten Pläne helfen: Hält einer die Wünsche schon ein, steht er sofort da, und die Suche
    /// macht von ihm aus weiter.
    /// </summary>
    private void NachRechnen()
    {
        if (wahlSitzung is not { } s || nachAusgang is not { } ausgang)
        {
            return;
        }

        bool suchen = Neue().Length > 0;
        IReadOnlyList<Spiel>? letzter = null;
        if (nachsuche is not null)
        {
            letzter = NachEnden(s, auchKurz: !suchen);
        }

        if (!suchen)
        {
            LaufGeaendert();
            return;
        }

        InDieListe(s);
        Staffel staffel = s.Staffel with { BestehenderSpielplan = [], Kriterienstufen = basisEinteilung.Text(), Kriteriengrenzen = Kriteriengrenzen.Text(eigeneGrenzen) };
        (Stufeneinteilung einteilung, IReadOnlyCollection<Kostenkriterium> vorgaben) = Sucheinteilung(s, OhneLauf(), s.Optionen);
        nachsuche = new Nachoptimierung(
            new Nachoptimierauftrag(staffel, s.Optionen, einteilung, vorgaben, ausgang.Plan),
            nachwuensche.ToDictionary(w => w.Kriterium, w => w.Hoechstens),
            Wahlzeiten.Kerne ?? Environment.ProcessorCount,
            [.. fruehere.Select(f => f.Plan), .. letzter is null ? [] : new[] { letzter }],
            gedaechtnis);
        nachlauf = true;
        nachbeweis = [];
        nachUnmoeglich = false;
        gewaehlt = null;
        ausgangsplan = ausgang.Plan;
        wahlstand = NachStand(s, nachsuche.Stand());
        hauptfenster.Oberflaeche.WachHalten(true);
        TaktStarten();
        LaufGeaendert();
    }

    /// <summary>Der jetzige Plan rückt zu den früheren; sein Platz ist frei für den, der jetzt entsteht.</summary>
    private void InDieListe(Plansitzung s)
    {
        if (wahlstand is { } stand && !nachlauf && dieserLauf is null)
        {
            LaufAufheben(stand, auchKurz: true);
        }

        wahlstand = null;
        dieserLauf = null;
        nachlauf = false;
        wahlbewertung = null;
        zielverlauf = new Zielverlauf();
        FruehereLaden(s);
    }

    /// <summary>Der Stand des Nachoptimierens, als käme er aus der gewöhnlichen Suche: So zeigen ihn Liste und Ansichten ohne Weiteres.</summary>
    private Schwerpunktstand NachStand(Plansitzung s, Nachoptimierstand n)
    {
        if (nachbeweis.Count != n.Bewiesen.Count || nachUnmoeglich != n.Unmoeglich)
        {
            (nachbeweis, nachUnmoeglich) = (n.Bewiesen, n.Unmoeglich);
            listenstand++;
        }

        if (wahlbewertung is not { } alt || !ReferenceEquals(alt.Plan, n.Plan))
        {
            alt = (n.Plan, s.Bewerten(n.Plan));
            wahlbewertung = alt;
        }

        var m = Planmerkmale.Aus(alt.Bewertung, hauptfenster.Einteilung);
        var l = new Schwerpunktlauf(Schwerpunkt.Wuensche, n.Plan, m, Schwerpunktzustand.Rechnet, n.SeitVerbesserung, null, null) { LoeserRechnet = true };
        int vorn = Sucheinteilung(s, l, s.Optionen).Einteilung.B.Sum(k => m.Anzahl.GetValueOrDefault(k));
        return MitWissen(new Schwerpunktstand(n.Zeit, Wahlzeiten.Rueckfrage, Angehalten: false, Fertig: false, l with { WuenscheVorn = vorn }));
    }

    private void NachTakt(Plansitzung s, Nachoptimierung laufende)
    {
        Nachoptimierstand n = laufende.Stand();
        int liste = listenstand;
        bool neuerPlan = !ReferenceEquals(wahlstand?.Lauf.Plan, n.Plan);
        wahlstand = NachStand(s, n);
        TimeSpan ruhe = n.Bewiesen.Count > 0 && Wahlzeiten.Ruhe > Nachruhe ? Nachruhe : Wahlzeiten.Ruhe;
        if (n.Unmoeglich || n.Zeit >= Wahlzeiten.Rueckfrage || n.SeitVerbesserung >= ruhe)
        {
            WahlBeenden();
            return;
        }

        if (neuerPlan || liste != listenstand || wahltakte++ % 4 == 0)
        {
            KachelnBilden();
        }
        else
        {
            WahlStatus = Nachstatus(wahlstand, laeuft: true);
        }
    }

    /// <summary>Beendet das Nachoptimieren und hebt den gefundenen Plan auf.</summary>
    /// <param name="s">Die Sitzung.</param>
    /// <param name="auchKurz">Ob auch ein Plan bleibt, der die Wünsche nicht einhält oder nur kurz gerechnet ist; so, wenn niemand weitersucht.</param>
    /// <returns>Der gefundene Plan, oder <c>null</c>, wenn es keinen besseren gab.</returns>
    private IReadOnlyList<Spiel>? NachEnden(Plansitzung s, bool auchKurz)
    {
        if (nachsuche is not { } alt)
        {
            return null;
        }

        Nachoptimierstand n = alt.Stand();
        nachsuche = null;
        hauptfenster.Oberflaeche.WachHalten(false);
        _ = Task.Run(alt.Dispose, CancellationToken.None);
        wahlstand = NachStand(s, n);
        if (n.Neu && (auchKurz || (n.Zeit >= Mindestlauf && WuenscheErfuellt(wahlstand.Lauf.Merkmale!))))
        {
            LaufAufheben(wahlstand, Nachname(wahlstand.Lauf.Merkmale), auchKurz: true);
        }
        else if (auchKurz && nachAusgang is { } a)
        {
            // Nichts Besseres: zurück zum Ausgangspunkt.
            InDieListe(s);
            var spiele = a.Plan.Select(p => (p.Zeitpunkt, p.Heim, p.Gast)).ToHashSet();
            gewaehlt = fruehere.FirstOrDefault(f => spiele.SetEquals(f.Plan.Select(p => (p.Zeitpunkt, p.Heim, p.Gast)))) ?? (fruehere is [{ } erster, ..] ? erster : null);
        }

        return n.Neu ? n.Plan : null;
    }

    private string Nachstatus(Schwerpunktstand stand, bool laeuft)
    {
        if (!laeuft)
        {
            return $"Fertig nach {Dauer(stand.Zeit)}.";
        }

        return stand.Lauf.Merkmale is { } m && WuenscheErfuellt(m)
            ? $"Ihr Wunsch ist erfüllt. Das Programm rechnet seit {Dauer(stand.Zeit)}, ob es noch besser geht."
            : $"Sucht seit {Dauer(stand.Zeit)} einen Plan nach Ihrem Wunsch.";
    }

    /// <summary>Was zu tun ist; gibt es Wünsche, was sie kosten, sobald ein Plan dazu da ist.</summary>
    private void NachsatzBilden(bool laeuft, IReadOnlyList<Kostenkriterium> reihenfolge)
    {
        if (!HatNachwuensche || nachAusgang is not { } a)
        {
            Nachsatz = Anleitung(laeuft);
            return;
        }

        if (Neue().Length == 0)
        {
            Nachsatz = "Das wird gehalten. Klicken Sie jetzt bei einem anderen Ziel auf „Weniger davon“.";
            return;
        }

        string ausgang = $"Gegenüber „{a.Name}“: ";
        Planmerkmale? m = nachlauf ? wahlstand?.Lauf.Merkmale : null;
        if (m is not null && WuenscheErfuellt(m))
        {
            Nachsatz = ausgang + Unterschied(a.Merkmale, m, reihenfolge) + Beweissatz(m, reihenfolge);
            return;
        }

        if (nachUnmoeglich)
        {
            Nachsatz = nachwuensche.Count == 1
                ? "So wenig geht in keinem Plan, das ist bewiesen."
                : "Kein Plan hält das alles zusammen ein, das ist bewiesen. Erlauben Sie mehr, oder halten Sie weniger fest.";
            return;
        }

        string offen = m is null ? string.Empty : string.Join(", ", nachwuensche.Where(w => m.Anzahl.GetValueOrDefault(w.Kriterium) > w.Hoechstens).Select(w => $"{Laufvergleichsspalte.Kurzname(w.Kriterium)} {m.Anzahl.GetValueOrDefault(w.Kriterium).ToString("N0", Deutsch)}"));
        Nachsatz = (laeuft, m is null) switch
        {
            (true, _) => $"Noch nicht gefunden, bis jetzt: {offen}.",
            (_, true) => "So einen Plan hat das Programm nicht gefunden. Erlauben Sie mehr, oder halten Sie weniger fest.",
            _ => $"So wenig hat das Programm nicht gefunden, am nächsten kam: {offen}. " + ausgang + Unterschied(a.Merkmale, m!, reihenfolge),
        };
    }

    /// <summary>Was ohne Wunsch zu tun ist.</summary>
    private string Anleitung(bool laeuft)
    {
        if (!KannNachoptimieren)
        {
            return "Dieser Plan hat noch Spiele ohne gültigen Termin. Wählen Sie oben einen anderen.";
        }

        string anfang = Gespeicherter is { } l ? $"Ausgangspunkt ist „{FruehererPlan.Bezeichnung(l, Heute)}“; er bleibt erhalten. " : string.Empty;
        string ende = laeuft ? " Die laufende Rechnung endet dann; ihr bester Plan bleibt in der Liste." : string.Empty;
        return anfang + "Klicken Sie bei einem Ziel auf „Weniger davon“. Was Sie halten, wird dabei nicht schlechter, und die Pflicht ist immer geschützt." + ende;
    }

    /// <summary>Was mit dem Wunsch bewiesen nicht besser geht; nur Ziele, bei denen der Plan überhaupt etwas verfehlt.</summary>
    private string Beweissatz(Planmerkmale m, IReadOnlyList<Kostenkriterium> reihenfolge)
    {
        string[] namen = [.. reihenfolge.Where(k => nachbeweis.Contains(k) && m.Anzahl.GetValueOrDefault(k) > 0).Select(Laufvergleichsspalte.Kurzname)];
        return namen.Length == 0 ? string.Empty : $" Weniger geht mit diesem Wunsch bewiesen nicht bei: {string.Join(", ", namen)}.";
    }

    /// <summary>Was beim Nachoptimieren in der Zeile eines Ziels steht.</summary>
    private Zielzeile MitWunsch(Zielzeile z, IReadOnlyDictionary<Kostenkriterium, int> mindestens) =>
        z.Kriterien.Count == 1 && hauptfenster.Einteilung.StufeVon(z.Kriterien[0]) != Stufe.A
            ? z with { MitWunsch = true, Gewuenscht = nachwuensche.Any(w => w.Kriterium == z.Kriterien[0]), Mindestens = Math.Min(z.Wert, mindestens.GetValueOrDefault(z.Kriterien[0])) }
            : z;
}
