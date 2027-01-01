// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Turniere;
using AndiGenerator.Import;

namespace AndiGenerator.Application;

/// <summary>Reicht den Löser CP-SAT (Baustein Import) an den Rechenkern weiter (nicht im Original, Versuch vom 22.12.2026).</summary>
/// <param name="faeden">So viele Fäden rechnen gemeinsam an einem Modell.</param>
/// <param name="beweisen">Ob er auf einem Faden die untere Schranke anhebt (<see cref="Beweiser"/>).</param>
/// <param name="nachrangig">Ob er dabei hinter der Suche zurücksteht (<see cref="Grenzrechner"/>).</param>
public sealed class Cpsatbruecke(int faeden, bool beweisen = false, bool nachrangig = false) : ISchrankenloeser
{
    /// <summary>Holt einen Wert, der angibt, ob CP-SAT auf diesem Rechner geladen werden kann.</summary>
    public static bool Verfuegbar => CpSatLoeser.Verfuegbar;

    /// <inheritdoc/>
    public int Faeden => faeden;

    /// <inheritdoc/>
    public ISchrankenloeser Nebenher => new Cpsatbruecke(Math.Clamp(faeden, 2, 8));

    /// <inheritdoc/>
    public ISchrankenloeser Beweiser => new Cpsatbruecke(1, beweisen: true);

    /// <inheritdoc/>
    public ISchrankenloeser Grenzrechner => new Cpsatbruecke(1, beweisen: true, nachrangig: true);

    /// <summary>
    /// Der Löser für Pflicht und Wünsche: CP-SAT mit drei Vierteln der Kerne (höchstens 16 Fäden), wo es ihn nicht gibt, HiGHS. Hat die
    /// Suche den ganzen Rechner, sind es mindestens 8 Fäden: Erst damit nutzt CP-SAT alle seine Verfahren nebeneinander.
    /// </summary>
    /// <param name="kerne">So viele Kerne hat die Suche.</param>
    /// <param name="sparsam">
    /// Ob es auch dann nur so viele Fäden sind, wie Kerne da sind, mindestens 2: Neben dem Beweis bremsen sich mehr nur gegenseitig (31.12.2026,
    /// auf einer CPU gemessen).
    /// </param>
    /// <returns>Der Löser.</returns>
    public static ISchrankenloeser FuerKerne(int kerne, bool sparsam = false)
    {
        int mindestens = !sparsam && kerne >= Environment.ProcessorCount ? 8 : 2;
        return Verfuegbar ? new Cpsatbruecke(Math.Clamp(kerne * 3 / 4, mindestens, 16)) : new Highsbruecke();
    }

    /// <inheritdoc/>
    public Schrankenloesung Loesen(Ganzzahlmodell modell, TimeSpan zeitgrenze, double[]? start = null, Func<bool>? aufhoeren = null, Laufzeitregel? regel = null, Action<double[]>? zwischenloesung = null, Action<double>? grenze = null, double? mindestens = null)
    {
        ArgumentNullException.ThrowIfNull(modell);
        Fortschrittsgrenze? ende = regel is null ? null : new Fortschrittsgrenze(regel.Mindestens.TotalSeconds, regel.Stillstand.TotalSeconds);
        (double[]? werte, double wert, double schranke, bool optimal, bool unloesbar) = CpSatLoeser.Loesen(Highsbruecke.Problem(modell), faeden, regel?.Hoechstens ?? zeitgrenze, start, aufhoeren, ende, zwischenloesung, beweisen, nachrangig, grenze, mindestens);
        return new Schrankenloesung(werte, wert, schranke, optimal, unloesbar);
    }
}
