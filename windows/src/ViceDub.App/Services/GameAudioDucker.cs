// SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.InteropServices;
using CouchSubs.Core;
using CouchSubs.Shell;

namespace ViceDub.App.Services;

/// <summary>
/// Dublaj çalarken Remote Play ve chiaki oturumlarının Windows ses seviyesini kısar, bitince eski haline alır.
/// COM çağrısı olmazsa dublaj yine çalar.
/// </summary>
internal static class GameAudioDucker
{
    private const float Ducked = 0.22f;
    private static readonly object Gate = new();
    private static readonly List<(ISimpleAudioVolume Volume, float Level)> Held = [];

    public static void Duck()
    {
        lock (Gate)
        {
            if (Held.Count > 0) return;
            try
            {
                foreach (var volume in Sessions())
                {
                    volume.GetMasterVolume(out var level);
                    if (level <= Ducked) continue;
                    volume.SetMasterVolume(Ducked, Guid.Empty);
                    Held.Add((volume, level));
                }
            }
            catch (Exception error) when (error is COMException or InvalidComObjectException or InvalidCastException)
            {
                SubtitleLog.Write($"Dublaj: oyun sesi kısılamadı ({error.GetType().Name})");
                Release();
            }
        }
    }

    public static void Release()
    {
        lock (Gate)
        {
            foreach (var (volume, level) in Held)
            {
                try { volume.SetMasterVolume(level, Guid.Empty); }
                catch (Exception error) when (error is COMException or InvalidComObjectException) { }
            }
            Held.Clear();
        }
    }

    private static IEnumerable<ISimpleAudioVolume> Sessions()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        // eRender = 0, eConsole = 0
        enumerator.GetDefaultAudioEndpoint(0, 0, out var device);
        var iid = typeof(IAudioSessionManager2).GUID;
        device.Activate(ref iid, 23, 0, out var manager);
        var sessions = (IAudioSessionManager2)manager;
        sessions.GetSessionEnumerator(out var list);
        list.GetCount(out var count);
        for (var i = 0; i < count; i++)
        {
            list.GetSession(i, out var control);
            if (control is not IAudioSessionControl2 info) continue;
            info.GetProcessId(out var pid);
            if (pid == 0) continue;
            string? name = null;
            try { name = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; }
            catch (ArgumentException) { }
            if (!RemotePlayAudio.ShouldDuck(name)) continue;
            if (control is ISimpleAudioVolume volume) yield return volume;
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int NotUsed();
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, nint activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(ref Guid guid, uint flags, [MarshalAs(UnmanagedType.IUnknown)] out object session);
        [PreserveSig] int GetSimpleAudioVolume(ref Guid guid, uint flags, [MarshalAs(UnmanagedType.IUnknown)] out object volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator enumerator);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out IAudioSessionControl2 session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        [PreserveSig] int GetGroupingParam(out Guid grouping);
        [PreserveSig] int SetGroupingParam(ref Guid grouping, ref Guid context);
        [PreserveSig] int RegisterAudioSessionNotification(nint notification);
        [PreserveSig] int UnregisterAudioSessionNotification(nint notification);
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out uint processId);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference(bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, Guid context);
        [PreserveSig] int GetMute(out bool mute);
    }
}
