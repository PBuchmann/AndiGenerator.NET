// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Kern;

/// <summary>Bewertung nach Kriterien und Stufen für den Automodus (MIGRATIONSPLAN Abschnitt 11).</summary>
internal sealed partial class KernPlan
{
    /// <summary>
    /// Bewertet den aktuellen Stand je Kriterium (Anzahl der Verstöße und Kosten) und fasst nach Stufen zusammen; danach
    /// stehen in <see cref="StufenAnzahl"/> die Verstöße je Mannschaft (wie <see cref="KostenAnzahl"/>, dazu die Pausen der
    /// Spielverteilung; bei Heimkoppel nur „unbedingt“, „wenn möglich“ steht in <see cref="KoppelWeich"/>).
    /// </summary>
    /// <param name="stufen">Stufe je Kriterium (Index = <see cref="Kostenkriterium"/>).</param>
    /// <param name="anzahl">Wird gefüllt: Verstöße je Kriterium.</param>
    /// <param name="kosten">Wird gefüllt: Kosten je Kriterium.</param>
    /// <returns>Harte Fehler, Verstöße A, B und C, Kosten der Stufe C.</returns>
    public Stufenwert StufenBewerten(Stufe[] stufen, double[] anzahl, double[] kosten)
    {
        Sortieren();
        Kosten();
        double hart = FehlterminKosten() + SpielfreieTageKosten() + NichtErlaubteKosten();
        int harte = (int)Math.Round(hart / (10.0 * RefPlan.MaxKostenOhneHartenFehler));
        Array.Clear(anzahl);
        Array.Clear(kosten);
        Berechnungsoptionen optionen = D.Optionen;
        Zusatzverstoesse zusatz = ZusatzZaehlen(meldungen: false);
        Array.Copy(KostenAnzahl, StufenAnzahl, KostenAnzahl.Length);
        for (int t = 0; t < D.N; t++)
        {
            StufenAnzahl[(t * KernDefinition.AnzahlArten) + (int)MannschaftsKostenart.Spielverteilung] = zusatz.Spielverteilung[t];

            // Heimkoppel zählt nur „unbedingt“; „wenn möglich“ ist ein eigenes Kriterium (Peter, 12.11.2026).
            StufenAnzahl[(t * KernDefinition.AnzahlArten) + (int)MannschaftsKostenart.Heimkoppel] = KoppelHart[t];
        }

        foreach (MannschaftsKostenart art in Enum.GetValues<MannschaftsKostenart>())
        {
            if (optionen.Fuer(art) == Gewichtung.NichtBeruecksichtigen)
            {
                continue;
            }

            for (int t = 0; t < D.N; t++)
            {
                int k = (t * KernDefinition.AnzahlArten) + (int)art;
                anzahl[(int)art] += Math.Max(0, StufenAnzahl[k]);
                kosten[(int)art] += KostenWert[k];
            }
        }

        if (optionen.VereinsinterneSpieleAmAnfang != Gewichtung.NichtBeruecksichtigen)
        {
            double vereinsintern = VereinsinterneSpieleAmAnfangKosten();
            kosten[(int)Kostenkriterium.VereinsinterneSpieleAmAnfang] = vereinsintern;
            anzahl[(int)Kostenkriterium.VereinsinterneSpieleAmAnfang] = vereinsintern > 0 ? TeamsNichtAmAnfang() : 0;
        }

        if (optionen.Spieltag != Gewichtung.NichtBeruecksichtigen || optionen.SpieltagUeberlappung != Gewichtung.NichtBeruecksichtigen)
        {
            RefPlan.Spieltagskosten s = SpieltagsKosten();
            kosten[(int)Kostenkriterium.Spieltaglaenge] = s.Breite;
            kosten[(int)Kostenkriterium.Spieltagueberlappung] = s.Ueberlappung;
            kosten[(int)Kostenkriterium.LetzterSpieltagLaenge] = s.LetzteBreite;
            kosten[(int)Kostenkriterium.LetzterSpieltagUeberlappung] = s.LetzteUeberlappung;
            anzahl[(int)Kostenkriterium.Spieltaglaenge] = s.Breite > 0 ? zusatz.SpieltageLaenge : 0;
            anzahl[(int)Kostenkriterium.Spieltagueberlappung] = s.Ueberlappung > 0 ? zusatz.SpieltageUeberlappung : 0;
            anzahl[(int)Kostenkriterium.LetzterSpieltagLaenge] = s.LetzteBreite > 0 ? zusatz.LetzterLaenge : 0;
            anzahl[(int)Kostenkriterium.LetzterSpieltagUeberlappung] = s.LetzteUeberlappung > 0 ? zusatz.LetzterUeberlappung : 0;
        }

        if (optionen.Fuer(MannschaftsKostenart.Heimkoppel) != Gewichtung.NichtBeruecksichtigen)
        {
            anzahl[(int)Kostenkriterium.HeimkoppelWennMoeglich] = KoppelWeich.Sum();
        }

        // Der Wechsel H/A zählt steigend (Zuschlag nur zur Anzahl, die Kosten bleiben wie im Original).
        int wechsel = (int)Kostenkriterium.WechselHeimAuswaerts;
        anzahl[wechsel] += anzahl[wechsel] > 0 ? zusatz.Wechselzuschlag?.Sum() ?? 0 : 0;

        double[] jeStufe = new double[3];
        double kostenC = 0;
        for (int k = 0; k < stufen.Length; k++)
        {
            jeStufe[(int)stufen[k]] += anzahl[k];
            if (stufen[k] == Stufe.C)
            {
                kostenC += kosten[k];
            }
        }

        return new Stufenwert(harte, (int)jeStufe[0], (int)jeStufe[1], 0, (int)jeStufe[2], kostenC);
    }
}
