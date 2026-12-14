// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Application;

/// <summary>
/// Der Stern zum Abwägen im Hintergrund (Peter, 25.11.2026): je Soll- und Kann-Kriterium vier Rechnungen von HiGHS
/// (<see cref="Ligaschranke.Stern"/>), so viele gleichzeitig, wie Kerne frei sind (einer bleibt für die Oberfläche). Fertige
/// Rechnungen lassen sich schon abholen, während die übrigen noch laufen.
/// </summary>
public sealed class Sternsuche : IDisposable
{
    /// <summary>Zeitgrenze je Rechnung: Die Teilneuplanung nutzt eine Minute, die Grenze für Soll-Kriterien höchstens so lange.</summary>
    public static readonly Laufzeitregel Regel = new(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(15));

    private readonly ConcurrentQueue<Sternrechnung> neue = new();
    private readonly Task arbeit;
    private volatile bool aufhoeren;
    private volatile int gesamt = -1;
    private int erledigt;

    private Sternsuche(Staffel staffel, Berechnungsoptionen optionen, Stufeneinteilung einteilung, IReadOnlyList<Spiel> plan, IReadOnlyList<IReadOnlyList<Spiel>> weitere, int gleichzeitig, Laufzeitregel regel, IReadOnlyCollection<Sternstufe>? stufen)
    {
        Gleichzeitig = gleichzeitig;
        arbeit = Task.Run(() =>
        {
            IReadOnlyList<Sternachse>? achsen = Ligaschranke.Stern(
                staffel,
                optionen,
                new Highsbruecke(),
                einteilung,
                plan,
                regel,
                gleichzeitig,
                () => aufhoeren,
                r =>
                {
                    neue.Enqueue(r);
                    Interlocked.Increment(ref erledigt);
                },
                weitere,
                achsenBekannt: a => gesamt = a.Count * (stufen?.Count ?? Enum.GetValues<Sternstufe>().Length),
                stufen: stufen);
            if (achsen is null)
            {
                gesamt = 0;
            }
        });
    }

    /// <summary>Holt so viele Rechnungen, wie gleichzeitig laufen.</summary>
    public int Gleichzeitig { get; }

    /// <summary>Holt die Zahl aller Rechnungen, oder −1, solange die Achsen noch nicht feststehen.</summary>
    public int Gesamt => gesamt;

    /// <summary>Holt die Zahl der fertigen Rechnungen.</summary>
    public int Erledigt => Volatile.Read(ref erledigt);

    /// <summary>Holt einen Wert, der angibt, ob alle Rechnungen fertig sind (oder abgebrochen).</summary>
    public bool Fertig => arbeit.IsCompleted;

    /// <summary>
    /// Beginnt den Stern für einen Plan, oder <c>null</c>, wenn HiGHS auf diesem Rechner fehlt.
    /// </summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="einteilung">Die Einteilung der Kriterien.</param>
    /// <param name="plan">Der Plan.</param>
    /// <param name="weitere">Weitere Startpunkte (z. B. die Pläne von HiGHS für „Muss + Kriterium“).</param>
    /// <param name="regel">Zeitgrenze je Rechnung, oder <c>null</c> = <see cref="Regel"/>.</param>
    /// <param name="stufen">Nur diese Stufen, oder <c>null</c> = alle.</param>
    /// <returns>Die laufende Suche, oder <c>null</c>.</returns>
    public static Sternsuche? Starten(Staffel staffel, Berechnungsoptionen optionen, Stufeneinteilung einteilung, IReadOnlyList<Spiel> plan, IReadOnlyList<IReadOnlyList<Spiel>> weitere, Laufzeitregel? regel = null, IReadOnlyCollection<Sternstufe>? stufen = null)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(einteilung);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(weitere);
        return Highsbruecke.Verfuegbar
            ? new Sternsuche(staffel, optionen, einteilung, plan, weitere, Math.Max(1, Environment.ProcessorCount - 1), regel ?? Regel, stufen)
            : null;
    }

    /// <summary>Holt die Rechnungen, die seit dem letzten Abholen fertig geworden sind.</summary>
    /// <returns>Die neuen Rechnungen.</returns>
    public IReadOnlyList<Sternrechnung> Abholen()
    {
        var liste = new List<Sternrechnung>();
        while (neue.TryDequeue(out Sternrechnung? r))
        {
            liste.Add(r);
        }

        return liste;
    }

    /// <summary>Bricht die Rechnungen ab (auch mitten in einem Lauf von HiGHS).</summary>
    public void Beenden() => aufhoeren = true;

    /// <inheritdoc/>
    public void Dispose() => Beenden();
}
