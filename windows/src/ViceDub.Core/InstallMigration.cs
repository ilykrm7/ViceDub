// SPDX-License-Identifier: AGPL-3.0-only

namespace ViceDub.Core;

/// <summary>
/// Names written by builds from before the ViceDub rename. Existing firewall rules,
/// encrypted settings, and environment variables keep working.
/// </summary>
public static class InstallMigration
{
    public const string EnvironmentPrefix = "VICEDUB_";
    public const string PreviousEnvironmentPrefix = "COUCHSUBS_";
    public const string PreviousFirewallRule = "CouchSubs";
    public const string PreviousFirewallTcp = "CouchSubs - Local TCP";
    public const string PreviousFirewallUdp = "CouchSubs - Local UDP";
    public const string PreviousSecureEntropy = "couchsubs-secure-store";

    public static string? Variable(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (!string.IsNullOrEmpty(value)) return value;
        if (!name.StartsWith(EnvironmentPrefix, StringComparison.Ordinal)) return null;
        var previous = Environment.GetEnvironmentVariable(PreviousEnvironmentPrefix + name[EnvironmentPrefix.Length..]);
        return string.IsNullOrEmpty(previous) ? null : previous;
    }
}
