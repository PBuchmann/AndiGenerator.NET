// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Wechselregel im normalen Modus (Peter, 14.12.2026): Einfache Klassen wechseln streng 1:1, Klassen mit vielen Koppelterminen
/// im Fenster von fünf Wochen. Das Programm wählt nach der Klasse; in der Leiste des Heim-/Auswärtswechsels lässt sich das
/// überstimmen. Die Wahl wird mit der Einteilung der Staffel gespeichert, und die Planung beginnt mit ihr neu.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    /// <summary>Holt einen Wert, der angibt, ob der Heim-/Auswärtswechsel gewählt ist (dann steht in der Leiste die Wechselregel).</summary>
    public bool IstWechselGewaehlt => gewaehlteArt is Kostenkriterium.WechselFenster or Kostenkriterium.WechselSerie;

    /// <summary>Holt oder setzt die gewählte Wechselregel als Index (0 automatisch, 1 streng, 2 im Fenster) für die Auswahlliste.</summary>
    public int WechselregelIndex
    {
        get => (int)basisEinteilung.Wechsel;
        set
        {
            if (value is >= 0 and <= 2 && value != (int)basisEinteilung.Wechsel)
            {
                _ = WechselregelSetzenAsync((Wechselregel)value);
            }
        }
    }

    /// <summary>Holt, welche Regel gilt und warum, z. B. „Es gilt die strenge Regel – keine Mannschaft hat Koppeltermine.“.</summary>
    public string WechselregelText
    {
        get
        {
            if (hauptfenster.Sitzung is not Plansitzung s)
            {
                return string.Empty;
            }

            (Wechselregel klasse, string grund) = Wechselregeln.NachKlasse(s.Staffel);
            Wechselregel regel = basisEinteilung.Wechsel == Wechselregel.Automatisch ? klasse : basisEinteilung.Wechsel;
            string wie = regel == Wechselregel.Streng
                ? "streng 1:1 – jedes zweite Heim- oder Auswärtsspiel in Folge zählt, ab drei in Folge auch als lange Serie"
                : "im Fenster – in fünf Kalenderwochen höchstens ein Termin mehr von einer Art, drei Spiele derselben Art in Folge zählen auch als lange Serie; für Klassen mit vielen Koppelterminen";
            string vorschlag = klasse == Wechselregel.Streng ? "streng" : "im Fenster";
            string warum = basisEinteilung.Wechsel == Wechselregel.Automatisch
                ? $"vom Programm gewählt, weil {grund}"
                : $"von Ihnen gewählt; das Programm hätte „{vorschlag}“ genommen, weil {grund}";
            return $"Es gilt die Regel {wie} ({warum}).";
        }
    }

    /// <summary>
    /// Wählt die Wechselregel: speichert sie mit der Einteilung und plant neu, wenn gerade gerechnet wird (die Verstöße zählen dann
    /// anders); in der Bewertung wird neu bewertet.
    /// </summary>
    /// <param name="regel">Die Regel.</param>
    /// <returns>Erledigt, wenn alles umgestellt ist.</returns>
    internal async Task WechselregelSetzenAsync(Wechselregel regel)
    {
        if (hauptfenster.Sitzung is not Plansitzung s || regel == basisEinteilung.Wechsel)
        {
            return;
        }

        await hauptfenster.WechselregelSetzenAsync(regel).ConfigureAwait(true);
        basisEinteilung = (basisEinteilung with { Wechsel = regel }).Vervollstaendigt();
        eigeneEinteilung = basisEinteilung;
        OnPropertyChanged(nameof(WechselregelIndex));
        OnPropertyChanged(nameof(WechselregelText));
        if (angemeldet)
        {
            await UnterbrechenAsync().ConfigureAwait(true);
            await PlanungStartenAsync().ConfigureAwait(true);
        }
        else if (Seite == Normalseite.Ergebnis && saisonPlan is { } bewertet)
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
