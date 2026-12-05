// SPDX-License-Identifier: AGPL-3.0-only

namespace ViceDub.RemotePlay.Tests;

/// <summary>Yerel kütüphane (vicedub_native) yüklenemiyorsa testi atlar: Mac'te ve DLL'siz derlemede.</summary>
public sealed class NativeFactAttribute : FactAttribute
{
    public NativeFactAttribute()
    {
        if (!NativeMethods.IsAvailable) Skip = "vicedub_native is not available on this machine";
    }
}
