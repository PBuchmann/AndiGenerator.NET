// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>
/// Grenzen statt Verschieben in schweren Klassen (Peter, 15.12.2026): 3-Tage-Abstand und 2 Spiele pro Woche
/// (<see cref="Variantensuche.Hochstufbar"/>) sollen so gut wie möglich werden, aber nicht um jeden Preis. Beim Rechnen setzt der
/// Versuch Schritt für Schritt eine Grenze (je <see cref="Grenzeinstellungen.Schrittanteil"/> weniger, mindestens 1). Er beginnt
/// erst, wenn sich Pflicht und Wünsche <see cref="Grenzeinstellungen.Ruhe"/> lang nicht verändert haben (Highs11: zu früh gemessen,
/// galten 28 statt 22 Wünsche als Bezug). Ein Schritt bleibt, wenn die Pflicht nicht schlechter wird und die Wünsche höchstens um
/// die <see cref="Wunschtoleranz"/> steigen (gemessen am Plan vor dem ersten Schritt); sonst gilt wieder die letzte gute Grenze,
/// die Suche rechnet vom Plan des letzten guten Stands aus weiter, und der Versuch endet. Ohne Oberfläche, damit ihn auch
/// <c>andigen ablauf</c> rechnen kann; der normale Modus führt ihn jede Sekunde einen Schritt weiter.
/// </summary>
/// <param name="einstellungen">Schrittweite, Toleranz und Zeiten.</param>
public sealed class Grenzversuch(Grenzeinstellungen einstellungen)
{
    private (int A, int B)? bezug;
    private (int A, int B)? stand;
    private TimeSpan standSeit;
    private IReadOnlyList<Spiel>? gutPlan;
    private Dictionary<Kostenkriterium, int>? versuch;
    private Dictionary<Kostenkriterium, int> gut = [];
    private TimeSpan schrittSeit;

    /// <summary>Gets die Einstellungen.</summary>
    public Grenzeinstellungen Einstellungen => einstellungen;

    /// <summary>Gets einen Wert, der angibt, ob der Versuch zu Ende ist.</summary>
    public bool Fertig { get; private set; }

    /// <summary>Gets die Grenzen, die der Versuch gerade setzt (der laufende Schritt oder der letzte gute).</summary>
    public IReadOnlyDictionary<Kostenkriterium, int> Grenzen => versuch ?? gut;

    /// <summary>Gets die Grenzen des letzten guten Schritts (leer, solange keiner gelang).</summary>
    public IReadOnlyDictionary<Kostenkriterium, int> Erreicht => gut;

    /// <summary>Gets die Zahl der Schritte, die gelangen.</summary>
    public int Gelungen { get; private set; }

    /// <summary>Wie viel mehr Wunschverstöße ein „kleiner Nachteil“ ist (Peter, 15.12.2026: 10 %, mindestens 2).</summary>
    /// <param name="wuensche">Die Wunschverstöße vorher.</param>
    /// <param name="e">Die Einstellungen, oder <c>null</c> (Standard).</param>
    /// <returns>Die erlaubte Zunahme.</returns>
    public static int Wunschtoleranz(int wuensche, Grenzeinstellungen? e = null)
    {
        e ??= Grenzeinstellungen.Standard;
        return Math.Max(e.ToleranzMindestens, (int)Math.Ceiling(wuensche * e.Toleranz));
    }

    /// <summary>Der nächste Grenzwert: um den Schrittanteil weniger (abgerundet), mindestens 1 weniger; 0 bleibt 0.</summary>
    /// <param name="jetzt">Die Verstöße jetzt.</param>
    /// <param name="e">Die Einstellungen, oder <c>null</c> (Standard).</param>
    /// <returns>Die Grenze des nächsten Schritts.</returns>
    public static int NaechsteGrenze(int jetzt, Grenzeinstellungen? e = null)
    {
        e ??= Grenzeinstellungen.Standard;
        return jetzt <= 0 ? 0 : jetzt - Math.Max(1, (int)(jetzt * e.Schrittanteil));
    }

    /// <summary>Beschreibt Grenzen, z. B. „„DreiTageAbstand“ höchstens 9“ (mit Namen der Oberfläche, wenn angegeben).</summary>
    /// <param name="grenzen">Die Grenzen.</param>
    /// <param name="name">Der Name eines Kriteriums, oder <c>null</c> (Enumname).</param>
    /// <returns>Der Text.</returns>
    public static string Beschreiben(IReadOnlyDictionary<Kostenkriterium, int> grenzen, Func<Kostenkriterium, string>? name = null)
    {
        ArgumentNullException.ThrowIfNull(grenzen);
        name ??= Planqualitaet.Name;
        return string.Join(" und ", grenzen.Select(e => $"„{name(e.Key)}“ höchstens {e.Value}"));
    }

    /// <summary>Beendet den Versuch (Eingriff von Hand).</summary>
    public void Beenden() => Fertig = true;

    /// <summary>Führt den Versuch einen Schritt weiter (jede Sekunde, sobald HiGHS fertig ist).</summary>
    /// <param name="zeit">Die Rechenzeit bisher.</param>
    /// <param name="rest">Die verbleibende Rechenzeit.</param>
    /// <param name="pflicht">Die Pflichtverstöße des besten Plans (mit harten Fehlern).</param>
    /// <param name="wuensche">Seine Wunschverstöße.</param>
    /// <param name="anzahl">Seine Verstöße je Kriterium.</param>
    /// <param name="plan">Der beste Plan.</param>
    /// <param name="kandidaten">Die Kriterien, die der Versuch begrenzen darf.</param>
    /// <returns>Was zu tun ist, oder <c>null</c>, wenn sich nichts ändert.</returns>
    public Grenzschritt? Weiter(TimeSpan zeit, TimeSpan rest, int pflicht, int wuensche, IReadOnlyDictionary<Kostenkriterium, int> anzahl, IReadOnlyList<Spiel> plan, IReadOnlyCollection<Kostenkriterium> kandidaten)
    {
        ArgumentNullException.ThrowIfNull(anzahl);
        ArgumentNullException.ThrowIfNull(kandidaten);
        if (Fertig)
        {
            return null;
        }

        if (versuch is not { } laufend)
        {
            return Beginnen(zeit, rest, pflicht, wuensche, anzahl, plan, kandidaten);
        }

        TimeSpan seit = zeit - schrittSeit;
        (int aBezug, int bBezug) = bezug!.Value;
        bool erreicht = laufend.All(e => anzahl.GetValueOrDefault(e.Key) <= e.Value);
        if (erreicht && pflicht <= aBezug && wuensche <= bBezug + Wunschtoleranz(bBezug, einstellungen) && seit >= einstellungen.Mindestens)
        {
            gut = laufend;
            gutPlan = plan;
            versuch = null;
            Gelungen++;
            return new Grenzschritt(gut, null, $"Geschafft: {Beschreiben(laufend)}, Wünsche {bBezug} → {wuensche}.");
        }

        if (seit < einstellungen.Dauer)
        {
            return null;
        }

        versuch = null;
        Fertig = true;
        string text = gut.Count > 0
            ? $"{Beschreiben(laufend)} ging nicht ohne zu großen Nachteil – es bleibt bei {Beschreiben(gut)}."
            : $"{Beschreiben(laufend)} ging nicht ohne zu großen Nachteil – das Programm lässt es, wie es ist.";
        return new Grenzschritt(gut, gutPlan, text);
    }

    private Grenzschritt? Beginnen(TimeSpan zeit, TimeSpan rest, int pflicht, int wuensche, IReadOnlyDictionary<Kostenkriterium, int> anzahl, IReadOnlyList<Spiel> plan, IReadOnlyCollection<Kostenkriterium> kandidaten)
    {
        // Erst anfangen, wenn sich Pflicht und Wünsche eine Weile nicht verändert haben (und nicht vor dem Beginn).
        if (bezug is null)
        {
            if (zeit < einstellungen.Beginn)
            {
                return null;
            }

            if (stand != (pflicht, wuensche) && einstellungen.Ruhe > TimeSpan.Zero)
            {
                stand = (pflicht, wuensche);
                standSeit = zeit;
                return null;
            }

            if (zeit - standSeit < einstellungen.Ruhe)
            {
                return null;
            }
        }

        var neu = kandidaten.Where(k => anzahl.GetValueOrDefault(k) > 0).ToDictionary(k => k, k => NaechsteGrenze(anzahl.GetValueOrDefault(k), einstellungen));
        if (neu.Count == 0 || rest < einstellungen.Dauer)
        {
            Fertig = true;
            return null;
        }

        if (bezug is null)
        {
            bezug = (pflicht, wuensche);
            gutPlan = plan;
        }

        versuch = neu;
        schrittSeit = zeit;
        return new Grenzschritt(neu, null, $"Das Programm versucht {Beschreiben(neu)} – Pflicht soll nicht schlechter werden, Wünsche höchstens um {Wunschtoleranz(bezug.Value.B, einstellungen)} mehr.");
    }
}
