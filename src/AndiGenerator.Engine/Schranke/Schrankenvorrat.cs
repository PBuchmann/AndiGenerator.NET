// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using AndiGenerator.Domain.Stammdaten;

namespace AndiGenerator.Engine.Schranke;

/// <summary>
/// Versuch (Peter, 07.11.2026): Gedächtnis der unteren Schranke für eine Staffel, solange das Programm läuft. Je Rechnung der Kette
/// merkt es sich die beste Grenze und den besten Plan – nicht nach Spalten des Modells, sondern nach dem Sinn: welche Kriterien
/// festgehalten sind (als Menge, mit Obergrenze) und welche minimiert werden. So gilt eine Rechnung auch für eine andere Einteilung:
/// Rückt ein B-Kriterium nach A, ist die neue Stufe A schon aus dem Szenario „A + Kriterium“ bekannt, und B beginnt sofort. Sind A
/// und B bewiesen, merkt es sich auch den ganzen Bericht: Ein Neustart mit derselben Einteilung ist sofort fertig.
/// Das Gedächtnis gilt nur für ein Modell (Daten und Optionen der Staffel): Ändern sie sich, beginnt es leer.
/// </summary>
public sealed class Schrankenvorrat
{
    private readonly ConcurrentDictionary<string, Vorratseintrag> eintraege = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<string, Schrankenbericht> berichte = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<Schrankenbericht, Schrankenbericht> nachgebessert = new(ReferenceEqualityComparer.Instance);

    private readonly Lock sperre = new();

    private string? modell;

    private int treffer;

    /// <summary>Holt die Zahl der gemerkten Rechnungen.</summary>
    public int Anzahl => eintraege.Count;

    /// <summary>Holt, wie viele Rechnungen aus dem Gedächtnis kamen (statt neu gerechnet zu werden), seit es leer begann.</summary>
    public int Treffer => Volatile.Read(ref treffer);

    /// <summary>Leert das Gedächtnis (neue Staffel geöffnet).</summary>
    public void Leeren()
    {
        lock (sperre)
        {
            eintraege.Clear();
            berichte.Clear();
            nachgebessert.Clear();
            modell = null;
            Volatile.Write(ref treffer, 0);
        }
    }

    /// <summary>Holt die nachgebesserte Fassung eines Berichts aus dem Gedächtnis (die Varianten sind dann schon nachgebessert).</summary>
    /// <param name="bericht">Der Bericht, wie ihn die Schranke geliefert hat.</param>
    /// <returns>Die nachgebesserte Fassung, oder <c>null</c>.</returns>
    public Schrankenbericht? Nachgebessert(Schrankenbericht bericht) => nachgebessert.TryGetValue(bericht, out Schrankenbericht? b) ? b : null;

    /// <summary>Merkt sich die nachgebesserte Fassung eines Berichts aus dem Gedächtnis.</summary>
    /// <param name="bericht">Der Bericht, wie ihn die Schranke geliefert hat.</param>
    /// <param name="fassung">Die nachgebesserte Fassung.</param>
    public void NachgebessertMerken(Schrankenbericht bericht, Schrankenbericht fassung)
    {
        ArgumentNullException.ThrowIfNull(bericht);
        ArgumentNullException.ThrowIfNull(fassung);
        if (berichte.Values.Any(b => ReferenceEquals(b, bericht)))
        {
            nachgebessert[bericht] = fassung;
        }
    }

    /// <summary>Stellt das Gedächtnis auf ein Modell ein: Ist es ein anderes als bisher, beginnt es leer.</summary>
    /// <param name="fingerabdruck">Der Fingerabdruck des Grundmodells (Daten und Optionen).</param>
    internal void Modell(string fingerabdruck)
    {
        lock (sperre)
        {
            if (modell != fingerabdruck)
            {
                eintraege.Clear();
                berichte.Clear();
                nachgebessert.Clear();
                modell = fingerabdruck;
                Volatile.Write(ref treffer, 0);
            }
        }
    }

    /// <summary>Holt den Eintrag einer Rechnung.</summary>
    /// <param name="schluessel">Festgehaltene Stufen und Ziel, nach dem Sinn.</param>
    /// <returns>Der Eintrag, oder <c>null</c>.</returns>
    internal Vorratseintrag? Holen(string schluessel) => eintraege.TryGetValue(schluessel, out Vorratseintrag? e) ? e : null;

    /// <summary>Zählt eine Rechnung, die aus dem Gedächtnis kam.</summary>
    internal void Getroffen() => Interlocked.Increment(ref treffer);

    /// <summary>Merkt sich eine Rechnung: die größere Grenze und den besseren Plan.</summary>
    /// <param name="schluessel">Festgehaltene Stufen und Ziel, nach dem Sinn.</param>
    /// <param name="schranke">Die Grenze.</param>
    /// <param name="gefunden">Der Wert des besten Plans, oder <c>null</c>.</param>
    /// <param name="plan">Der beste Plan, oder <c>null</c>.</param>
    internal void Merken(string schluessel, int schranke, int? gefunden, IReadOnlyList<Spiel>? plan)
    {
        Vorratseintrag neu = gefunden is not null && plan is { Count: > 0 } ? new(schranke, gefunden, plan) : new(schranke, null, null);
        eintraege.AddOrUpdate(schluessel, neu, (_, alt) =>
        {
            bool besser = neu.Gefunden is int g && (alt.Gefunden is not int a || g < a);
            return new Vorratseintrag(Math.Max(alt.Schranke, schranke), besser ? neu.Gefunden : alt.Gefunden, besser ? neu.Plan : alt.Plan);
        });
    }

    /// <summary>Holt einen ganzen Bericht (A und B bewiesen) für eine Einteilung.</summary>
    /// <param name="schluessel">Die Einteilung und die Art der Rechnung.</param>
    /// <returns>Der Bericht, oder <c>null</c>.</returns>
    internal Schrankenbericht? Bericht(string schluessel) => berichte.TryGetValue(schluessel, out Schrankenbericht? b) ? b : null;

    /// <summary>Merkt sich einen ganzen Bericht für eine Einteilung.</summary>
    /// <param name="schluessel">Die Einteilung und die Art der Rechnung.</param>
    /// <param name="bericht">Der Bericht.</param>
    internal void BerichtMerken(string schluessel, Schrankenbericht bericht) => berichte[schluessel] = bericht;
}
