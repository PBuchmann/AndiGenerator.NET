// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;

namespace AndiGenerator.Engine.Referenz;

/// <summary>Original <c>TMannschaftsKosten</c>.</summary>
internal sealed class RefMannschaftsKosten
{
    public Kostenwert[] Werte { get; } = new Kostenwert[Berechnungsoptionen.AnzahlKostenarten];

    public List<string> Meldungen { get; } = [];

    /// <summary>Holt oder setzt die Fundstellen der Verstöße (nur, wenn gesetzt: für die Saisonmatrix).</summary>
    public List<Fundstelle>? Fundstellen { get; set; }

    /// <summary>Holt oder setzt die Mannschaft, deren Fundstellen gesammelt werden.</summary>
    public string Mannschaft { get; set; } = string.Empty;

    /// <summary>Merkt eine Fundstelle (nur, wenn <see cref="Fundstellen"/> gesetzt ist).</summary>
    /// <param name="art">Die Kostenart.</param>
    /// <param name="von">Erster Tag (Delphi-Datum).</param>
    /// <param name="bis">Letzter Tag (Delphi-Datum).</param>
    /// <param name="text">Was nicht stimmt, in Alltagsworten.</param>
    public void Fund(MannschaftsKostenart art, double von, double bis, string text) =>
        Fundstellen?.Add(new Fundstelle(art, Mannschaft, DelphiDatum.ZuDateTime(von), DelphiDatum.ZuDateTime(bis), text));

    /// <summary>Original <c>ClearValues</c>.</summary>
    public void Leeren(MannschaftsKostenart art)
    {
        Werte[(int)art].Anzahl = 0;
        Werte[(int)art].AllCount = -1;
        Werte[(int)art].GesamtKosten = 0;
    }

    /// <summary>Original <c>getGesamtKosten</c>.</summary>
    public double Gesamt()
    {
        double summe = 0.0;
        foreach (Kostenwert wert in Werte)
        {
            summe += wert.GesamtKosten;
        }

        return summe;
    }
}
