// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Kern;

/// <summary>
/// Ein Plan, der sich sehr schnell ändern und bewerten lässt (31.12.2026): je Mannschaft ihre Spiele nach der Zeit sortiert, und alle
/// Verstöße einer Mannschaft in einem Durchgang gezählt. Er zählt genau wie <see cref="KernPlan.Verstoesse"/>; Tests vergleichen beide.
/// </summary>
internal sealed class Schnellplan
{
    /// <summary>So viele Kriterien gibt es höchstens.</summary>
    public const int Kriterien = 32;

    private readonly Schnelldaten d;
    private readonly KernDefinition k;
    private readonly Eintrag[][] reihen;
    private readonly int[] laenge;
    private readonly Eintrag[][] gesichert;
    private readonly int[] gesicherteLaenge;
    private readonly bool[] geaendert;
    private readonly byte[] belegt;
    private readonly ulong[] pruefzahl;
    private readonly ulong[] gesichertePruefzahl;
    private readonly bool mitWechselMeinl;
    private readonly bool fenster;
    private readonly bool serieMeinl;
    private (int Spiel, int Termin, bool Gesetzt)[] schritt = new (int Spiel, int Termin, bool Gesetzt)[64];
    private int schritte;

    /// <summary>Initialisiert einen Plan nur mit den vorgegebenen Spielen.</summary>
    /// <param name="daten">Die Tabellen der Staffel.</param>
    public Schnellplan(Schnelldaten daten)
    {
        d = daten;
        k = daten.D;
        reihen = [.. Enumerable.Range(0, d.N).Select(_ => new Eintrag[d.MaxSpiele])];
        gesichert = [.. Enumerable.Range(0, d.N).Select(_ => new Eintrag[d.MaxSpiele])];
        laenge = new int[d.N];
        gesicherteLaenge = new int[d.N];
        geaendert = new bool[d.N];
        belegt = new byte[d.N * d.Tage];
        pruefzahl = new ulong[d.N];
        gesichertePruefzahl = new ulong[d.N];
        Termin = new int[d.Spiele];
        SpielAuf = new int[d.Datum.Length];
        Array.Fill(Termin, -1);
        Array.Fill(SpielAuf, -1);
        Betroffen = new int[d.N];
        mitWechselMeinl = k.Meinl == Meinlwerte.Mindestabstand;
        fenster = !mitWechselMeinl && k.Wechselregel != Wechselregel.Streng;
        serieMeinl = k.SerieWieMeinl;
        for (int s = 0; s < d.Spiele; s++)
        {
            if (d.Fest[s] >= 0)
            {
                Setzen(s, d.Fest[s]);
            }
        }

        Uebernehmen();
    }

    /// <summary>Holt je Spiel seinen Termin, −1 = keiner.</summary>
    public int[] Termin { get; }

    /// <summary>Holt je Termin sein Spiel, −1 = frei.</summary>
    public int[] SpielAuf { get; }

    /// <summary>Holt die Mannschaften, deren Spiele sich seit <see cref="Uebernehmen"/> geändert haben (die ersten <see cref="BetroffenAnzahl"/>).</summary>
    public int[] Betroffen { get; }

    /// <summary>Holt, wie viele Mannschaften sich geändert haben.</summary>
    public int BetroffenAnzahl { get; private set; }

    /// <summary>Holt die Spiele einer Mannschaft in ihrer Reihenfolge.</summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <returns>Die Spiele.</returns>
    public ReadOnlySpan<Eintrag> Spiele(int t) => reihen[t].AsSpan(0, laenge[t]);

    /// <summary>Gibt einem Spiel ohne Termin einen Termin.</summary>
    /// <param name="s">Das Spiel.</param>
    /// <param name="w">Der Termin.</param>
    public void Setzen(int s, int w)
    {
        int heim = d.Heim[s];
        int gast = d.Gast[s];
        Sichern(heim);
        Sichern(gast);
        Termin[s] = w;
        SpielAuf[w] = s;
        int schluessel = (d.Ordnung[w] * d.Schluesselbreite) + k.PaarungsRang[(heim * d.N) + gast];
        Einfuegen(heim, new Eintrag(schluessel, w, s, gast, true));
        Einfuegen(gast, new Eintrag(schluessel, w, s, heim, false));
        Merken(s, w, gesetzt: true);
        int tag = d.Tag[w] - d.ErsterTag;
        belegt[(heim * d.Tage) + tag]++;
        belegt[(gast * d.Tage) + tag]++;
    }

    /// <summary>Nimmt einem Spiel seinen Termin.</summary>
    /// <param name="s">Das Spiel.</param>
    public void Entfernen(int s)
    {
        int heim = d.Heim[s];
        int gast = d.Gast[s];
        Sichern(heim);
        Sichern(gast);
        int w = Termin[s];
        Termin[s] = -1;
        SpielAuf[w] = -1;
        Streichen(heim, s);
        Streichen(gast, s);
        Merken(s, w, gesetzt: false);
        int tag = d.Tag[w] - d.ErsterTag;
        belegt[(heim * d.Tage) + tag]--;
        belegt[(gast * d.Tage) + tag]--;
    }

    /// <summary>Die Änderungen gelten; ab jetzt wird neu gesammelt.</summary>
    public void Uebernehmen()
    {
        for (int i = 0; i < BetroffenAnzahl; i++)
        {
            geaendert[Betroffen[i]] = false;
        }

        BetroffenAnzahl = 0;
        schritte = 0;
    }

    /// <summary>Nimmt alle Änderungen seit <see cref="Uebernehmen"/> zurück.</summary>
    public void Zuruecknehmen()
    {
        for (int i = schritte - 1; i >= 0; i--)
        {
            (int s, int w, bool gesetzt) = schritt[i];
            int stand = gesetzt ? -1 : w;
            Termin[s] = stand;
            SpielAuf[w] = gesetzt ? -1 : s;
            int tag = d.Tag[w] - d.ErsterTag;
            byte um = gesetzt ? (byte)255 : (byte)1;
            belegt[(d.Heim[s] * d.Tage) + tag] += um;
            belegt[(d.Gast[s] * d.Tage) + tag] += um;
        }

        for (int i = 0; i < BetroffenAnzahl; i++)
        {
            int t = Betroffen[i];
            (reihen[t], gesichert[t]) = (gesichert[t], reihen[t]);
            laenge[t] = gesicherteLaenge[t];
            pruefzahl[t] = gesichertePruefzahl[t];
            geaendert[t] = false;
        }

        BetroffenAnzahl = 0;
        schritte = 0;
    }

    /// <summary>Ob ein Spiel ohne Termin auf einen freien Termin darf; gezählt wie in <see cref="KernPlan.TerminIstGueltig"/>.</summary>
    /// <param name="s">Das Spiel.</param>
    /// <param name="w">Der Termin.</param>
    /// <returns><c>true</c>, wenn er erlaubt ist.</returns>
    public bool Passt(int s, int w)
    {
        int merkmale = d.Merkmale[w];
        if ((merkmale & Schnelldaten.Spielfrei) != 0 || SpielAuf[w] >= 0)
        {
            return false;
        }

        int heim = d.Heim[s];
        int gast = d.Gast[s];
        int tag = d.Tag[w] - d.ErsterTag;
        if (belegt[(heim * d.Tage) + tag] != 0 ? !NebenHeimspiel(heim, w) : (merkmale & Schnelldaten.Zweitzeit) != 0)
        {
            return false;
        }

        if (belegt[(gast * d.Tage) + tag] != 0 ? !NebenAuswaertsspiel(gast, heim, w) : (merkmale & Schnelldaten.AuswaertsZweitzeit) != 0)
        {
            return false;
        }

        if (k.MindestpauseHeimAuswaerts > 0 && !(PauseEingehalten(heim, w, true) && PauseEingehalten(gast, w, false)))
        {
            return false;
        }

        int runde = d.Runde[w];
        foreach (int q in k.Paarung[(heim * d.N) + gast])
        {
            if (q != s && Termin[q] >= 0 && runde / 2 == d.Runde[Termin[q]] / 2)
            {
                return false;
            }
        }

        foreach (int q in k.Paarung[(gast * d.N) + heim])
        {
            if (Termin[q] >= 0 && runde == d.Runde[Termin[q]])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Ob eine Mannschaft an einem Tag schon spielt.</summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <param name="w">Ein Termin an diesem Tag.</param>
    /// <returns><c>true</c>, wenn sie spielt.</returns>
    public bool SpieltAm(int t, int w) => belegt[(t * d.Tage) + d.Tag[w] - d.ErsterTag] != 0;

    /// <summary>Zählt alle Verstöße einer Mannschaft in einem Durchgang.</summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <param name="z">Wird gefüllt: je Kriterium die Anzahl (<see cref="KernPlan.Verstoesse"/>).</param>
    /// <returns>Ihre Spiele zur Zweitzeit einer Koppel, denen das andere fehlt.</returns>
    public int Zaehlen(int t, Span<int> z)
    {
        ReadOnlySpan<Eintrag> e = reihen[t].AsSpan(0, laenge[t]);
        z.Clear();
        int n = e.Length;
        Span<bool> koppel = stackalloc bool[n + 2];
        int ohnePartner = d.KannKoppeln[t] ? Koppeln(t, e, koppel[1..], z) : 0;

        // koppel[i + 1]: Spiel i ist mit dem nächsten gekoppelt, koppel[i]: mit dem vorigen.
        Span<int> heimspiele = stackalloc int[d.Runden];
        int gesperrt = 0;
        int ausweich = 0;
        int pausen = 0;
        int eng = 0;
        int jeWoche = 0;
        int wechsel = 0;
        int serie = 0;
        int folge = 0;
        int recht = 0;
        int weit = 0;
        int tagVorher = 0;
        int rundeVorher = -1;
        int wocheVorher = 0;
        bool heimVorher = false;
        int teamTage = (t * d.Tage) - d.ErsterTag;
        int teamRecht = t * d.N;
        for (int i = 0; i < n; i++)
        {
            ref readonly Eintrag x = ref e[i];
            int w = x.Termin;
            int tag = d.Tag[w];
            int runde = d.Runde[w];
            int woche = d.Spielwoche[w];
            bool heim = x.Heim;
            gesperrt += d.Gesperrt[teamTage + tag] ? 1 : 0;
            if (heim)
            {
                ausweich += (d.Merkmale[w] & Schnelldaten.Ausweich) != 0 ? 1 : 0;
                if (runde >= 0)
                {
                    heimspiele[runde]++;
                }
            }
            else if (k.KeinWochenspielGegen[teamRecht + x.Gegner] && (d.Merkmale[w] & Schnelldaten.Wochenende) == 0)
            {
                weit++;
            }

            if (runde >= 0 && d.HeimrechtFehler[((((teamRecht + x.Gegner) * d.Runden) + runde) * 2) + (heim ? 1 : 0)])
            {
                recht++;
            }

            if (i > 0)
            {
                int abstand = tag - tagVorher;
                if (runde == rundeVorher && runde >= 0 && abstand > k.Pausengrenze[runde])
                {
                    pausen += abstand - k.Pausengrenze[runde];
                }

                if (!koppel[i])
                {
                    eng += (abstand < k.Mindestabstand || k.WochenendeDazwischen) && Abstandsregel.ZuEng(tagVorher, tag, k.Mindestabstand, k.WochenendeDazwischen) ? 1 : 0;
                    jeWoche += woche == wocheVorher ? 1 : 0;
                }

                if (heim != heimVorher)
                {
                    folge = 0;
                }
                else if (!koppel[i])
                {
                    serie += folge;
                    folge++;
                    wechsel++;
                }
            }

            tagVorher = tag;
            rundeVorher = runde;
            wocheVorher = woche;
            heimVorher = heim;
        }

        int ungleich = recht;
        for (int r = 0; r < d.Runden; r++)
        {
            ungleich += (int)Math.Abs(heimspiele[r] - d.Heimziel[(t * d.Runden) + r]);
        }

        if (serieMeinl || mitWechselMeinl)
        {
            (int wechselMeinl, serie) = WechselWieMeinl(e, koppel);
            wechsel = mitWechselMeinl ? wechselMeinl : wechsel;
        }

        if (fenster)
        {
            wechsel = WechselImFenster(e, koppel);
        }

        z[(int)Kostenkriterium.WechselFenster] = wechsel;
        z[(int)Kostenkriterium.WechselSerie] = serie;
        z[(int)Kostenkriterium.Spielverteilung] = pausen;
        z[(int)Kostenkriterium.DreiTageAbstand] = d.Gewichte.EngeNachTagen ? EngePaare(e, koppel) : eng;
        z[(int)Kostenkriterium.ZweiSpieleProWoche] = jeWoche;
        z[(int)Kostenkriterium.UngleichHeimAuswaerts] = ungleich;
        z[(int)Kostenkriterium.Ausweichtermine] = ausweich;
        z[(int)Kostenkriterium.SechzigKilometerRegel] = k.HatSechzigKilometer ? weit : 0;
        z[(int)(k.VieleSperrtermine[t] ? Kostenkriterium.SperrtermineViele : Kostenkriterium.Sperrtermine)] = gesperrt;
        z[(int)Kostenkriterium.AbstandHeimAuswaerts] = HinRueck(t, e);
        z[(int)Kostenkriterium.Pflichtspieltage] = k.Pflichtzeiten.Length == 0 ? 0 : Pflichtspiele(t, e);
        z[(int)Kostenkriterium.Setzliste] = k.HatSetzliste ? Setzliste(t, e) : 0;
        if (k.Nachbarspiele[t].Count > 0 || d.MitVerein[t] || k.GleicheHeimtageTeams[t].Length > 0)
        {
            Verein(t, e, z);
        }

        if (d.MitVerein[t] || k.ZusammenTage[t].Length + k.WechselTage[t].Length > 0)
        {
            z[(int)Kostenkriterium.GleicheHeimtermine] += Vereinswunsch(t);
        }

        return ohnePartner;
    }

    /// <summary>Die Spiele vor den vereinsinternen am Anfang der Runden (<see cref="KernPlan.TeamsNichtAmAnfang"/>, eine Mannschaft).</summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <returns>Die Anzahl.</returns>
    public int NichtAmAnfang(int t)
    {
        int kameraden = k.Vereinsteams[t].Length;
        int anzahl = 0;
        for (int r = 0; kameraden > 0 && r < d.Runden; r++)
        {
            int gefunden = 0;
            foreach (ref readonly Eintrag x in Spiele(t))
            {
                if (d.Runde[x.Termin] != r)
                {
                    continue;
                }

                if (gefunden == kameraden)
                {
                    break;
                }

                if (k.GleicherVerein[(t * d.N) + x.Gegner])
                {
                    gefunden++;
                }
                else
                {
                    anzahl++;
                }
            }
        }

        return anzahl;
    }

    /// <summary>Die letzte Kalenderwoche, in der eine Mannschaft in einer Runde spielt.</summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <param name="runde">Die Runde.</param>
    /// <returns>Die Woche, sonst −1.</returns>
    public int LetzteWoche(int t, int runde)
    {
        Eintrag[] reihe = reihen[t];
        for (int i = laenge[t] - 1; i >= 0; i--)
        {
            if (d.Runde[reihe[i].Termin] == runde)
            {
                return d.Woche[reihe[i].Termin];
            }
        }

        return -1;
    }

    /// <summary>Eine Prüfzahl der Spiele einer Mannschaft: Gleiche Spiele auf gleichen Terminen haben dieselbe.</summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <returns>Die Prüfzahl.</returns>
    public ulong Pruefzahl(int t) => pruefzahl[t];

    private void Merken(int s, int w, bool gesetzt)
    {
        if (schritte == schritt.Length)
        {
            Array.Resize(ref schritt, 2 * schritt.Length);
        }

        schritt[schritte++] = (s, w, gesetzt);
        ulong x = ((ulong)(uint)s << 32) + (uint)w + 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        x ^= x >> 31;
        pruefzahl[d.Heim[s]] ^= x;
        pruefzahl[d.Gast[s]] ^= x;
    }

    private void Sichern(int t)
    {
        if (geaendert[t])
        {
            return;
        }

        geaendert[t] = true;
        Betroffen[BetroffenAnzahl++] = t;
        Array.Copy(reihen[t], gesichert[t], laenge[t]);
        gesicherteLaenge[t] = laenge[t];
        gesichertePruefzahl[t] = pruefzahl[t];
    }

    private void Einfuegen(int t, in Eintrag neu)
    {
        Eintrag[] reihe = reihen[t];
        int i = laenge[t]++;
        while (i > 0 && reihe[i - 1].Schluessel > neu.Schluessel)
        {
            reihe[i] = reihe[i - 1];
            i--;
        }

        reihe[i] = neu;
    }

    private void Streichen(int t, int s)
    {
        Eintrag[] reihe = reihen[t];
        int i = 0;
        while (reihe[i].Spiel != s)
        {
            i++;
        }

        int n = --laenge[t];
        for (; i < n; i++)
        {
            reihe[i] = reihe[i + 1];
        }
    }

    private bool NebenHeimspiel(int t, int w)
    {
        int tag = d.Tag[w];
        foreach (ref readonly Eintrag x in Spiele(t))
        {
            if (d.Tag[x.Termin] == tag && (!x.Heim || (d.Merkmale[x.Termin] & d.Merkmale[w] & Schnelldaten.Koppel) == 0
                || !k.HatKoppeltermine || Math.Abs(d.Datum[x.Termin] - d.Datum[w]) < DelphiDatum.MinGameDistance))
            {
                return false;
            }
        }

        return true;
    }

    private bool NebenAuswaertsspiel(int t, int heim, int w)
    {
        int tag = d.Tag[w];
        foreach (ref readonly Eintrag x in Spiele(t))
        {
            if (d.Tag[x.Termin] == tag && (x.Heim || (d.Koppelart[(((t * d.N) + heim) * d.N) + x.Gegner] & 1) == 0
                || !k.HatAuswaertsKoppeltermine || Math.Abs(d.Datum[x.Termin] - d.Datum[w]) < DelphiDatum.MinGameDistance))
            {
                return false;
            }
        }

        return true;
    }

    private bool PauseEingehalten(int t, int w, bool heim)
    {
        foreach (ref readonly Eintrag x in Spiele(t))
        {
            if (Math.Abs(d.Tag[x.Termin] - d.Tag[w]) == 1 && x.Heim != heim && Math.Abs(d.Datum[x.Termin] - d.Datum[w]) < k.MindestpauseHeimAuswaerts)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Trägt ein, welche Spiele gekoppelt sind, und zählt die Koppelwünsche.</summary>
    private int Koppeln(int t, ReadOnlySpan<Eintrag> e, Span<bool> mitNaechstem, Span<int> z)
    {
        int n = e.Length;
        for (int i = n - 2; i >= 0; i--)
        {
            mitNaechstem[i] = !mitNaechstem[i + 1] && Gekoppelt(t, e[i], e[i + 1]);
        }

        int hart = 0;
        int weich = 0;
        int ohne = 0;
        int[] ziel = d.Koppelziel[t];
        Span<int> offen = stackalloc int[d.N];
        ziel.AsSpan().CopyTo(offen);
        for (int i = 0; i < n; i++)
        {
            ref readonly Eintrag x = ref e[i];
            int m = d.Merkmale[x.Termin];
            if (x.Heim)
            {
                if ((m & Schnelldaten.Gewuenscht) != 0)
                {
                    bool erfuellt = k.Korrekturen.HeimkoppelNurAmSelbenTag && (m & Schnelldaten.AmTag) != 0
                        ? i + 1 < n && d.Tag[e[i + 1].Termin] == d.Tag[x.Termin] && Gekoppelt(t, x, e[i + 1])
                        : mitNaechstem[i];
                    if (erfuellt && (m & Schnelldaten.Hart) != 0)
                    {
                        hart++;
                    }
                    else if (erfuellt)
                    {
                        weich++;
                    }
                }

                ohne += (m & Schnelldaten.Zweitzeit) != 0 && !HatPartner(t, e, i) ? 1 : 0;
            }
            else
            {
                if (mitNaechstem[i])
                {
                    offen[x.Gegner]--;
                    offen[e[i + 1].Gegner]--;
                }

                ohne += (m & Schnelldaten.AuswaertsZweitzeit) != 0 && !HatPartner(t, e, i) ? 1 : 0;
            }
        }

        int summe = 0;
        foreach (int o in offen)
        {
            summe += Math.Max(0, o);
        }

        z[(int)Kostenkriterium.Auswaertskoppel] = summe / 2;
        z[(int)Kostenkriterium.Heimkoppel] = Math.Max(0, d.SollHart[t] - hart);
        z[(int)Kostenkriterium.HeimkoppelWennMoeglich] = Math.Max(0, d.SollWeich[t] - weich);
        return ohne;
    }

    private bool HatPartner(int t, ReadOnlySpan<Eintrag> e, int i) =>
        (i > 0 && Zusammen(t, e[i - 1], e[i])) || (i + 1 < e.Length && Zusammen(t, e[i], e[i + 1]));

    private bool Zusammen(int t, in Eintrag a, in Eintrag b) => d.Tag[a.Termin] == d.Tag[b.Termin] && Gekoppelt(t, a, b);

    /// <summary>Wie <see cref="KernPlan.IstGekoppelt"/>.</summary>
    private bool Gekoppelt(int t, in Eintrag a, in Eintrag b)
    {
        int abstand = d.Tag[b.Termin] - d.Tag[a.Termin];
        if (abstand > 1 || a.Heim != b.Heim)
        {
            return false;
        }

        if (a.Heim)
        {
            return (d.Merkmale[a.Termin] & d.Merkmale[b.Termin] & Schnelldaten.Koppel) != 0;
        }

        int art = d.Koppelart[(((t * d.N) + a.Gegner) * d.N) + b.Gegner];
        return abstand == 1 ? (art & 2) != 0 : (art & 1) != 0 && d.Datum[b.Termin] - d.Datum[a.Termin] >= DelphiDatum.MinGameDistance;
    }

    private bool AuswaertsUeberZweiTage(ReadOnlySpan<Eintrag> e, Span<bool> koppel, int a, int b, int t) =>
        !e[a].Heim && !e[b].Heim && d.Tag[e[a].Termin] != d.Tag[e[b].Termin] && (b == a + 1 ? koppel[b] || Gekoppelt(t, e[a], e[b]) : Gekoppelt(t, e[a], e[b]));

    /// <summary>Wie <c>KernPlan.WechselWieMeinl</c>.</summary>
    private (int Wiederholungen, int Serie) WechselWieMeinl(ReadOnlySpan<Eintrag> e, Span<bool> koppel)
    {
        int folge = 0;
        int summe = 0;
        int serie = 0;
        for (int i = 0; i < e.Length; i++)
        {
            bool gleich = i > 0 && e[i - 1].Heim == e[i].Heim;
            if (gleich && d.Tag[e[i - 1].Termin] != d.Tag[e[i].Termin] && !AuswaertsUeberZweiTage(e, koppel, i - 1, i, Selbst(e[i])))
            {
                summe++;
                serie += folge >= 2 ? 1 : 0;
            }

            folge = gleich ? folge + 1 : 1;
        }

        return (summe, serie);
    }

    private int Selbst(in Eintrag x) => x.Heim ? d.Heim[x.Spiel] : d.Gast[x.Spiel];

    /// <summary>Wie <c>KernPlan.EngePaare</c>.</summary>
    private int EngePaare(ReadOnlySpan<Eintrag> e, Span<bool> koppel)
    {
        int summe = 0;
        for (int i = 0; i + 1 < e.Length; i++)
        {
            int tag = d.Tag[e[i].Termin];
            int naechster = -1;
            for (int j = i + 1; j < e.Length; j++)
            {
                int tagJ = d.Tag[e[j].Termin];
                if (tagJ - tag >= k.Mindestabstand)
                {
                    break;
                }

                if (tagJ == tag)
                {
                    continue;
                }

                if (naechster >= 0 && tagJ != naechster)
                {
                    break;
                }

                naechster = tagJ;
                int t = Selbst(e[i]);
                if (j == i + 1 && tag % 7 == 0 && tagJ == tag + 1 && !e[i].Heim && !e[j].Heim && !Gekoppelt(t, e[i], e[j]))
                {
                    summe += Meinlwertung.AuswaertsAmWochenende;
                }

                summe += AuswaertsUeberZweiTage(e, koppel, i, j, t) ? 0 : Meinlwertung.DichterAbstand(tagJ - tag, k.Mindestabstand, false);
            }
        }

        return summe;
    }

    /// <summary>Wie <see cref="KernPlan.WechselImFenster"/>.</summary>
    private int WechselImFenster(ReadOnlySpan<Eintrag> e, Span<bool> koppel)
    {
        Span<int> wochen = stackalloc int[e.Length + 1];
        Span<int> heim = stackalloc int[e.Length + 1];
        Span<int> auswaerts = stackalloc int[e.Length + 1];
        int n = 0;
        for (int i = 0; i < e.Length; i++)
        {
            if (koppel[i])
            {
                continue;
            }

            int woche = d.Woche[e[i].Termin];
            if (n == 0 || wochen[n - 1] != woche)
            {
                wochen[n] = woche;
                heim[n] = 0;
                auswaerts[n] = 0;
                n++;
            }

            heim[n - 1] += e[i].Heim ? 1 : 0;
            auswaerts[n - 1] += e[i].Heim ? 0 : 1;
        }

        int verstoesse = 0;
        for (int w = 0; w < n; w++)
        {
            int summe = 0;
            int heimUeber = 0;
            int auswaertsUeber = 0;
            for (int v = w; v >= 0 && wochen[w] - wochen[v] < KernPlan.FensterWochen; v--)
            {
                summe += heim[v] - auswaerts[v];
                heimUeber = Math.Max(heimUeber, summe - KernPlan.FensterUeberhang);
                auswaertsUeber = Math.Max(auswaertsUeber, -summe - KernPlan.FensterUeberhang);
            }

            verstoesse += (heim[w] > 0 ? heimUeber : 0) + (auswaerts[w] > 0 ? auswaertsUeber : 0);
        }

        return verstoesse;
    }

    /// <summary>Wie <see cref="KernPlan.HinRueckAusserhalb"/>.</summary>
    private int HinRueck(int t, ReadOnlySpan<Eintrag> e)
    {
        int anzahl = 0;
        if (k.WieMeinl && d.Runden > 2)
        {
            for (int i = 0; i < e.Length; i++)
            {
                for (int j = i + 1; j < e.Length; j++)
                {
                    anzahl += e[i].Gegner == e[j].Gegner && e[i].Heim != e[j].Heim && d.Tag[e[j].Termin] - d.Tag[e[i].Termin] < k.TageHinRueck ? 1 : 0;
                }
            }

            return anzahl;
        }

        Span<int> letztes = stackalloc int[d.N];
        letztes.Fill(-1);
        int spiele = d.SpieleJe[t];
        int breite = KernPlan.SollspanneHinRueck * d.Runden;
        for (int i = 0; i < e.Length; i++)
        {
            int g = e[i].Gegner;
            int j = letztes[g];
            if (j >= 0)
            {
                if (k.WieMeinl)
                {
                    anzahl += d.Tag[e[i].Termin] - d.Tag[e[j].Termin] < k.TageHinRueck ? 1 : 0;
                }
                else
                {
                    anzahl += Math.Abs(((i - j) * d.Runden) - spiele) > breite ? 1 : 0;
                }
            }

            letztes[g] = i;
        }

        return anzahl;
    }

    private int Pflichtspiele(int t, ReadOnlySpan<Eintrag> e)
    {
        int fehlen = 0;
        foreach (RefPflichtzeit zeit in k.Pflichtzeiten)
        {
            int anzahl = ImZeitraum(e, zeit.Von, zeit.Bis);
            if (anzahl < zeit.AnzahlSpiele && !(k.SpielfreiAmPflichtspieltag && zeit.AnzahlSpiele == 1 && Spielfreie(zeit) == t))
            {
                fehlen += zeit.AnzahlSpiele - anzahl;
            }
        }

        return fehlen;
    }

    private int ImZeitraum(ReadOnlySpan<Eintrag> e, double von, double bis)
    {
        int anzahl = 0;
        foreach (ref readonly Eintrag x in e)
        {
            int tag = d.Tag[x.Termin];
            anzahl += tag >= von && tag <= bis ? 1 : 0;
        }

        return anzahl;
    }

    /// <summary>Wie <c>KernPlan.SpielfreieMannschaft</c>.</summary>
    private int Spielfreie(RefPflichtzeit zeit)
    {
        for (int u = 0; u < d.N; u++)
        {
            if (ImZeitraum(Spiele(u), zeit.Von, zeit.Bis) == 0 && ImZeitraum(Spiele(u), zeit.Von - 7, zeit.Von - 1) > 0)
            {
                return u;
            }
        }

        return -1;
    }

    private int Setzliste(int t, ReadOnlySpan<Eintrag> e)
    {
        int eigener = k.SetzlistenRang[t];
        int ziel = d.N - 1;
        int runde = -1;
        int anzahl = 0;
        foreach (ref readonly Eintrag x in e)
        {
            int r = d.Runde[x.Termin];
            if (runde != r)
            {
                ziel = d.N - 1;
                runde = r;
            }
            else
            {
                ziel--;
            }

            int gegner = k.SetzlistenRang[x.Gegner];
            int abstand = gegner < 0 || eigener < 0 ? 0 : Math.Abs(eigener - gegner);
            anzahl += abstand > ziel && ziel > 0 ? 1 : 0;
        }

        return anzahl;
    }

    /// <summary>Halle, parallele Spiele und gleiche Heimtage; was nur an anderen Staffeln liegt, steht in Tabellen.</summary>
    private void Verein(int t, ReadOnlySpan<Eintrag> e, Span<int> z)
    {
        int halle = 0;
        int parallel = 0;
        int gleiche = 0;
        int[] fremde = d.FremdeParallel[t];
        bool kameraden = d.MitVerein[t];
        foreach (ref readonly Eintrag x in e)
        {
            int w = x.Termin;
            if (x.Heim)
            {
                gleiche += d.FehlendeGleiche[w];
                if (d.Parallele[w] > 0)
                {
                    int belegung = d.FremdeInHalle[w] + (kameraden ? KameradenInHalle(t, w) : 0);
                    halle += belegung >= d.Parallele[w] ? belegung - d.Parallele[w] + 1 : 0;
                }
            }

            if (kameraden)
            {
                ParalleleSpiele(t, w, k.Nummer[t], Suchrichtung.Beide, ref parallel);
            }
            else if (fremde.Length > 0)
            {
                parallel += fremde[w];
            }
        }

        z[(int)Kostenkriterium.Hallenbelegung] = halle;
        z[(int)Kostenkriterium.ParalleleSpiele] = parallel;
        z[(int)Kostenkriterium.GleicheHeimtermine] = gleiche;
    }

    private int KameradenInHalle(int t, int w)
    {
        double fensterHalle = DelphiDatum.EncodeTime(1, 29);
        int anzahl = 0;
        foreach (int v in k.Vereinsteams[t])
        {
            foreach (ref readonly Eintrag x in Spiele(v))
            {
                int q = x.Termin;
                bool nachNamen = k.Korrekturen.HallenNachNamen && d.Halle[q] != 0 && d.Halle[w] != 0;
                bool gleich = nachNamen ? d.Halle[q] == d.Halle[w] : d.Lokal[q] == d.Lokal[w];
                anzahl += gleich && x.Heim && x.Gegner != t && Math.Abs(d.Datum[q] - d.Datum[w]) <= fensterHalle ? 1 : 0;
            }
        }

        return anzahl;
    }

    /// <summary>Wie <c>KernPlan.ParalleleSpiele</c>.</summary>
    private void ParalleleSpiele(int t, int w, int nummer, Suchrichtung richtung, ref int anzahl)
    {
        double zeitfenster = DelphiDatum.EncodeTime(3, 59);
        double datum = d.Datum[w];
        if (k.Nachbarspiele[t].TryGetValue(d.Tag[w], out Nachbarspiel[]? nachbarn))
        {
            foreach (Nachbarspiel spiel in nachbarn)
            {
                int diff = nummer - spiel.Nummer;
                bool pruefen = richtung == Suchrichtung.Beide
                    ? spiel.KeineParallelenSpiele
                    : spiel.GleichesGeschlecht && ((diff == -1 && richtung == Suchrichtung.Tiefer) || (diff == 1 && richtung == Suchrichtung.Hoeher));
                if (pruefen && Math.Abs(spiel.Datum - datum) <= zeitfenster)
                {
                    anzahl++;
                    Weiter(t, w, spiel.Nummer, richtung, ref anzahl);
                }
            }
        }

        foreach (int v in k.Vereinsteams[t])
        {
            int diff = nummer - k.Nummer[v];
            bool passend = (diff == -1 && richtung is Suchrichtung.Beide or Suchrichtung.Tiefer)
                || (diff == 1 && richtung is Suchrichtung.Beide or Suchrichtung.Hoeher);
            if (!passend)
            {
                continue;
            }

            foreach (ref readonly Eintrag x in Spiele(v))
            {
                if (x.Gegner != t && Math.Abs(d.Datum[x.Termin] - datum) <= zeitfenster)
                {
                    anzahl++;
                    Weiter(t, w, k.Nummer[v], richtung, ref anzahl);
                }
            }
        }
    }

    private void Weiter(int t, int w, int nummer, Suchrichtung richtung, ref int anzahl)
    {
        if (richtung is Suchrichtung.Beide or Suchrichtung.Tiefer)
        {
            ParalleleSpiele(t, w, nummer, Suchrichtung.Tiefer, ref anzahl);
        }

        if (richtung is Suchrichtung.Beide or Suchrichtung.Hoeher)
        {
            ParalleleSpiele(t, w, nummer, Suchrichtung.Hoeher, ref anzahl);
        }
    }

    /// <summary>Wie <c>KernPlan.VereinswunschVerstoesse</c>.</summary>
    private int Vereinswunsch(int t)
    {
        int anzahl = 0;
        foreach (int tag in k.ZusammenTage[t])
        {
            anzahl += HeimspielAm(t, tag) ? 0 : 1;
        }

        foreach (int tag in k.WechselTage[t])
        {
            anzahl += HeimspielAm(t, tag) ? 1 : 0;
        }

        foreach (int p in k.ZusammenTeams[t])
        {
            int letzter = -1;
            foreach (ref readonly Eintrag x in Spiele(p))
            {
                int tag = d.Tag[x.Termin];
                if (x.Heim && tag != letzter)
                {
                    letzter = tag;
                    anzahl += HeimspielAm(t, tag) ? 0 : 1;
                }
            }
        }

        foreach (int p in k.WechselTeams[t])
        {
            int letzter = -1;
            foreach (ref readonly Eintrag x in Spiele(p))
            {
                int tag = d.Tag[x.Termin];
                if (x.Gegner != t && tag != letzter)
                {
                    letzter = tag;
                    anzahl += SpielOhne(t, p, tag) ? 1 : 0;
                }
            }
        }

        return anzahl;
    }

    private bool HeimspielAm(int t, int tag)
    {
        foreach (ref readonly Eintrag x in Spiele(t))
        {
            if (x.Heim && d.Tag[x.Termin] == tag)
            {
                return true;
            }
        }

        return false;
    }

    private bool SpielOhne(int t, int ohne, int tag)
    {
        foreach (ref readonly Eintrag x in Spiele(t))
        {
            if (x.Gegner != ohne && d.Tag[x.Termin] == tag)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Ein Spiel aus der Sicht einer Mannschaft.</summary>
    /// <param name="Schluessel">Seine Stelle in der zeitlichen Reihenfolge, bei gleicher Uhrzeit nach den Namen.</param>
    /// <param name="Termin">Der Termin.</param>
    /// <param name="Spiel">Das Spiel.</param>
    /// <param name="Gegner">Der Gegner.</param>
    /// <param name="Heim">Ob sie daheim spielt.</param>
    internal readonly record struct Eintrag(int Schluessel, int Termin, int Spiel, int Gegner, bool Heim);
}
