// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Kriterien einer Stufe mit ihren Punkten je Verstoß (Peter, 28.12.2026), z. B. <c>WechselSerie=50,Ausweichtermine=3+97</c>: Der zweite
/// Wert zählt zusätzlich für jeden weiteren Verstoß derselben Mannschaft.
/// </summary>
/// <param name="eintraege">Die Kriterien in ihrer Reihenfolge.</param>
public sealed class Punktliste(IReadOnlyList<(Kostenkriterium Kriterium, int Punkte, int Weitere)> eintraege) : IEquatable<Punktliste>
{
    /// <summary>So viele Punkte kann ein Verstoß höchstens zählen.</summary>
    public const int Hoechstens = 100;

    /// <summary>Holt die leere Liste.</summary>
    public static Punktliste Leer { get; } = new([]);

    /// <summary>Holt die Kriterien in ihrer Reihenfolge.</summary>
    public IReadOnlyList<Kostenkriterium> Kriterien { get; } = [.. eintraege.Select(e => e.Kriterium)];

    /// <summary>Liest eine Liste.</summary>
    /// <param name="text">Der Text.</param>
    /// <returns>Die Liste, oder <c>null</c>, wenn er ungültig ist.</returns>
    public static Punktliste? Lesen(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var liste = new List<(Kostenkriterium, int, int)>();
        foreach (string teil in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] paar = teil.Split('=', 2);
            string[] zahlen = paar.Length == 2 ? paar[1].Split('+', 2) : [];
            int weitere = 0;
            if (zahlen.Length == 0 || !Stufeneinteilung.NameLesen(paar[0], out Kostenkriterium k) || liste.Exists(e => e.Item1 == k)
                || !Zahl(zahlen[0], 1, out int punkte) || (zahlen.Length == 2 && !Zahl(zahlen[1], 0, out weitere)))
            {
                return null;
            }

            liste.Add((k, punkte, weitere));
        }

        return new Punktliste(liste);
    }

    /// <summary>Die Punkte eines Kriteriums.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Die Punkte, oder <c>null</c>, wenn es nicht in der Liste steht.</returns>
    public int? Punkte(Kostenkriterium k)
    {
        foreach ((Kostenkriterium kriterium, int punkte, _) in eintraege)
        {
            if (kriterium == k)
            {
                return punkte;
            }
        }

        return null;
    }

    /// <summary>Was jeder weitere Verstoß derselben Mannschaft zusätzlich zählt.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Die Punkte, 0 = nichts.</returns>
    public int Weitere(Kostenkriterium k) => eintraege.FirstOrDefault(e => e.Kriterium == k).Weitere;

    /// <summary>Setzt die Punkte eines Kriteriums; ein neues kommt ans Ende.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="punkte">Die Punkte (begrenzt auf 1 bis <see cref="Hoechstens"/>).</param>
    /// <param name="weitere">Der Zuschlag für jeden weiteren Verstoß (begrenzt auf 0 bis <see cref="Hoechstens"/>).</param>
    /// <returns>Die neue Liste.</returns>
    public Punktliste Mit(Kostenkriterium k, int punkte, int weitere)
    {
        (Kostenkriterium, int, int) neu = (k, Math.Clamp(punkte, 1, Hoechstens), Math.Clamp(weitere, 0, Hoechstens));
        return Punkte(k) is null ? new([.. eintraege, neu]) : new([.. eintraege.Select(e => e.Kriterium == k ? neu : e)]);
    }

    /// <summary>Entfernt ein Kriterium.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Die neue Liste.</returns>
    public Punktliste Ohne(Kostenkriterium k) => new([.. eintraege.Where(e => e.Kriterium != k)]);

    /// <summary>Der Text zum Speichern.</summary>
    /// <returns>z. B. <c>WechselSerie=50,Ausweichtermine=3+97</c>.</returns>
    public string Text() => string.Join(',', eintraege.Select(e => e.Weitere > 0
        ? string.Create(CultureInfo.InvariantCulture, $"{e.Kriterium}={e.Punkte}+{e.Weitere}")
        : string.Create(CultureInfo.InvariantCulture, $"{e.Kriterium}={e.Punkte}")));

    /// <inheritdoc/>
    public bool Equals(Punktliste? other) => other is not null && Text() == other.Text();

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as Punktliste);

    /// <inheritdoc/>
    public override int GetHashCode() => Text().GetHashCode(StringComparison.Ordinal);

    private static bool Zahl(string text, int mindestens, out int zahl) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out zahl) && zahl >= mindestens && zahl <= Hoechstens;
}
