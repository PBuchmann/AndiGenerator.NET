// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Persistence.Plandaten;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Liste der Pläne oben auf der Seite „Ihr Plan“ (Peter, 01.01.2027): Jeder Lauf hebt am Ende seinen besten Plan auf; die Liste stellt
/// den jetzigen und die früheren untereinander, ein Klick zeigt einen. „Neu rechnen“ beginnt trotzdem immer von vorn.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    /// <summary>So viele Pläne sind zu sehen, bis man alle sehen will; mehr schöben die Ansichten darunter aus dem Bild.</summary>
    private const int SichtbarePlaene = 5;

    /// <summary>Kürzere Läufe, die niemand zu Ende rechnen ließ, heben nichts auf.</summary>
    private static readonly TimeSpan Mindestlauf = TimeSpan.FromSeconds(15);

    private IReadOnlyList<FruehererPlan> fruehere = [];
    private FruehererPlan? gewaehlt;
    private Laufplan? dieserLauf;
    private (Schwerpunktlauf Lauf, Planbewertung Bewertung)? gezeigterLauf;
    private Laufvergleich? planvergleich;
    private bool allePlaene;
    private bool mitFeinschliff;
    private int listenstand;
    private string fruehertext = string.Empty;
    private IRelayCommand<Laufvergleichszeile?>? planZeigenCommand;
    private IRelayCommand? allePlaeneCommand;
    private IRelayCommand? feinschliffCommand;
    private IAsyncRelayCommand? umbenennenCommand;
    private IAsyncRelayCommand? planLoeschenCommand;
    private IRelayCommand? fruehereZeigenCommand;

    /// <summary>Holt die Liste der Pläne, oder <c>null</c>, solange es keinen gibt.</summary>
    public Laufvergleich? Laufvergleich
    {
        get => planvergleich;
        private set
        {
            if (SetProperty(ref planvergleich, value))
            {
                OnPropertyChanged(nameof(HatPlaene));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es einen Plan zu zeigen gibt.</summary>
    public bool HatPlaene => Laufvergleich is not null;

    /// <summary>Holt die Aufschrift des Knopfs auf der ersten Seite, z. B. „Frühere Pläne ansehen (3)“; leer, wenn es keine gibt.</summary>
    public string Fruehertext
    {
        get => fruehertext;
        private set
        {
            if (SetProperty(ref fruehertext, value))
            {
                OnPropertyChanged(nameof(HatFruehere));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es zu dieser Staffel Pläne früherer Läufe gibt.</summary>
    public bool HatFruehere => Fruehertext.Length > 0;

    /// <summary>Holt den Befehl für einen Klick auf einen Plan der Liste: Die Seite zeigt ihn.</summary>
    public IRelayCommand<Laufvergleichszeile?> PlanZeigenCommand => planZeigenCommand ??= new RelayCommand<Laufvergleichszeile?>(zeile => PlanZeigen(zeile?.Lauf));

    /// <summary>Holt den Befehl, der alle Pläne in die Liste holt.</summary>
    public IRelayCommand AllePlaeneCommand => allePlaeneCommand ??= new RelayCommand(() =>
    {
        allePlaene = true;
        ListeNeu();
    });

    /// <summary>Holt die Aufschrift des Knopfs, der die Spalten des Feinschliffs ein- und ausblendet.</summary>
    public string Feinschlifftext => mitFeinschliff ? "Feinschliff ausblenden" : "Feinschliff zeigen";

    /// <summary>Holt den Befehl dazu.</summary>
    public IRelayCommand FeinschliffCommand => feinschliffCommand ??= new RelayCommand(() =>
    {
        mitFeinschliff = !mitFeinschliff;
        OnPropertyChanged(nameof(Feinschlifftext));
        ListeNeu();
    });

    /// <summary>Holt den Befehl, der dem gezeigten Plan einen eigenen Namen gibt.</summary>
    public IAsyncRelayCommand UmbenennenCommand => umbenennenCommand ??= new AsyncRelayCommand(UmbenennenAsync, () => Gespeicherter is not null);

    /// <summary>Holt den Befehl, der den gezeigten Plan nach einer Rückfrage löscht.</summary>
    public IAsyncRelayCommand PlanLoeschenCommand => planLoeschenCommand ??= new AsyncRelayCommand(PlanLoeschenAsync, () => Gespeicherter is not null);

    /// <summary>Holt den Befehl „Frühere Pläne ansehen“ der ersten Seite: die Seite „Ihr Plan“, ohne zu rechnen.</summary>
    public IRelayCommand FruehereZeigenCommand => fruehereZeigenCommand ??= new RelayCommand(FruehereZeigen);

    private static DateOnly Heute => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Holt den gezeigten Plan, wie er gespeichert ist; <c>null</c>, solange er noch gerechnet wird.</summary>
    private Laufplan? Gespeicherter => gewaehlt?.Datei ?? (Laeuft ? null : dieserLauf);

    /// <summary>Die Aufschrift des Knopfs zu den Plänen früherer Läufe.</summary>
    /// <param name="s">Die Sitzung der Staffel.</param>
    /// <returns>Zum Beispiel „Frühere Pläne ansehen (3)“; leer, wenn es keine gibt.</returns>
    internal static string Fruehertitel(Plansitzung s) => s.Laufplaene().Count is > 0 and int n ? $"Frühere Pläne ansehen ({n})" : string.Empty;

    private static string Zusatz(TimeSpan rechenzeit, bool wieMeinl) => Planfazit.Dauer(rechenzeit) + (wieMeinl ? " · Wertung wie Meinl" : string.Empty);

    /// <summary>
    /// Wo ein Plan eine bewiesene Grenze erreicht. Die Grenzen gelten der Reihe nach: Eine spätere sagt über einen Plan nur etwas, wenn er bei
    /// allem Wichtigeren so gut ist wie der des Laufs, der sie bewiesen hat.
    /// </summary>
    private static IReadOnlyCollection<Kostenkriterium> AnDerGrenze(Schwerpunktlauf lauf, Planmerkmale plan, int wuensche)
    {
        bool vorn = wuensche == 0 || wuensche <= lauf.SchrankeB || (lauf.Merkmale is not null && wuensche <= lauf.WuenscheVorn);
        bool danach = vorn && lauf.Grenzen.Where(g => g.Art == Grenzart.Vorn).All(g => g.Summe(plan.Anzahl) <= Math.Max(g.Wert, lauf.Merkmale is { } m ? g.Summe(m.Anzahl) : 0));
        return
        [
            .. lauf.Grenzen
                .Where(g => g.Summe(plan.Anzahl) <= g.Wert && g.Art switch
                {
                    Grenzart.Vorn => vorn,
                    Grenzart.Danach => danach,
                    _ => true,
                })
                .SelectMany(g => g.Gewichte.Keys)
                .Distinct(),
        ];
    }

    /// <summary>Was bewiesen in keinem Plan mit bestmöglicher Pflicht seltener vorkommt, je Ziel.</summary>
    private static Dictionary<Kostenkriterium, int> FuerAllePlaene(IReadOnlyList<Gruppengrenze> grenzen)
    {
        Dictionary<Kostenkriterium, int> jeZiel = grenzen.Where(g => g.Art == Grenzart.Allein).ToDictionary(g => g.Gewichte.Keys.Single(), g => g.Wert);

        // Was in der ersten Gruppe immer vorgeht (die Koppeln), dessen Grenze steht auch darin.
        foreach (Gruppengrenze g in grenzen.Where(g => g.Art == Grenzart.Vorn && g.Gewichte.Values.Count(w => w == Stufeneinteilung.Vorangewicht) == 1))
        {
            Kostenkriterium k = g.Gewichte.First(w => w.Value == Stufeneinteilung.Vorangewicht).Key;
            jeZiel[k] = Math.Max(jeZiel.GetValueOrDefault(k), g.Wert / Stufeneinteilung.Vorangewicht);
        }

        return jeZiel;
    }

    /// <summary>Ob es zu dieser Staffel frühere Läufe gibt (beim Öffnen und nach jeder Änderung).</summary>
    private void FruehereZaehlen() => Fruehertext = hauptfenster.Sitzung is { } s ? Fruehertitel(s) : string.Empty;

    /// <summary>Holt und bewertet die Pläne früherer Läufe.</summary>
    private void FruehereLaden(Plansitzung s)
    {
        fruehere =
        [
            .. s.Laufplaene().Where(l => l.Pfad != dieserLauf?.Pfad).Select(l =>
            {
                IReadOnlyList<Spiel> plan = [.. l.Spiele.Select(p => new Spiel(p.Zeitpunkt, p.Heim, p.Gast, p.Spiellokal))];
                Planbewertung bewertung = s.Bewerten(plan);
                return new FruehererPlan(l, plan, bewertung, Planmerkmale.Aus(bewertung, hauptfenster.Einteilung));
            }),
        ];
        FruehereZaehlen();
    }

    /// <summary>Hebt den besten Plan eines beendeten Laufs auf; gibt es genau diesen schon, bleibt es dabei.</summary>
    /// <param name="stand">Der letzte Stand.</param>
    /// <param name="wunsch">Was beim Nachoptimieren gewünscht war, oder leer.</param>
    /// <param name="auchKurz">Ob auch ein sehr kurzer Lauf bleibt.</param>
    private void LaufAufheben(Schwerpunktstand stand, string wunsch = "", bool auchKurz = false)
    {
        if (wahlSitzung is not { } s || stand.Lauf is not { Merkmale: not null, Plan: { Count: > 0 } plan } || (stand.Zeit < Mindestlauf && !stand.Fertig && !auchKurz))
        {
            return;
        }

        try
        {
            HashSet<GespeichertesSpiel> spiele = [.. plan.Select(p => new GespeichertesSpiel(p.Zeitpunkt, p.Heim, p.Gast, p.Spiellokal))];
            dieserLauf = s.Laufplaene().FirstOrDefault(l => spiele.SetEquals(l.Spiele)) ?? s.LaufplanSpeichern(string.Empty, stand.Zeit, basisEinteilung.WieMeinl, plan, wunsch);

            // Derselbe Plan stünde sonst zweimal in der Liste (er ist schon exportiert oder in einem früheren Lauf gefunden).
            fruehere = [.. fruehere.Where(f => f.Datei.Pfad != dieserLauf.Pfad)];
            gewaehlt = gewaehlt?.Datei.Pfad == dieserLauf.Pfad ? null : gewaehlt;
            FruehereZaehlen();
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            // Der Plan selbst ist noch da und lässt sich exportieren; nur aufgehoben ist er nicht.
            dieserLauf = null;
        }
    }

    /// <summary>Solange in dieser Sitzung nicht gerechnet wurde: kein Plan, nur was schon bewiesen ist.</summary>
    private Schwerpunktlauf OhneLauf() => MitWissen(new Schwerpunktlauf(Schwerpunkt.Wuensche, [], null, Schwerpunktzustand.Ausgereizt, TimeSpan.Zero, null, null));

    /// <summary>Ein früherer Plan, als käme er aus dem jetzigen Lauf: Dessen Grenzen gelten auch für ihn.</summary>
    private Schwerpunktlauf LaufVon(Plansitzung s, FruehererPlan frueher, Schwerpunktlauf? jetzt)
    {
        Schwerpunktlauf lauf = jetzt ?? OhneLauf();
        Schwerpunktlauf l = lauf with
        {
            Plan = frueher.Plan,
            Merkmale = frueher.Merkmale,
            Zustand = Schwerpunktzustand.Ausgereizt,
            SeitVerbesserung = TimeSpan.Zero,
            LoeserRechnet = false,
            Schlechteste = string.Empty,
        };
        int wuensche = Sucheinteilung(s, l, s.Optionen).Einteilung.B.Sum(k => frueher.Merkmale.Anzahl.GetValueOrDefault(k));
        return l with { WuenscheVorn = wuensche, Bewiesen = AnDerGrenze(lauf, frueher.Merkmale, wuensche) };
    }

    /// <summary>Stellt den jetzigen Lauf und die früheren untereinander.</summary>
    private void VergleichBilden(Plansitzung s, Zielbild bild, bool laeuft)
    {
        Stufeneinteilung einteilung = hauptfenster.Einteilung;
        Schwerpunktlauf? jetzt = wahlstand?.Lauf;
        Vergleichsplan Plan(string name, string zusatz, Schwerpunktlauf l, Planbewertung bewertung, Laufplan? lauf) => new(
            name,
            zusatz,
            einteilung.Zaehlen(bewertung).OhneTermin,
            l.Merkmale!,
            Strafpunkte(s, l, bewertung),
            [.. Zielliste.Bewiesen(l, bewertung, einteilung, Sucheinteilung(s, l, s.Optionen).Einteilung.B, ausweichgrenze ?? 0).Keys],
            lauf) { Meinlpunkte = basisEinteilung.WieMeinl ? null : Meinlpunkte(l)?.Summe };

        var plaene = new List<Vergleichsplan>();
        if (jetzt is { Merkmale: { } merkmale } && LaufBewerten(s, jetzt) is { } meine)
        {
            string name = (laeuft, dieserLauf, nachlauf) switch
            {
                (false, { } d, _) => FruehererPlan.Bezeichnung(d, Heute),
                (_, _, true) => Nachname(null),
                _ => "Dieser Lauf",
            };
            Schwerpunktlauf l = jetzt with { Bewiesen = [.. jetzt.Bewiesen.Union(AnDerGrenze(jetzt, merkmale, jetzt.WuenscheVorn))] };
            plaene.Add(Plan(name, laeuft ? string.Empty : Zusatz(wahlstand!.Zeit, basisEinteilung.WieMeinl), l, meine, null) with { Rechnet = laeuft });
        }

        plaene.AddRange(fruehere.Select(f => Plan(FruehererPlan.Bezeichnung(f.Datei, Heute), Zusatz(f.Datei.Rechenzeit, f.Datei.WieMeinl), LaufVon(s, f, jetzt), f.Bewertung, f.Datei)));
        Schwerpunktlauf bekannt = jetzt ?? OhneLauf();
        IReadOnlyList<Gruppengrenze> grenzen = bekannt.Grenzen;
        int? pflicht = bekannt.SchrankeA ?? grenzen.FirstOrDefault(g => g.Art == Grenzart.Pflicht)?.Wert;
        if (plaene.Count == 0)
        {
            Laufvergleich = null;
            return;
        }

        Laufvergleich = Laufvergleich.Bilden(
            plaene,
            Math.Max(0, plaene.FindIndex(p => p.Lauf?.Pfad == gewaehlt?.Datei.Pfad)),
            bild.Reihenfolge.Select(k => (k, bild.Farben[k])),
            (pflicht, FuerAllePlaene(grenzen)),
            zielwahl,
            allePlaene ? int.MaxValue : SichtbarePlaene,
            mitFeinschliff).MitGrenze(bild.Kurve.Jetzt.Grenze, plaene.Min(p => p.Strafpunkte));
    }

    /// <summary>Bildet die Liste neu, auch wenn sich kein Plan geändert hat.</summary>
    private void ListeNeu()
    {
        listenstand++;
        KachelnBilden();
    }

    private void PlanZeigen(Laufplan? lauf)
    {
        gewaehlt = lauf is null ? null : fruehere.FirstOrDefault(f => f.Datei.Pfad == lauf.Pfad);
        if (gewaehlt is not null && Ansicht == Planansicht.Verlauf)
        {
            // Die Kurve gehört zum Lauf; sonst bliebe die Ansicht stehen, und der Klick täte scheinbar nichts.
            Ansicht = Planansicht.Mannschaften;
        }

        KachelnBilden();
    }

    private void FruehereZeigen()
    {
        if (hauptfenster.Sitzung is not { } s || Laeuft)
        {
            return;
        }

        SeiteVorbereiten(s);
        if (fruehere.Count > 0)
        {
            Seite = Normalseite.Wahl;
            PlanZeigen(fruehere[0].Datei);
            LaufGeaendert();
        }
    }

    private async Task UmbenennenAsync()
    {
        if (Gespeicherter is not { } lauf || wahlSitzung is not { } s
            || await hauptfenster.Oberflaeche.TextEingebenAsync("Plan umbenennen", "Name des Plans:", FruehererPlan.Bezeichnung(lauf, Heute)).ConfigureAwait(true) is not { } name
            || name.Trim() == FruehererPlan.Bezeichnung(lauf, Heute))
        {
            return;
        }

        try
        {
            Laufplan neu = s.LaufplanUmbenennen(lauf, name.Trim());
            dieserLauf = dieserLauf?.Pfad == neu.Pfad ? neu : dieserLauf;
            fruehere = [.. fruehere.Select(f => f.Datei.Pfad == neu.Pfad ? f with { Datei = neu } : f)];
            gewaehlt = gewaehlt is null ? null : fruehere.FirstOrDefault(f => f.Datei.Pfad == gewaehlt.Datei.Pfad);
            ListeNeu();
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException or PlanDatenFormatException)
        {
            await hauptfenster.Oberflaeche.MeldenAsync("Plan umbenennen", fehler.Message).ConfigureAwait(true);
        }
    }

    private async Task PlanLoeschenAsync()
    {
        if (Gespeicherter is not { } lauf || wahlSitzung is not { } s
            || !await hauptfenster.Oberflaeche.FragenAsync("Plan löschen", $"„{FruehererPlan.Bezeichnung(lauf, Heute)}“ löschen? Der Plan lässt sich danach nicht wiederherstellen.").ConfigureAwait(true))
        {
            return;
        }

        try
        {
            s.LaufplanLoeschen(lauf);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            await hauptfenster.Oberflaeche.MeldenAsync("Plan löschen", fehler.Message).ConfigureAwait(true);
            return;
        }

        if (gewaehlt is null)
        {
            // Der Plan des letzten Laufs: Mit ihm gehen auch seine Kurve und seine Grenzen.
            wahlstand = null;
            dieserLauf = null;
            ZieleLeeren();
        }

        fruehere = [.. fruehere.Where(f => f.Datei.Pfad != lauf.Pfad)];
        FruehereZaehlen();
        if (wahlstand is null && fruehere.Count == 0)
        {
            WahlAbbrechen();
            Seite = Normalseite.Start;
            return;
        }

        PlanZeigen(wahlstand is null ? fruehere[0].Datei : null);
    }
}
