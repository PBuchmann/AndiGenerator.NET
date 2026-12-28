// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using Dock.Model.Mvvm.Controls;

namespace AndiGenerator.Presentation;

/// <summary>
/// Leitstand der Generierung (neu am 28.12.2026): Wie gut ist der beste Plan je Stufe und geht es besser, wer sucht gerade und was hat er
/// gefunden, was haben die letzten Verbesserungen gebracht. Hängt nicht vom gewählten Plan ab, nur von der laufenden Generierung.
/// </summary>
public sealed class LeitstandAnsichtViewModel : Document
{
    /// <summary>So viele Verbesserungen stehen in der Liste.</summary>
    private const int FundeHoechstens = 12;

    /// <summary>Hat die Abkühlsuche in dieser Zeit etwas gefunden, kommt sie voran.</summary>
    private static readonly TimeSpan Frisch = TimeSpan.FromSeconds(10);

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private readonly HauptfensterViewModel hauptfenster;
    private string ueberschrift = KeineGenerierung;
    private IReadOnlyList<Stufenstand> stufen = [];
    private IReadOnlyList<Sucherzeile> sucher = [];
    private IReadOnlyList<Fundzeile> funde = [];

    /// <summary>Initialisiert die Ansicht.</summary>
    /// <param name="hauptfenster">Hauptfenster mit der Anzeige der Rechenkerne.</param>
    public LeitstandAnsichtViewModel(HauptfensterViewModel hauptfenster)
    {
        ArgumentNullException.ThrowIfNull(hauptfenster);
        this.hauptfenster = hauptfenster;
        Id = "Leitstand";
        Title = "Leitstand";
        CanClose = true;
        CanFloat = true;
        Anzeige = hauptfenster.Anzeige;
    }

    /// <summary>Holt die Erklärung unter der Ansicht.</summary>
    public static string Erklaerung =>
        "Alle suchen gleichzeitig und teilen sich einen besten Plan: Findet einer einen besseren, rechnen die anderen damit weiter. "
        + "Besser ist ein Plan, wenn er in der höchsten Stufe besser ist, in der sich beide unterscheiden.";

    /// <summary>Holt die Anzeige mit den Rechenkernen.</summary>
    public Generierungsanzeige Anzeige { get; }

    /// <summary>Holt die Überschrift: Kerne und Tempo.</summary>
    public string Ueberschrift
    {
        get => ueberschrift;
        private set => SetProperty(ref ueberschrift, value);
    }

    /// <summary>Holt die Stufen des besten Plans; leer, solange es keinen gibt.</summary>
    public IReadOnlyList<Stufenstand> Stufen
    {
        get => stufen;
        private set => Setzen(ref stufen, value, nameof(Stufen));
    }

    /// <summary>Holt, wer an der Suche beteiligt ist.</summary>
    public IReadOnlyList<Sucherzeile> Sucher
    {
        get => sucher;
        private set => Setzen(ref sucher, value, nameof(Sucher));
    }

    /// <summary>Holt die letzten Verbesserungen, die neueste zuerst.</summary>
    public IReadOnlyList<Fundzeile> Funde
    {
        get => funde;
        private set
        {
            if (Setzen(ref funde, value, nameof(Funde)))
            {
                OnPropertyChanged(nameof(HatFunde));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es schon Verbesserungen gibt.</summary>
    public bool HatFunde => Funde.Count > 0;

    private static string KeineGenerierung => "Keine Generierung aktiv";

    /// <summary>Übernimmt den Stand der Generierung (im Takt der Statusabfrage).</summary>
    /// <param name="stand">Der Stand.</param>
    public void Uebernehmen(Optimierungsstand stand)
    {
        ArgumentNullException.ThrowIfNull(stand);
        if (stand.Maschinenraum is not Maschinenraum raum)
        {
            // Der letzte Stand bleibt stehen: Nach dem Stoppen sieht man, was erreicht ist.
            Ueberschrift = KeineGenerierung;
            Sucher = [.. Sucher.Select(s => s with { Rechnet = false, Zustand = "beendet" })];
            return;
        }

        Ueberschrift = string.Create(Deutsch, $"{(stand.Pausiert ? "Angehalten" : "Generierung läuft")} · {Environment.ProcessorCount} Kerne · {stand.PlaeneProSekunde:N0} Pläne/s");
        Stufen = StufenBilden(stand);
        Sucher = SucherBilden(stand, raum);
        Funde = [.. hauptfenster.Verlauf.Verbesserungen.TakeLast(FundeHoechstens).Reverse().Select(v => new Fundzeile(
            TimeSpan.FromSeconds(v.Sekunden).ToString(v.Sekunden >= 3600 ? @"h\:mm\:ss" : @"m\:ss", Deutsch),
            v.Herkunft,
            v.Aenderungen.Count > 0 ? string.Join(", ", v.Aenderungen.Select(a => a.Text)) : "kleine Verschiebungen in der letzten Stufe"))];
    }

    private static Stufenstand Beweis(string titel, int wert, int? schranke, bool gilt, string sonst)
    {
        (string urteil, Spielraumzustand zustand) = (gilt, schranke) switch
        {
            (false, _) => (sonst, Spielraumzustand.Unbekannt),
            (_, null) => (wert == 0 ? "alles erfüllt" : "noch nicht bewiesen", wert == 0 ? Spielraumzustand.Bestmoeglich : Spielraumzustand.Unbekannt),
            (_, int s) when wert <= s => (wert == 0 ? "alles erfüllt" : "bestmöglich, bewiesen", Spielraumzustand.Bestmoeglich),
            (_, int s) => (string.Create(Deutsch, $"mindestens {s} in jedem Plan"), Spielraumzustand.Offen),
        };
        return new Stufenstand(titel, wert.ToString("N0", Deutsch), wert == 1 ? "Verstoß" : "Verstöße", urteil, zustand);
    }

    private static Stufenstand Punkte(string titel, IEnumerable<Qualitaetskriterium> kriterien, string urteil)
    {
        int punkte = kriterien.Sum(k => k.Punktsumme ?? k.Anzahl ?? 0);
        if (punkte == 0)
        {
            return new Stufenstand(titel, "0", "Punkte", "alles erfüllt", Spielraumzustand.Bestmoeglich);
        }

        return new Stufenstand(titel, punkte.ToString("N0", Deutsch), punkte == 1 ? "Punkt" : "Punkte", urteil, Spielraumzustand.Unbekannt);
    }

    private static string AbkuehlText(Abkuehlstand? a, bool pausiert) => a switch
    {
        null => "Ruht: Sie kann nur Hin- und Rückrunde zusammen planen.",
        _ when pausiert => "angehalten",
        { Fund: null } => "sucht den ersten Plan",
        { Fund: { } f } when f <= Frisch => "kommt voran",
        { Fund: { } f } => string.Create(Deutsch, $"seit {(int)f.TotalMinutes}:{f.Seconds:00} min nichts Besseres"),
    };

    private bool Setzen<T>(ref IReadOnlyList<T> feld, IReadOnlyList<T> neu, string name)
    {
        // Nur bei einer echten Änderung, sonst flackerte die Ansicht im Takt.
        if (feld.SequenceEqual(neu))
        {
            return false;
        }

        feld = neu;
        OnPropertyChanged(name);
        return true;
    }

    private IReadOnlyList<Stufenstand> StufenBilden(Optimierungsstand stand)
    {
        if (hauptfenster.LaufendeBewertung is not Planbewertung bewertung)
        {
            return [];
        }

        Stufeneinteilung einteilung = hauptfenster.Einteilung.Vervollstaendigt();
        IReadOnlyList<Qualitaetskriterium> kriterien = Planqualitaet.Kriterien(bewertung, einteilung);
        int ohneTermin = kriterien.Where(k => k.Kriterium is null).Sum(k => k.Anzahl ?? 0);
        int a = kriterien.Where(k => k.Stufe[0] == 'A' && k.Kriterium is not null).Sum(k => k.Anzahl ?? 0);
        int b = kriterien.Where(k => k.Stufe[0] == 'B').Sum(k => k.Anzahl ?? 0);
        int? schrankeA = stand.Lenkung?.SchrankeA;
        bool aFertig = ohneTermin == 0 && (a == 0 || a <= schrankeA);
        var liste = new List<Stufenstand>
        {
            Beweis("A · Pflicht", a, schrankeA, ohneTermin == 0, string.Create(Deutsch, $"noch {ohneTermin} {(ohneTermin == 1 ? "Spiel" : "Spiele")} ohne gültigen Termin")),
        };
        if (einteilung.B.Count > 0)
        {
            liste.Add(Beweis("B · Wünsche", b, stand.Lenkung?.SchrankeB, aFertig, "zählt erst, wenn A bestmöglich ist"));
        }

        liste.Add(Punkte(einteilung.WieMeinl ? "C · nach der Pflicht" : "C · Güte", kriterien.Where(k => k.Stufe[0] == 'C'), "hier gibt es keinen Beweis"));
        if (einteilung.VierStufen)
        {
            liste.Add(Punkte("D · Feinschliff", kriterien.Where(k => k.Stufe[0] == 'D'), "zählt nur bei gleichem C"));
        }

        return liste;
    }

    private IReadOnlyList<Sucherzeile> SucherBilden(Optimierungsstand stand, Maschinenraum raum)
    {
        Lenkungsstand? l = stand.Lenkung;
        int abkuehlen = l?.VonAbkuehlen ?? 0;
        int teil = l?.VonTeilneuplanung ?? 0;
        int loeser = Math.Max(0, (l?.VonHighs ?? 0) - abkuehlen - teil);
        Highsanzeige? h = Anzeige.Highs;
        bool untergrenze = hauptfenster.LoeserRechnet;
        int inseln = raum.Inseln.Count(i => !i.Spezial);
        static string Zahl(int n) => n.ToString("N0", Deutsch);
        return
        [
            new("Abkühlsuche", "Ändert Pläne Spiel für Spiel, erst grob, dann immer vorsichtiger.", AbkuehlText(stand.Abkuehlen, stand.Pausiert), Zahl(abkuehlen), stand.Abkuehlen is not null && !stand.Pausiert),
            new("Löser", "Rechnet Stufe für Stufe exakt und beweist, was bestmöglich ist.", untergrenze ? $"{hauptfenster.Loesername}: {h?.Schritt ?? "beginnt"}" : "fertig", Zahl(loeser), untergrenze && !stand.Pausiert),
            new("Teilneuplanung", "Plant immer wieder die Spiele einiger Mannschaften neu (mit HiGHS).", stand.Teilneuplanung?.Zustand ?? "ruht", Zahl(teil), stand.Teilneuplanung is { Rechnet: true } && !stand.Pausiert),
            new("Inseln", "Suchen unabhängig voneinander und bringen andere Pläne ein.", inseln == 1 ? "1 Insel" : Zahl(inseln) + " Inseln", Zahl(l?.VonInseln ?? 0), !stand.Pausiert),
        ];
    }
}
