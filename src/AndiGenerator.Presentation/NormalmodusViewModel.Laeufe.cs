// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Persistence.Plandaten;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Pläne früherer Läufe (Peter, 01.01.2027): Jeder Lauf hebt am Ende seinen besten Plan auf. Die Seite „Ihr Plan“ stellt sie
/// nebeneinander; ein Klick zeigt einen, und jeder lässt sich nehmen. Die Suche beginnt trotzdem immer von vorn.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    /// <summary>Kürzere Läufe, die niemand zu Ende rechnen ließ, heben nichts auf.</summary>
    private static readonly TimeSpan Mindestlauf = TimeSpan.FromSeconds(15);

    private IReadOnlyList<FruehererPlan> fruehere = [];
    private FruehererPlan? gewaehlt;
    private Laufplan? dieserLauf;
    private (Schwerpunktlauf Lauf, Planbewertung Bewertung)? gezeigterLauf;
    private Laufvergleich? planvergleich;
    private string fruehertext = string.Empty;
    private IRelayCommand<Laufvergleichszeile?>? planZeigenCommand;
    private IAsyncRelayCommand<Laufvergleichszeile?>? planLoeschenCommand;
    private IRelayCommand? fruehereZeigenCommand;

    /// <summary>Holt die Liste „Pläne im Vergleich“, oder <c>null</c>, solange es keinen früheren Lauf gibt.</summary>
    public Laufvergleich? Laufvergleich
    {
        get => planvergleich;
        private set
        {
            if (SetProperty(ref planvergleich, value))
            {
                OnPropertyChanged(nameof(VergleichOben));
                OnPropertyChanged(nameof(VergleichUnten));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob die Liste anstelle der Kurve steht: wenn man nur die früheren Pläne ansieht.</summary>
    public bool VergleichOben => Laufvergleich is not null && wahlstand is null;

    /// <summary>Holt einen Wert, der angibt, ob die Liste unter der Kurve steht.</summary>
    public bool VergleichUnten => Laufvergleich is not null && wahlstand is not null;

    /// <summary>Holt, wessen Ziele die Seite zeigt, solange es nicht die des jetzigen Laufs sind; sonst leer.</summary>
    public string GezeigterName => gewaehlt is { } f && wahlstand is not null ? "Ziele: " + FruehererPlan.Bezeichnung(f.Datei, Heute) : string.Empty;

    /// <summary>Holt einen Wert, der angibt, ob dieser Name da steht.</summary>
    public bool HatGezeigterName => GezeigterName.Length > 0;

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

    /// <summary>Holt den Befehl, der den Plan eines früheren Laufs nach einer Rückfrage löscht.</summary>
    public IAsyncRelayCommand<Laufvergleichszeile?> PlanLoeschenCommand => planLoeschenCommand ??= new AsyncRelayCommand<Laufvergleichszeile?>(PlanLoeschenAsync);

    /// <summary>Holt den Befehl „Frühere Pläne ansehen“ der ersten Seite: die Seite „Ihr Plan“, ohne zu rechnen.</summary>
    public IRelayCommand FruehereZeigenCommand => fruehereZeigenCommand ??= new RelayCommand(FruehereZeigen);

    private static DateOnly Heute => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Die Aufschrift des Knopfs zu den Plänen früherer Läufe.</summary>
    /// <param name="s">Die Sitzung der Staffel.</param>
    /// <returns>Zum Beispiel „Frühere Pläne ansehen (3)“; leer, wenn es keine gibt.</returns>
    internal static string Fruehertitel(Plansitzung s) => s.Laufplaene().Count is > 0 and int n ? $"Frühere Pläne ansehen ({n})" : string.Empty;

    private static string Zusatz(TimeSpan rechenzeit, bool wieMeinl) => Planfazit.Dauer(rechenzeit) + (wieMeinl ? " · Wertung wie Meinl" : string.Empty);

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
    private void LaufAufheben(Schwerpunktstand stand)
    {
        if (wahlSitzung is not { } s || stand.Lauf is not { Merkmale: not null, Plan: { Count: > 0 } plan } || (stand.Zeit < Mindestlauf && !stand.Fertig))
        {
            return;
        }

        try
        {
            HashSet<GespeichertesSpiel> spiele = [.. plan.Select(p => new GespeichertesSpiel(p.Zeitpunkt, p.Heim, p.Gast, p.Spiellokal))];
            dieserLauf = s.Laufplaene().FirstOrDefault(l => spiele.SetEquals(l.Spiele)) ?? s.LaufplanSpeichern(string.Empty, stand.Zeit, basisEinteilung.WieMeinl, plan);
            FruehereZaehlen();
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            // Der Plan selbst ist noch da und lässt sich nehmen; nur aufgehoben ist er nicht.
            dieserLauf = null;
        }
    }

    /// <summary>Ein früherer Plan, als käme er aus dem jetzigen Lauf: Dessen Grenzen gelten auch für ihn.</summary>
    private Schwerpunktlauf LaufVon(Plansitzung s, FruehererPlan frueher, Schwerpunktlauf? jetzt)
    {
        Schwerpunktlauf l = (jetzt ?? new Schwerpunktlauf(Schwerpunkt.Wuensche, [], null, Schwerpunktzustand.Ausgereizt, TimeSpan.Zero, null, null)) with
        {
            Plan = frueher.Plan,
            Merkmale = frueher.Merkmale,
            Zustand = Schwerpunktzustand.Ausgereizt,
            SeitVerbesserung = TimeSpan.Zero,
            LoeserRechnet = false,
            Schlechteste = string.Empty,
        };
        return l with
        {
            WuenscheVorn = Sucheinteilung(s, l, s.Optionen).Einteilung.B.Sum(k => frueher.Merkmale.Anzahl.GetValueOrDefault(k)),
            Bewiesen = [.. l.Grenzen.Where(g => g.Gewichte.Sum(e => e.Value * frueher.Merkmale.Anzahl.GetValueOrDefault(e.Key)) <= g.Wert).SelectMany(g => g.Gewichte.Keys)],
        };
    }

    /// <summary>Stellt den jetzigen Lauf und die früheren nebeneinander.</summary>
    private void VergleichBilden(Schwerpunktlauf lauf, Zielbild bild, bool laeuft)
    {
        if (fruehere.Count == 0)
        {
            Laufvergleich = null;
            return;
        }

        var plaene = new List<(string Name, string Zusatz, Planmerkmale Merkmale, Laufplan? Lauf)>();
        if (wahlstand is { } st)
        {
            plaene.Add(("Dieser Lauf", laeuft ? "rechnet noch" : Zusatz(st.Zeit, basisEinteilung.WieMeinl), lauf.Merkmale!, null));
        }

        plaene.AddRange(fruehere.Select(f => (FruehererPlan.Bezeichnung(f.Datei, Heute), Zusatz(f.Datei.Rechenzeit, f.Datei.WieMeinl), f.Merkmale, (Laufplan?)f.Datei)));
        int nummer = plaene.FindIndex(p => p.Lauf?.Pfad == gewaehlt?.Datei.Pfad);
        Laufvergleich = Laufvergleich.Bilden(plaene, Math.Max(0, nummer), bild.Reihenfolge.Select(k => (k, bild.Farben[k])));
    }

    private void PlanZeigen(Laufplan? lauf)
    {
        gewaehlt = lauf is null ? null : fruehere.FirstOrDefault(f => f.Datei.Pfad == lauf.Pfad);
        OnPropertyChanged(nameof(GezeigterName));
        OnPropertyChanged(nameof(HatGezeigterName));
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

    private async Task PlanLoeschenAsync(Laufvergleichszeile? zeile)
    {
        if (zeile?.Lauf is not { } lauf || wahlSitzung is not { } s
            || !await hauptfenster.Oberflaeche.FragenAsync("Plan löschen", $"„{zeile.Name}“ löschen? Der Plan lässt sich danach nicht wiederherstellen.").ConfigureAwait(true))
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

        fruehere = [.. fruehere.Where(f => f.Datei.Pfad != lauf.Pfad)];
        FruehereZaehlen();
        if (wahlstand is null && fruehere.Count == 0)
        {
            WahlAbbrechen();
            Seite = Normalseite.Start;
            return;
        }

        // War es der gezeigte, zeigt die Seite wieder den jetzigen Lauf oder, ohne einen, den neuesten früheren.
        Laufplan? ersatz = wahlstand is null ? fruehere[0].Datei : null;
        PlanZeigen(gewaehlt?.Datei.Pfad == lauf.Pfad ? ersatz : gewaehlt?.Datei);
    }
}
