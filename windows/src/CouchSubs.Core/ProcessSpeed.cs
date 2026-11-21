// SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.InteropServices;

namespace CouchSubs.Core;

/// <summary>
/// Windows 11 öndeki pencereye ait olmayan süreçleri "verimli" sayıp kısar (EcoQoS: verimli çekirdekler, düşük saat hızı).
/// Oyun Remote Play penceresindeyken yazı tanıma, çeviri ve ses üretimi bu yüzden birkaç kat yavaşlıyordu.
/// </summary>
public static class ProcessSpeed
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(IntPtr process, int informationClass, ref PowerThrottlingState information, int size);

    private const int ProcessPowerThrottling = 4;
    private const uint ExecutionSpeed = 0x1;

    /// <summary>Sürecin güç kısıtlamasını kapatır; Windows desteklemiyorsa sessizce geçer.</summary>
    public static bool DisableThrottling(IntPtr process)
    {
        var state = new PowerThrottlingState { Version = 1, ControlMask = ExecutionSpeed, StateMask = 0 };
        try { return SetProcessInformation(process, ProcessPowerThrottling, ref state, Marshal.SizeOf<PowerThrottlingState>()); }
        catch (EntryPointNotFoundException) { return false; }
    }
}
