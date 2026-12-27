// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using CommunityToolkit.Mvvm.Input;
using Dock.Model.Mvvm.Controls;

namespace AndiGenerator.Presentation;

/// <summary>
/// Einstellungen der Staffel (Original <c>TFormOptions</c>, nicht modal): Rundenplanung, Doppelrunde mit Viertelrunden,
/// Freitag bei der 60-km-Regel und alle Gewichtungen. Jede Änderung wird wie im Original sofort gespeichert und von der
/// laufenden Generierung übernommen. Als Dokument im Andock-Layout kann der Dialog neben den Ansichten offen bleiben.
/// </summary>
public sealed class OptionenAnsichtViewModel : Document
{
    private readonly HauptfensterViewModel hauptfenster;
    private bool laden;
    private Verband verband;
    private bool freitag;
    private int mindestabstand;
    private bool wochenendeDazwischen;
    private int mindestpause;
    private bool paralleleBeachten;
    private bool spielfreiAmPflichtspieltag;
    private int rundenplanung;
    private bool doppelrunde;
    private bool automatischeMitte;
    private DateTime? mitte1;
    private DateTime? mitte2;
    private IReadOnlyList<GewichtungsEintrag> planGewichte = [];
    private IReadOnlyList<GewichtungsEintrag> kostenartGewichte = [];
    private IReadOnlyList<GewichtungsEintrag> mannschaftsGewichte = [];

    /// <summary>Initialisiert die Einstellungen.</summary>
    /// <param name="hauptfenster">Hauptfenster.</param>
    public OptionenAnsichtViewModel(HauptfensterViewModel hauptfenster)
    {
        ArgumentNullException.ThrowIfNull(hauptfenster);
        this.hauptfenster = hauptfenster;
        Id = "Einstellungen";
        verband = hauptfenster.GewaehlterVerband;
        Title = "Einstellungen";
        CanClose = true;
        CanFloat = true;
        StandardCommand = new AsyncRelayCommand(StandardAsync);
        Laden();
    }

    /// <summary>Holt die Namen der Rundenplanungen (Reihenfolge wie <see cref="Domain.Optionen.Rundenplanung"/>).</summary>
    public static IReadOnlyList<string> Rundenplanungen { get; } =
    [
        "Vor- und Rückrunde planen", "Halbrunde planen", "Nur Vorrunde planen", "Nur Rückrunde planen",
        "Coronarunde planen (nur die nicht gespielten Spiele der Rückrunde)",
    ];

    /// <summary>Holt die Verbände zur Auswahl.</summary>
    public static IReadOnlyList<Verband> Verbaende => Verband.Alle;

    /// <summary>Holt die wählbaren Mindestabstände in Tagen.</summary>
    public static IReadOnlyList<int> Mindestabstaende { get; } = [.. Enumerable.Range(1, 14)];

    /// <summary>Holt die wählbaren Mindestpausen in Stunden (0 = aus).</summary>
    public static IReadOnlyList<int> Mindestpausen { get; } = [.. Enumerable.Range(0, 25)];

    /// <summary>
    /// Holt oder setzt das Verbandsprofil (Peter, 19.12.2026). Die Wahl gilt sofort für die geöffnete Staffel, mit Abständen,
    /// Mindestspielen und Kriterien (Peter, 26.12.2026), und ist beim nächsten Öffnen vorgewählt.
    /// </summary>
    public Verband GewaehlterVerband
    {
        get => verband;
        set
        {
            if (value is not null && SetProperty(ref verband, value) && !laden)
            {
                _ = VerbandWechselnAsync(value);
            }
        }
    }

    /// <summary>
    /// Holt oder setzt den Mindestabstand in Tagen zwischen zwei Spielen einer Mannschaft (Peter, 20.12.2026; Kriterium
    /// „Mindestabstand“, vorbelegt nach dem Verband).
    /// </summary>
    public int Mindestabstand
    {
        get => mindestabstand;
        set
        {
            if (SetProperty(ref mindestabstand, value))
            {
                Aendern(o => o with { Mindestabstand = value });
            }
        }
    }

    /// <summary>Holt oder setzt einen Wert, der angibt, ob höchstens ein Spiel je Woche sein soll (statt des Mindestabstands).</summary>
    public bool WochenendeDazwischen
    {
        get => wochenendeDazwischen;
        set
        {
            if (SetProperty(ref wochenendeDazwischen, value))
            {
                OnPropertyChanged(nameof(MindestabstandWaehlbar));
                Aendern(o => o with { WochenendeDazwischen = value });
            }
        }
    }

    /// <summary>
    /// Holt oder setzt die Mindestpause in Stunden zwischen Heim- und Auswärtsspiel einer Mannschaft (Peter, 21.12.2026; 0 = aus);
    /// kürzer ist ein ungültiger Termin.
    /// </summary>
    public int MindestpauseHeimAuswaerts
    {
        get => mindestpause;
        set
        {
            if (SetProperty(ref mindestpause, value))
            {
                Aendern(o => o with { MindestpauseHeimAuswaerts = value });
            }
        }
    }

    /// <summary>
    /// Holt oder setzt einen Wert, der angibt, ob Spiele zur selben Zeit wie eine Nachbarmannschaft zählen (Peter, 27.12.2026; vorbelegt
    /// nach dem Verband, dort wie im Meinl-Generator).
    /// </summary>
    public bool ParalleleBeachten
    {
        get => paralleleBeachten;
        set
        {
            if (SetProperty(ref paralleleBeachten, value) && !laden && hauptfenster.ParalleleWaehlen(value))
            {
                Laden();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob sich das wählen lässt (nicht bei „zusammen/im Wechsel mit“).</summary>
    public bool ParalleleWaehlbar => hauptfenster.ParalleleWaehlbar;

    /// <summary>Holt einen Wert, der angibt, ob der Mindestabstand gilt (nicht, wenn ein Wochenende dazwischen liegen muss).</summary>
    public bool MindestabstandWaehlbar => !WochenendeDazwischen;

    /// <summary>Holt oder setzt einen Wert, der angibt, ob Freitagsspiele bei der 60-km-Regel zulässig sind.</summary>
    public bool FreitagZaehltZumWochenende
    {
        get => freitag;
        set
        {
            if (SetProperty(ref freitag, value))
            {
                Aendern(o => o with { FreitagZaehltZumWochenende = value });
            }
        }
    }

    /// <summary>
    /// Holt oder setzt einen Wert, der angibt, ob bei ungerader Mannschaftszahl am Pflichtspieltag eine Mannschaft spielfrei
    /// sein darf, wenn sie in der Woche davor gespielt hat (Befund #33).
    /// </summary>
    public bool SpielfreiAmPflichtspieltag
    {
        get => spielfreiAmPflichtspieltag;
        set
        {
            if (SetProperty(ref spielfreiAmPflichtspieltag, value))
            {
                Aendern(o => o with { SpielfreiAmPflichtspieltag = value });
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob die Rundenplanung wählbar ist (nicht bei „(HR)“ bzw. „(FR)“ im Klassennamen).</summary>
    public bool RundenplanungWaehlbar => hauptfenster.VorgegebeneRundenplanung is null;

    /// <summary>Holt den Hinweis zur vom Klassennamen vorgegebenen Halbrunde (leer, wenn wählbar).</summary>
    public string Rundenhinweis => hauptfenster.VorgegebeneRundenplanung switch
    {
        Rundenplanung.NurVorrunde => "„(HR)“ im Klassennamen: Es wird nur die Hinrunde geplant.",
        Rundenplanung.NurRueckrunde => "„(FR)“ im Klassennamen: Es wird nur die Rückrunde geplant.",
        _ => string.Empty,
    };

    /// <summary>Holt oder setzt die Rundenplanung als Index in <see cref="Rundenplanungen"/>.</summary>
    public int RundenplanungIndex
    {
        get => rundenplanung;
        set
        {
            if (value >= 0 && SetProperty(ref rundenplanung, value))
            {
                Aendern(o => o with { Rundenplanung = (Rundenplanung)value });
            }
        }
    }

    /// <summary>Holt oder setzt einen Wert, der angibt, ob eine Doppelrunde (vier Viertelrunden) geplant wird.</summary>
    public bool Doppelrunde
    {
        get => doppelrunde;
        set
        {
            if (SetProperty(ref doppelrunde, value))
            {
                OnPropertyChanged(nameof(MittenBearbeitbar));
                Aendern(o => o with { Doppelrunde = value });
            }
        }
    }

    /// <summary>Holt oder setzt einen Wert, der angibt, ob die Enddaten der Viertelrunden automatisch ermittelt werden.</summary>
    public bool AutomatischeMitte
    {
        get => automatischeMitte;
        set
        {
            if (!SetProperty(ref automatischeMitte, value))
            {
                return;
            }

            OnPropertyChanged(nameof(MittenBearbeitbar));

            // Wie im Original: Beim Umschalten stehen die automatisch ermittelten Daten als Vorschlag in den Feldern.
            Aendern(o => o with
            {
                AutomatischeMitte = value,
                Mitte1 = mitte1 is DateTime a ? DateOnly.FromDateTime(a) : o.Mitte1,
                Mitte2 = mitte2 is DateTime b ? DateOnly.FromDateTime(b) : o.Mitte2,
            });
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob die Enddaten der Viertelrunden von Hand eingegeben werden können.</summary>
    public bool MittenBearbeitbar => Doppelrunde && !AutomatischeMitte;

    /// <summary>Holt oder setzt das Enddatum der 1. Viertelrunde.</summary>
    public DateTime? Mitte1
    {
        get => mitte1;
        set
        {
            if (SetProperty(ref mitte1, value) && value is DateTime datum)
            {
                Aendern(o => o with { Mitte1 = DateOnly.FromDateTime(datum) });
            }
        }
    }

    /// <summary>Holt oder setzt das Enddatum der 3. Viertelrunde.</summary>
    public DateTime? Mitte2
    {
        get => mitte2;
        set
        {
            if (SetProperty(ref mitte2, value) && value is DateTime datum)
            {
                Aendern(o => o with { Mitte2 = DateOnly.FromDateTime(datum) });
            }
        }
    }

    /// <summary>Holt die Gewichtungen der Plan-Kostenarten.</summary>
    public IReadOnlyList<GewichtungsEintrag> PlanGewichte
    {
        get => planGewichte;
        private set => SetProperty(ref planGewichte, value);
    }

    /// <summary>Holt die Gewichtungen der Kostenarten für alle Mannschaften.</summary>
    public IReadOnlyList<GewichtungsEintrag> KostenartGewichte
    {
        get => kostenartGewichte;
        private set => SetProperty(ref kostenartGewichte, value);
    }

    /// <summary>Holt die Gewichtungen aller Kosten je Mannschaft.</summary>
    public IReadOnlyList<GewichtungsEintrag> MannschaftsGewichte
    {
        get => mannschaftsGewichte;
        private set => SetProperty(ref mannschaftsGewichte, value);
    }

    /// <summary>Holt den Befehl „Standard wiederherstellen“.</summary>
    public IAsyncRelayCommand StandardCommand { get; }

    /// <summary>Liest die Werte aus den aktuellen Optionen der Staffel (nach Öffnen oder Änderungen von außen).</summary>
    internal void Laden()
    {
        Berechnungsoptionen? o = hauptfenster.Optionen;
        Staffel? staffel = hauptfenster.Staffel;
        if (o is null || staffel is null)
        {
            return;
        }

        laden = true;
        try
        {
            GewaehlterVerband = hauptfenster.GewaehlterVerband;
            FreitagZaehltZumWochenende = o.FreitagZaehltZumWochenende;
            Mindestabstand = o.Mindestabstand;
            WochenendeDazwischen = o.WochenendeDazwischen;
            MindestpauseHeimAuswaerts = o.MindestpauseHeimAuswaerts;
            ParalleleBeachten = o.Fuer(MannschaftsKostenart.ParalleleSpiele) != Gewichtung.NichtBeruecksichtigen;
            OnPropertyChanged(nameof(ParalleleWaehlbar));
            SpielfreiAmPflichtspieltag = o.SpielfreiAmPflichtspieltag;
            RundenplanungIndex = (int)o.Rundenplanung;
            OnPropertyChanged(nameof(RundenplanungWaehlbar));
            OnPropertyChanged(nameof(Rundenhinweis));
            Doppelrunde = o.Doppelrunde;
            AutomatischeMitte = o.AutomatischeMitte;
            (DateOnly auto1, DateOnly auto2) = hauptfenster.AutomatischeRundenmitten() ?? (default, default);
            DateOnly? m1 = o.AutomatischeMitte ? auto1 : o.Mitte1 ?? auto1;
            DateOnly? m2 = o.AutomatischeMitte ? auto2 : o.Mitte2 ?? auto2;
            Mitte1 = m1?.ToDateTime(TimeOnly.MinValue);
            Mitte2 = m2?.ToDateTime(TimeOnly.MinValue);
            PlanGewichte = Enum.GetValues<PlanKostenart>().Select(a => Eintrag(new PlanGewichtungsziel(a), o)).ToList();
            KostenartGewichte = Enum.GetValues<MannschaftsKostenart>().Select(a => Eintrag(new KostenartGewichtungsziel(a), o)).ToList();
            MannschaftsGewichte = staffel.Mannschaften.Select(m => Eintrag(new MannschaftsGewichtungsziel(m.Id, m.Name), o)).ToList();
        }
        finally
        {
            laden = false;
        }
    }

    private GewichtungsEintrag Eintrag(Gewichtungsziel ziel, Berechnungsoptionen o) =>
        new(ziel, ziel.Lesen(o), (z, wert) => Aendern(opt => z.Setzen(opt, wert)));

    private void Aendern(Func<Berechnungsoptionen, Berechnungsoptionen> aenderung)
    {
        if (laden || hauptfenster.Optionen is not Berechnungsoptionen bisher)
        {
            return;
        }

        if (hauptfenster.OptionenAnwenden(aenderung(bisher)))
        {
            // Automatisch ermittelte Daten hängen z. B. von der Rundenplanung ab.
            Laden();
        }
    }

    private async Task VerbandWechselnAsync(Verband neu)
    {
        await hauptfenster.VerbandWaehlenAsync(neu).ConfigureAwait(true);
        Laden();
    }

    private async Task StandardAsync()
    {
        if (hauptfenster.Optionen is null
            || !await hauptfenster.Oberflaeche.FragenAsync("Standard wiederherstellen", "Alle Einstellungen und Gewichtungen dieser Staffel auf den Standard zurücksetzen?"))
        {
            return;
        }

        if (hauptfenster.OptionenAnwenden(Berechnungsoptionen.Standard) && hauptfenster.ParalleleWaehlen(null))
        {
            Laden();
        }
    }
}
