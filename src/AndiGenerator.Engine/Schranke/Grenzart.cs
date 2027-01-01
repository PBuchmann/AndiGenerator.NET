// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Schranke;

/// <summary>Für welche Pläne eine bewiesene Grenze gilt.</summary>
public enum Grenzart
{
    /// <summary>Die Pflicht: gilt für jeden Plan.</summary>
    Pflicht,

    /// <summary>Was gleich nach Pflicht und Wünschen kommt: gilt für jeden Plan, der dort so gut ist wie der beste.</summary>
    Vorn,

    /// <summary>Ein späteres Ziel: gilt nur, wenn auch <see cref="Vorn"/> nichts schlechter ist.</summary>
    Danach,

    /// <summary>Ein Ziel für sich: So wenig geht, wenn alles andere außer der Pflicht beliebig schlecht sein darf.</summary>
    Allein,
}
