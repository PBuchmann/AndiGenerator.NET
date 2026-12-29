// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Rendering;

namespace AndiGenerator.Presentation;

/// <summary>
/// Zeichnet die Saisonmatrix (Peter, 28.11.2026): links die Mannschaften, oben die Monate, je Woche eine Zelle mit den Spielen
/// (zurückhaltend grau, „H“ oder „A“ mit Kurznamen des Gegners) und den Verstößen daran. Die Farbe gehört allein den Verstößen
/// (Peter, 28.11.2026): rot Pflicht, orange Wunsch der Vereine, dunkelgrau Feinschliff; die Form sagt die Art – Rahmen (am
/// Spiel), Strich (kein Wechsel), Punkt (zwei Spiele kurz nacheinander), gestrichelter Rahmen (zwei in einer Woche),
/// schraffierte Wochen (lange Pause). Wo der vorige Plan mehr Verstöße hatte, ein grüner Ring. Misst ohne Zeichenfläche.
/// </summary>
/// <param name="m">Die Matrix.</param>
/// <param name="f">Die Zeichenfläche oder <c>null</c> zum Messen.</param>
/// <param name="farbe">Die Farbe eines Kriteriums; <c>null</c>: nach seinem Gewicht (<see cref="FarbeVon"/>).</param>
public sealed class Saisonmatrixzeichner(Saisonmatrix m, IZeichenflaeche? f, Func<Kostenkriterium, Farbe>? farbe = null)
{
    /// <summary>Breite der Namensspalte.</summary>
    public const double Namen = 170;

    private const double Kopf = 22;
    private const double Zeilenhoehe = 38;
    private const double Luecke = 3;
    private const double MinZelle = 24;
    private const double MaxZelle = 60;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");
    private static readonly Farbe Heim = new(0xE4, 0xE2, 0xDC);
    private static readonly Farbe Gast = new(0xFF, 0xFF, 0xFF);
    private static readonly Farbe GastRand = new(0xDA, 0xD7, 0xD0);
    private static readonly Farbe HeimSchrift = new(0x2E, 0x2D, 0x2A);
    private static readonly Farbe GastSchrift = new(0x6A, 0x69, 0x64);
    private static readonly Farbe Leer = new(0xF7, 0xF6, 0xF3);
    private static readonly Farbe Pflicht = new(0xC0, 0x39, 0x2B);
    private static readonly Farbe Wunsch = new(0xD9, 0x8C, 0x1F);
    private static readonly Farbe Feinschliff = new(0x5F, 0x5F, 0x59);
    private static readonly Farbe Gruen = new(0x2F, 0x8A, 0x52);

    private readonly List<Diagrammhinweis> hinweise = [];

    /// <summary>Holt die Stellen mit Hinweis (je Zelle mit Spiel oder Verstoß) der letzten Zeichnung.</summary>
    public IReadOnlyList<Diagrammhinweis> Hinweise => hinweise;

    /// <summary>Die Farbe eines Gewichts.</summary>
    /// <param name="stufe">Das Gewicht.</param>
    /// <returns>Rot, Orange oder Dunkelgrau.</returns>
    public static Farbe FarbeVon(Stufe stufe) => stufe switch
    {
        Stufe.A => Pflicht,
        Stufe.B => Wunsch,
        _ => Feinschliff,
    };

    /// <summary>Zeichnet die Matrix in die verfügbare Breite (Zellen zwischen 24 und 60 Punkt breit).</summary>
    /// <param name="breite">Die verfügbare Breite.</param>
    /// <returns>Die benötigte Größe.</returns>
    public Zeichengroesse Zeichnen(double breite)
    {
        hinweise.Clear();
        int wochen = m.Wochen.Count;
        if (wochen == 0)
        {
            f?.Text("Noch kein Plan", 0, 0, 13, Farbe.Grau, false);
            return new Zeichengroesse(Math.Max(breite, 200), 24);
        }

        double zelle = Math.Clamp(((double.IsFinite(breite) ? breite : 1200) - Namen) / wochen, MinZelle, MaxZelle);
        double rechts = Namen + (zelle * wochen);
        Monate(zelle);
        double y = Kopf;
        foreach (Saisonzeile z in m.Zeilen)
        {
            f?.Text(z.Mannschaft, 0, y + 4, 12.5, Farbe.Tinte, true);
            string unter = z.Hinweise switch
            {
                0 => "nichts zu beanstanden",
                1 => "1 Hinweis",
                _ => string.Create(Deutsch, $"{z.Hinweise} Hinweise"),
            };
            f?.Text(unter, 0, y + 20, 10.5, Farbe.Grau, false);
            for (int w = 0; w < z.Zellen.Count; w++)
            {
                Zelle(z, z.Zellen[w], Namen + (w * zelle), y, zelle - Luecke, Zeilenhoehe - Luecke);
            }

            y += Zeilenhoehe;
        }

        return new Zeichengroesse(rechts, y + 4);
    }

    /// <summary>Die Farbe eines Gewichts, hell für die Striche langer Pausen.</summary>
    private static Farbe Schraffurfarbe(Stufe stufe) => stufe switch
    {
        Stufe.A => new(0xEF, 0xB3, 0xAC),
        Stufe.B => new(0xF2, 0xCE, 0x97),
        _ => new(0xC4, 0xC2, 0xBB),
    };

    private static string Hinweistext(Saisonzeile z, Saisonzelle c)
    {
        var zeilen = new List<string> { string.Create(Deutsch, $"{z.Mannschaft} · Woche ab {c.Montag:ddd dd.MM.yyyy}") };
        if (c.Spiele.Count == 0)
        {
            zeilen.Add("spielfrei");
        }

        zeilen.AddRange(c.Spiele.Select(s => string.Create(Deutsch, $"{s.Zeitpunkt:ddd dd.MM. HH:mm}  ") + (s.Heim ? "Heimspiel gegen " : "Auswärtsspiel bei ") + s.Gegner));
        zeilen.AddRange(c.Marken.Select(x => "• " + Kriteriumserklaerung.Ziel(x.Kriterium) + ": " + x.Text));
        if (c.Spiele.Count > 0 && c.Marken.Count == 0)
        {
            zeilen.Add("✓ hier ist alles in Ordnung");
        }

        return string.Join(Environment.NewLine, zeilen);
    }

    /// <summary>Die Monate über den Wochen, mit einer Linie am Monatsanfang.</summary>
    private void Monate(double zelle)
    {
        int vorher = -1;
        for (int w = 0; w < m.Wochen.Count; w++)
        {
            DateOnly montag = m.Wochen[w];
            DateOnly sonntag = montag.AddDays(6);
            int monat = sonntag.Month;
            if (monat == vorher)
            {
                continue;
            }

            vorher = monat;
            double x = Namen + (w * zelle);
            f?.Linie(x - 1, 2, x - 1, Kopf - 4, Farbe.Linie, 1);
            string name = sonntag.ToString(zelle < 30 ? "MMM" : "MMMM", Deutsch);
            f?.Text(name, x + 3, 2, 11, Farbe.Grau, true);
        }
    }

    /// <summary>Die Farbe des wichtigsten Verstoßes einer Form in der Zelle.</summary>
    private Farbe Formfarbe(Saisonzelle c, Saisonzeichen zeichen) =>
        c.Marken.Where(x => x.Zeichen == zeichen).MinBy(x => x.Stufe) is { } marke ? farbe?.Invoke(marke.Kriterium) ?? FarbeVon(marke.Stufe) : Feinschliff;

    private void Zelle(Saisonzeile z, Saisonzelle c, double x, double y, double b, double h)
    {
        bool luecke = c.Marken.Any(x => x.Zeichen == Saisonzeichen.Luecke);
        if (c.Spiele.Count == 0)
        {
            f?.Vieleck(Rundrechteck.Punkte(x, y, x + b, y + h, 4), luecke ? Farbe.Weiss : Leer, null, 0, geschlossen: true);
        }

        if (luecke)
        {
            Schraffur(farbe is null ? Schraffurfarbe(c.Marken.First(x => x.Zeichen == Saisonzeichen.Luecke).Stufe) : Formfarbe(c, Saisonzeichen.Luecke), x, y, b, h);
        }

        // Die Spiele übereinander, je ein Kästchen mit dem Kurznamen des Gegners.
        int n = c.Spiele.Count;
        for (int i = 0; i < n; i++)
        {
            Saisonspiel s = c.Spiele[i];
            double oben = y + 1 + (i * (h - 2) / n);
            double unten = y + 1 + ((i + 1) * (h - 2) / n) - (n > 1 ? 1 : 0);
            f?.Vieleck(Rundrechteck.Punkte(x + 1, oben, x + b - 1, unten, 3), s.Heim ? Heim : Gast, s.Heim ? null : GastRand, s.Heim ? 0 : 1, geschlossen: true);
            if (b >= 26 && f is not null)
            {
                double groesse = n > 1 ? 8.5 : 9.5;
                string text = (s.Heim ? "H " : "A ") + s.Kuerzel;
                while (text.Length > 2 && f.TextBreite(text, groesse, true) > b - 4)
                {
                    text = text[..^1];
                }

                double tb = f.TextBreite(text, groesse, true);
                f.Text(text, x + ((b - tb) / 2), ((oben + unten) / 2) - (groesse * 0.7), groesse, s.Heim ? HeimSchrift : GastSchrift, s.Heim);
            }

            if (s.Unterstrichen)
            {
                f?.Rechteck(x + 2, unten - 3.5, b - 4, 3.5, Formfarbe(c, Saisonzeichen.Unterstrich));
            }
        }

        // Rahmen: das wichtigste Gewicht; zwei Spiele in einer Woche gestrichelt.
        if (c.Marken.Any(x => x.Zeichen == Saisonzeichen.Rahmen))
        {
            f?.Vieleck(Rundrechteck.Punkte(x - 1, y - 1, x + b + 1, y + h + 1, 5), null, Formfarbe(c, Saisonzeichen.Rahmen), 2.6, geschlossen: true);
        }
        else if (c.Marken.Any(x => x.Zeichen == Saisonzeichen.Doppel))
        {
            Gestrichelt(x - 1, y - 1, b + 2, h + 2, Formfarbe(c, Saisonzeichen.Doppel));
        }

        if (c.Marken.Any(x => x.Zeichen == Saisonzeichen.Punkt))
        {
            f?.Kreis(x + b - 1, y + 1, 5, Formfarbe(c, Saisonzeichen.Punkt), Farbe.Weiss, 1.5);
        }

        if (c.Marken.Any(x => x.Zeichen == Saisonzeichen.Ecke))
        {
            f?.Vieleck([(x - 1, y + h + 1), (x - 1, y + h - 9), (x + 9, y + h + 1)], Formfarbe(c, Saisonzeichen.Ecke), Farbe.Weiss, 1, geschlossen: true);
        }

        if (c.Geloest)
        {
            f?.Vieleck(Rundrechteck.Punkte(x - 2, y - 2, x + b + 2, y + h + 2, 6), null, Gruen, 2.2, geschlossen: true);
        }

        if (c.Spiele.Count > 0 || c.Marken.Count > 0)
        {
            hinweise.Add(new Diagrammhinweis(x + (b / 2), y + (h / 2), b / 2, Hinweistext(z, c), b, h));
        }
    }

    /// <summary>Schräge Striche über die Zelle.</summary>
    private void Schraffur(Farbe strich, double x, double y, double b, double h)
    {
        for (double d = -h; d < b; d += 8)
        {
            double x1 = Math.Max(x, x + d);
            double y1 = y + h - Math.Max(0, -d);
            double x2 = Math.Min(x + b, x + d + h);
            double y2 = y + h - (x2 - (x + d));
            f?.Linie(x1, y1, x2, y2, strich, 1);
        }
    }

    /// <summary>Ein gestrichelter Rahmen.</summary>
    private void Gestrichelt(double x, double y, double b, double h, Farbe strich)
    {
        const double Strich = 4;
        for (double d = 0; d < b; d += Strich * 2)
        {
            f?.Linie(x + d, y, Math.Min(x + b, x + d + Strich), y, strich, 2);
            f?.Linie(x + d, y + h, Math.Min(x + b, x + d + Strich), y + h, strich, 2);
        }

        for (double d = 0; d < h; d += Strich * 2)
        {
            f?.Linie(x, y + d, x, Math.Min(y + h, y + d + Strich), strich, 2);
            f?.Linie(x + b, y + d, x + b, Math.Min(y + h, y + d + Strich), strich, 2);
        }
    }
}
