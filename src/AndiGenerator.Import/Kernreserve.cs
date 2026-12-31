// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace AndiGenerator.Import;

/// <summary>
/// Hält unter Windows ein bis zwei Kerne für die Oberfläche frei (Peter, 23.12.2026): Neue Fäden des Prozesses bekommen von Anfang an nur
/// die übrigen Kerne (CPU Sets, ab Windows 10). CP-SAT startet für jeden Ausschnitt neue Fäden; nachträglich gebremst liefen sie jedes Mal
/// kurz auf allen Kernen, und die Oberfläche blieb stehen. Die Fäden, die es beim Einrichten schon gibt – Oberfläche, Zeichnen, Uhren –,
/// dürfen weiter alle Kerne nutzen.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class Kernreserve
{
    /// <summary>Zugriff zum Setzen der Kerne eines Fadens (<c>THREAD_SET_LIMITED_INFORMATION</c>).</summary>
    private const uint FadenSetzen = 0x0400;

    // Lage der Felder in SYSTEM_CPU_SET_INFORMATION: Größe, Art, Nummer, Gruppe (2 Byte), logischer Prozessor (1 Byte).
    private const int StelleArt = 4;
    private const int StelleNummer = 8;
    private const int StelleGruppe = 12;
    private const int StelleProzessor = 14;

    /// <summary>Die Nummern aller Kerne, solange die Reserve gilt.</summary>
    private static uint[] jeder = [];

    /// <summary>Richtet die Reserve ein; ohne Wirkung, wenn Windows sie nicht kennt oder die Maske keine Kerne freihält.</summary>
    /// <param name="maske">Die Kerne zum Rechnen, 0 = alle.</param>
    /// <returns><c>true</c>, wenn die Reserve gilt.</returns>
    public static bool Einrichten(long maske)
    {
        if (maske == 0)
        {
            return false;
        }

        try
        {
            (uint Nummer, int Prozessor)[] alle = Kerne();
            uint[] rechnen = [.. alle.Where(k => (maske & (1L << k.Prozessor)) != 0).Select(k => k.Nummer)];
            if (rechnen.Length == 0 || rechnen.Length == alle.Length)
            {
                return false;
            }

            jeder = [.. alle.Select(k => k.Nummer)];
            using Process prozess = Process.GetCurrentProcess();
            foreach (ProcessThread faden in prozess.Threads)
            {
                using (faden)
                {
                    AlleKerne(faden.Id);
                }
            }

            return NeueFaeden(GetCurrentProcess(), rechnen, (uint)rechnen.Length);
        }
        catch (Exception fehler) when (fehler is EntryPointNotFoundException or DllNotFoundException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// <summary>Die Nummer des Fadens, der gerade läuft.</summary>
    /// <returns>Die Nummer.</returns>
    [DllImport("kernel32", EntryPoint = "GetCurrentThreadId")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern uint DieserFaden();

    /// <summary>Lässt einen Faden auch auf die freigehaltenen Kerne; ohne Reserve ohne Wirkung.</summary>
    /// <param name="faden">Die Nummer des Fadens.</param>
    public static void AlleKerne(int faden)
    {
        if (jeder.Length == 0)
        {
            return;
        }

        nint griff = FadenOeffnen(FadenSetzen, false, (uint)faden);
        if (griff != 0)
        {
            _ = FadenKerne(griff, jeder, (uint)jeder.Length);
            _ = Schliessen(griff);
        }
    }

    /// <summary>Die Kerne der ersten Prozessorgruppe mit ihrer Nummer als CPU Set.</summary>
    private static (uint Nummer, int Prozessor)[] Kerne()
    {
        _ = KerneLesen(null, 0, out uint laenge, GetCurrentProcess(), 0);
        byte[] daten = new byte[laenge];
        if (laenge == 0 || !KerneLesen(daten, laenge, out laenge, GetCurrentProcess(), 0))
        {
            return [];
        }

        var kerne = new List<(uint Nummer, int Prozessor)>();
        int stelle = 0;
        while (stelle + StelleProzessor < laenge)
        {
            int groesse = BitConverter.ToInt32(daten, stelle);
            if (groesse <= StelleProzessor)
            {
                break;
            }

            if (BitConverter.ToInt32(daten, stelle + StelleArt) == 0 && BitConverter.ToUInt16(daten, stelle + StelleGruppe) == 0)
            {
                kerne.Add((BitConverter.ToUInt32(daten, stelle + StelleNummer), daten[stelle + StelleProzessor]));
            }

            stelle += groesse;
        }

        return [.. kerne];
    }

    [DllImport("kernel32", EntryPoint = "GetCurrentProcess")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetCurrentProcess();

    [DllImport("kernel32", EntryPoint = "GetSystemCpuSetInformation")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool KerneLesen([Out] byte[]? daten, uint platz, out uint laenge, nint prozess, uint reserviert);

    [DllImport("kernel32", EntryPoint = "SetProcessDefaultCpuSets")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool NeueFaeden(nint prozess, uint[] kerne, uint anzahl);

    [DllImport("kernel32", EntryPoint = "SetThreadSelectedCpuSets")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FadenKerne(nint faden, uint[] kerne, uint anzahl);

    [DllImport("kernel32", EntryPoint = "OpenThread")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint FadenOeffnen(uint zugriff, [MarshalAs(UnmanagedType.Bool)] bool vererben, uint nummer);

    [DllImport("kernel32", EntryPoint = "CloseHandle")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Schliessen(nint griff);
}
