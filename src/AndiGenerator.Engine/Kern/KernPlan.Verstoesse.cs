// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Kern;

/// <summary>Verstöße einer Mannschaft je Kriterium, einzeln gerechnet (für die <see cref="Abkuehlkette"/>, die nur Betroffene neu zählt).</summary>
internal sealed partial class KernPlan
{
    /// <summary>
    /// Die Verstöße einer Mannschaft bei einem Kriterium, gezählt wie in <see cref="StufenBewerten"/>; die Spiele der Mannschaft müssen
    /// sortiert sein.
    /// </summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <param name="k">Das Kriterium (je Mannschaft gezählt, nicht die vereinsinternen Spiele am Anfang und nicht die Spieltage).</param>
    /// <returns>Die Anzahl.</returns>
    public int Verstoesse(int t, Kostenkriterium k)
    {
        switch (k)
        {
            case Kostenkriterium.WechselFenster:
                return WechselFenster(t);
            case Kostenkriterium.WechselSerie:
                return WechselSerie(t);
            case Kostenkriterium.Spielverteilung:
                return Pausen(t);
            case Kostenkriterium.AbstandHeimAuswaerts:
                return HinRueckAusserhalb(t);
            case Kostenkriterium.Heimkoppel:
                KostenBerechnen(t, MannschaftsKostenart.Heimkoppel);
                return KoppelHart[t];
            case Kostenkriterium.HeimkoppelWennMoeglich:
                KostenBerechnen(t, MannschaftsKostenart.Heimkoppel);
                return KoppelWeich[t];
            case Kostenkriterium.Sperrtermine when D.VieleSperrtermine[t]:
            case Kostenkriterium.SperrtermineViele when !D.VieleSperrtermine[t]:
                return 0;
            case Kostenkriterium.SperrtermineViele:
                return EinfacheVerstoesse(t, MannschaftsKostenart.Sperrtermine);
            default:
                return EinfacheVerstoesse(t, (MannschaftsKostenart)(int)k);
        }
    }

    /// <summary>
    /// Spiele einer Mannschaft zur Zweitzeit einer Koppel, denen das andere Spiel der Koppel fehlt (sie sind so nicht erlaubt).
    /// </summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <returns>Die Anzahl.</returns>
    public int OhneKoppel(int t)
    {
        int anzahl = 0;
        for (int i = 0; i < SpieleAnzahl[t]; i++)
        {
            int s = Spiele[t][i];
            if (Datum[s] != 0.0 && (Terminoptionen.Hat(Opt[s], Wunschterminoptionen.KoppelZweitzeit) || Terminoptionen.Hat(Opt[s], Wunschterminoptionen.AuswaertsKoppelZweitzeit))
                && !SpielIstGueltig(s))
            {
                anzahl++;
            }
        }

        return anzahl;
    }

    private int EinfacheVerstoesse(int t, MannschaftsKostenart art)
    {
        KostenBerechnen(t, art);
        return Math.Max(0, KostenAnzahl[(t * KernDefinition.AnzahlArten) + (int)art]);
    }
}
