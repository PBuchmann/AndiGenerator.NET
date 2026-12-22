// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Turniere;
using AndiGenerator.Import;

namespace AndiGenerator.Application;

/// <summary>Reicht den Löser CP-SAT (Baustein Import) an den Rechenkern weiter (nicht im Original, Versuch vom 22.12.2026).</summary>
/// <param name="faeden">So viele Fäden rechnen gemeinsam an einem Modell.</param>
public sealed class Cpsatbruecke(int faeden) : ISchrankenloeser
{
    /// <summary>Holt einen Wert, der angibt, ob CP-SAT auf diesem Rechner geladen werden kann.</summary>
    public static bool Verfuegbar => CpSatLoeser.Verfuegbar;

    /// <inheritdoc/>
    public int Faeden => faeden;

    /// <summary>Der Löser für Pflicht und Wünsche: CP-SAT mit drei Vierteln der Kerne (2 bis 16 Fäden), wo es ihn nicht gibt, HiGHS.</summary>
    /// <param name="kerne">So viele Kerne hat die Suche.</param>
    /// <returns>Der Löser.</returns>
    public static ISchrankenloeser FuerKerne(int kerne) => Verfuegbar ? new Cpsatbruecke(Math.Clamp(kerne * 3 / 4, 2, 16)) : new Highsbruecke();

    /// <inheritdoc/>
    public Schrankenloesung Loesen(Ganzzahlmodell modell, TimeSpan zeitgrenze, double[]? start = null, Func<bool>? aufhoeren = null, Laufzeitregel? regel = null, Action<double[]>? zwischenloesung = null)
    {
        ArgumentNullException.ThrowIfNull(modell);
        Fortschrittsgrenze? grenze = regel is null ? null : new Fortschrittsgrenze(regel.Mindestens.TotalSeconds, regel.Stillstand.TotalSeconds);
        (double[]? werte, double wert, double schranke, bool optimal, bool unloesbar) = CpSatLoeser.Loesen(Highsbruecke.Problem(modell), faeden, regel?.Hoechstens ?? zeitgrenze, start, aufhoeren, grenze, zwischenloesung);
        return new Schrankenloesung(werte, wert, schranke, optimal, unloesbar);
    }
}
