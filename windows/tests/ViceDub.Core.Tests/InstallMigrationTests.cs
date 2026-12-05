// SPDX-License-Identifier: AGPL-3.0-only

namespace ViceDub.Core.Tests;

public class InstallMigrationTests
{
    [Fact]
    public void PreviousEnvironmentNameStillResolves()
    {
        var suffix = "MIGRATION_TEST_" + Guid.NewGuid().ToString("N");
        var name = InstallMigration.EnvironmentPrefix + suffix;
        var previous = InstallMigration.PreviousEnvironmentPrefix + suffix;
        Environment.SetEnvironmentVariable(previous, "eski");
        try
        {
            Assert.Equal("eski", InstallMigration.Variable(name));
            Environment.SetEnvironmentVariable(name, "yeni");
            Assert.Equal("yeni", InstallMigration.Variable(name));
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
            Environment.SetEnvironmentVariable(previous, null);
        }
    }
}
