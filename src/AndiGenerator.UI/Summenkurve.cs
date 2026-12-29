// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Presentation;
using AndiGenerator.Rendering;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AndiGenerator.UI;

/// <summary>
/// Die Summenkurve der Seite „Ihr Plan“: gestapelte Flächen, je Ziel eine in seiner Farbe, die wichtigsten unten; darüber als dunkle Linie
/// die Summe, die nur sinkt. Rechts steht, wie viel noch offen ist. Ganz am Anfang sinkt fast alles in Sekunden; die Zeit ist deshalb
/// gestaucht (Wurzel), sonst stünde links nur ein Strich, und die Höhe der Summe genauso (<see cref="Summenbild.Hoehe"/>). Über einer Schicht nennt ein Kasten ihr Ziel.
/// </summary>
public sealed class Summenkurve : Control
{
    /// <summary>Definiert die Eigenschaft <see cref="Bild"/>.</summary>
    public static readonly StyledProperty<Summenbild?> BildProperty = AvaloniaProperty.Register<Summenkurve, Summenbild?>(nameof(Bild));

    private const double Links = 82;

    /// <summary>Der Platz für den Stand in Worten; mit der Vergrößerung daneben steht er dort.</summary>
    private const double Rechts = 138;

    private const double Oben = 10;

    /// <summary>So breit ist die letzte Stufe mindestens; wird der letzte Plan erst am Schluss gefunden, sähe man ihn sonst nicht.</summary>
    private const double LetzteStufe = 40;

    private const double Unten = 22;

    private Point? maus;

    static Summenkurve() => AffectsRender<Summenkurve>(BildProperty);

    /// <summary>Holt oder setzt, was gezeichnet wird.</summary>
    public Summenbild? Bild
    {
        get => GetValue(BildProperty);
        set => SetValue(BildProperty, value);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        // Durchsichtig, damit die Maus auch zwischen den Linien gemeldet wird.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        double breite = Bounds.Width - Links - (Bild is { HatFein: true } ? 12 : Rechts);
        double hoehe = Bounds.Height - Oben - Unten;
        if (Bild is not { Zeiten.Count: > 0 } bild || breite <= 0 || hoehe <= 0)
        {
            return;
        }

        TimeSpan beginn = bild.Zeiten[0];
        double dauer = Math.Max(1, (bild.Ende - beginn).TotalSeconds);
        double Stelle(TimeSpan zeit) => breite * Math.Sqrt(Math.Clamp((zeit - beginn).TotalSeconds / dauer, 0, 1));
        double letzte = Stelle(bild.Zeiten[^1]);
        double stauchung = breite > 2 * LetzteStufe && letzte > breite - LetzteStufe ? (breite - LetzteStufe) / letzte : 1;
        double X(TimeSpan zeit) => Links + (stauchung * Stelle(zeit));
        double Y(double wert) => Oben + (hoehe * (1 - Summenbild.Hoehe(wert)));
        double G(int i, double bis) => Oben + (hoehe * (1 - bild.Grenze(i, bis)));
        var gitter = new Pen(Pinsel.Farbe("Linie"), 1);
        foreach (double wert in bild.Skala)
        {
            context.DrawLine(gitter, new Point(Links, Y(wert)), new Point(Links + breite, Y(wert)));
            Text(context, bild.Beschriftung(wert), new Point(Links - 8, Y(wert)), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: true);
        }

        int stand = maus is { } m && m.X >= Links && m.X <= Links + breite ? Enumerable.Range(0, bild.Zeiten.Count).Last(i => i == 0 || X(bild.Zeiten[i]) <= m.X) : -1;
        int gezeigt = stand < 0 ? -1 : bild.Schichtnummer(stand, 1 - ((maus!.Value.Y - Oben) / hoehe), 3 / hoehe);
        StreamGeometry? umriss = null;
        double[] unten = new double[bild.Zeiten.Count];
        for (int s = 0; s < bild.Schichten.Count; s++)
        {
            Summenschicht schicht = bild.Schichten[s];
            double[] oben = [.. unten.Select((u, i) => u + schicht.Werte[i])];
            StreamGeometry flaeche = Flaeche(unten, oben);
            context.DrawGeometry(Zielfarben.Von(schicht.Farbe), new Pen(Brushes.White, 0.8), flaeche);
            umriss = s == gezeigt ? flaeche : umriss;
            unten = oben;
        }

        context.DrawGeometry(null, new Pen(Pinsel.Farbe("Tinte"), 2.2), Treppe(unten));
        context.DrawLine(new Pen(Pinsel.Farbe("Grau"), 1), new Point(Links, Y(0)), new Point(Links + breite, Y(0)));
        if (!bild.HatFein)
        {
            Stand(context, bild, Links + breite + 10, Math.Clamp(Y(unten[^1]), Oben + 8, Oben + hoehe - 58));
        }

        double y = Oben + hoehe + 12;
        Text(context, "zufällig verteilt", new Point(Links, y), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: false);
        Text(context, "jetzt", new Point(Links + breite, y), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: true);
        if (umriss is not null)
        {
            context.DrawGeometry(null, new Pen(Pinsel.Farbe("Tinte"), 1.6), umriss);
            Hinweiszeichner.Zeichnen(new AvaloniaZeichenflaeche(context), new Diagrammhinweis(maus!.Value.X, maus.Value.Y, 4, bild.Hinweis(gezeigt, stand)), Bounds.Width, Bounds.Height);
        }

        StreamGeometry Flaeche(double[] von, double[] bis)
        {
            var g = new StreamGeometry();
            using StreamGeometryContext c = g.Open();
            c.BeginFigure(new Point(X(bild.Zeiten[0]), G(0, bis[0])), true);
            for (int i = 0; i < bis.Length; i++)
            {
                double ende = i + 1 < bis.Length ? X(bild.Zeiten[i + 1]) : Links + breite;
                c.LineTo(new Point(X(bild.Zeiten[i]), G(i, bis[i])));
                c.LineTo(new Point(ende, G(i, bis[i])));
            }

            for (int i = bis.Length - 1; i >= 0; i--)
            {
                double ende = i + 1 < bis.Length ? X(bild.Zeiten[i + 1]) : Links + breite;
                c.LineTo(new Point(ende, G(i, von[i])));
                c.LineTo(new Point(X(bild.Zeiten[i]), G(i, von[i])));
            }

            c.EndFigure(true);
            return g;
        }

        StreamGeometry Treppe(double[] werte)
        {
            var g = new StreamGeometry();
            using StreamGeometryContext c = g.Open();
            c.BeginFigure(new Point(X(bild.Zeiten[0]), G(0, werte[0])), false);
            for (int i = 0; i < werte.Length; i++)
            {
                c.LineTo(new Point(X(bild.Zeiten[i]), G(i, werte[i])));
                c.LineTo(new Point(i + 1 < werte.Length ? X(bild.Zeiten[i + 1]) : Links + breite, G(i, werte[i])));
            }

            c.EndFigure(false);
            return g;
        }
    }

    /// <summary>Der jetzige Stand in Worten, rechts neben dem Ende der Kurve.</summary>
    /// <param name="context">Die Zeichenfläche.</param>
    /// <param name="bild">Die Kurve.</param>
    /// <param name="x">Der linke Rand.</param>
    /// <param name="y">Die Mitte der ersten Zeile.</param>
    internal static void Stand(DrawingContext context, Summenbild bild, double x, double y)
    {
        Text(context, bild.Stand, new Point(x, y), "Tinte", 13, FontWeight.SemiBold, rechtsbuendig: false);
        Text(context, bild.Zusatz, new Point(x, y + 17), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: false);
        string[] zeilen = [.. new[] { bild.Zuletzt, bild.Unvermeidbar }.Where(t => t.Length > 0)];
        for (int i = 0; i < zeilen.Length; i++)
        {
            Text(context, zeilen[i], new Point(x, y + 33 + (16 * i)), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: false);
        }
    }

    /// <summary>Schreibt eine Zeile.</summary>
    /// <param name="context">Die Zeichenfläche.</param>
    /// <param name="text">Der Text.</param>
    /// <param name="mitte">Der Rand links oder rechts, auf halber Höhe.</param>
    /// <param name="farbe">Der Name der Farbe.</param>
    /// <param name="groesse">Die Schriftgröße.</param>
    /// <param name="dicke">Die Strichstärke.</param>
    /// <param name="rechtsbuendig">Ob der Text vor dem Rand endet.</param>
    internal static void Text(DrawingContext context, string text, Point mitte, string farbe, double groesse, FontWeight dicke, bool rechtsbuendig)
    {
        var t = new FormattedText(text, CultureInfo.GetCultureInfo("de-DE"), FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, dicke), groesse, Pinsel.Farbe(farbe));
        context.DrawText(t, new Point(rechtsbuendig ? mitte.X - t.Width : mitte.X, mitte.Y - (t.Height / 2)));
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        maus = e.GetPosition(this);
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        maus = null;
        InvalidateVisual();
    }
}
