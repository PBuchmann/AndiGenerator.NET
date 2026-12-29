// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Presentation;
using AndiGenerator.Rendering;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AndiGenerator.UI;

/// <summary>Der späte Teil der Summenkurve, vergrößert: eine Treppe mit einem Punkt je besserem Plan; die Maus nennt, was er geändert hat.</summary>
public sealed class Feinkurve : Control
{
    /// <summary>Definiert die Eigenschaft <see cref="Bild"/>.</summary>
    public static readonly StyledProperty<Summenbild?> BildProperty = AvaloniaProperty.Register<Feinkurve, Summenbild?>(nameof(Bild));

    private const double Links = 70;

    private const double Rechts = 146;

    private const double Oben = 10;

    private const double Unten = 22;

    /// <summary>So breit ist eine Zeitangabe mit Abstand.</summary>
    private const double Zeitbreite = 58;

    /// <summary>So breit ist „jetzt 12:34 min“ mit Abstand.</summary>
    private const double EndeBreite = 90;

    private Point? maus;

    static Feinkurve() => AffectsRender<Feinkurve>(BildProperty);

    /// <summary>Holt oder setzt die Summenkurve, deren später Teil gezeichnet wird.</summary>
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
        double breite = Bounds.Width - Links - Rechts;
        double hoehe = Bounds.Height - Oben - Unten;
        if (Bild is not { Fein: { } fein } bild || breite <= 0 || hoehe <= 0)
        {
            return;
        }

        double X(double stelle) => Links + (breite * stelle);
        double Y(double stelle) => Oben + (hoehe * (1 - stelle));
        var gitter = new Pen(Pinsel.Farbe("Linie"), 1);
        foreach (Achsenmarke m in fein.Hoehen)
        {
            context.DrawLine(gitter, new Point(Links, Y(m.Stelle)), new Point(Links + breite, Y(m.Stelle)));
            Summenkurve.Text(context, m.Text, new Point(Links - 8, Y(m.Stelle)), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: true);
        }

        double frei = double.MinValue;
        foreach (Achsenmarke m in fein.Zeiten)
        {
            // In einem schmalen Fenster fallen Zeiten in der Mitte weg, statt übereinander zu stehen.
            bool mitte = m.Stelle is > 0 and < 1;
            if (mitte && (X(m.Stelle) < frei || X(m.Stelle) + Zeitbreite > X(1) - EndeBreite))
            {
                continue;
            }

            frei = X(m.Stelle) + Zeitbreite;
            context.DrawLine(gitter, new Point(X(m.Stelle), Oben + hoehe), new Point(X(m.Stelle), Oben + hoehe + 4));
            Summenkurve.Text(context, m.Text, new Point(X(m.Stelle), Oben + hoehe + 13), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: m.Stelle >= 1);
        }

        var linie = new StreamGeometry();
        using (StreamGeometryContext c = linie.Open())
        {
            c.BeginFigure(new Point(X(fein.Punkte[0].X), Y(fein.Punkte[0].Y)), false);
            for (int i = 1; i < fein.Punkte.Count; i++)
            {
                c.LineTo(new Point(X(fein.Punkte[i].X), Y(fein.Punkte[i - 1].Y)));
                c.LineTo(new Point(X(fein.Punkte[i].X), Y(fein.Punkte[i].Y)));
            }

            c.LineTo(new Point(Links + breite, Y(fein.Punkte[^1].Y)));
            c.EndFigure(false);
        }

        context.DrawGeometry(null, new Pen(Pinsel.Farbe("Tinte"), 2.2), linie);
        Feinpunkt? gezeigt = maus is { } p && p.X >= Links - 6 && p.X <= Links + breite + 6 ? fein.Punkte.MinBy(f => Math.Abs(X(f.X) - p.X)) : null;
        foreach (Feinpunkt f in fein.Punkte)
        {
            double r = f == gezeigt ? 5.5 : 3.5;
            context.DrawEllipse(Pinsel.Farbe("Akzent"), new Pen(Brushes.White, 1), new Point(X(f.X), Y(f.Y)), r, r);
        }

        Summenkurve.Stand(context, bild, Links + breite + 12, Math.Clamp(Y(fein.Punkte[^1].Y), Oben + 8, Oben + hoehe - 58));
        if (gezeigt is not null)
        {
            Hinweiszeichner.Zeichnen(new AvaloniaZeichenflaeche(context), new Diagrammhinweis(X(gezeigt.X), Y(gezeigt.Y), 6, gezeigt.Hinweis), Bounds.Width, Bounds.Height);
        }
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
