using System;
using CrmApp.Services;
using Xunit;

namespace CrmApp.Tests;

public sealed class UpdateCheckerTests
{
    [Theory]
    [InlineData("v1.4.0", 1, 4, 0)]
    [InlineData("1.4.0", 1, 4, 0)]
    [InlineData("v1.4.0-preview.0+git123", 1, 4, 0)]
    [InlineData("V2.1.3.4", 2, 1, 3, 4)]
    public void ParseVersion_HandlesTagsAndMetadata(
        string tag,
        int major,
        int minor,
        int build,
        int? revision = null)
    {
        var version = UpdateChecker.ParseVersion(tag);

        Assert.NotNull(version);
        var expected = revision.HasValue
            ? new Version(major, minor, build, revision.Value)
            : new Version(major, minor, build);

        Assert.Equal(expected, version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("invalid")]
    [InlineData("vABC")]
    public void ParseVersion_ReturnsNull_ForInvalidInput(string? tag)
    {
        Assert.Null(UpdateChecker.ParseVersion(tag));
    }

    [Theory]
    [InlineData("1.3.0", "v1.4.0", true)]
    [InlineData("v1.4.0-preview.0", "v1.4.0", false)] // Samme parsed major.minor.build
    [InlineData("v1.4.0", "v1.4.0", false)]
    [InlineData("v2.0.0", "v1.9.9", false)]
    [InlineData("v1.4.0", "invalid", false)]
    public void IsUpdateAvailable_ComparesVersionsAsExpected(
        string currentTag,
        string latestTag,
        bool expected)
    {
        Assert.Equal(expected, UpdateChecker.IsUpdateAvailable(currentTag, latestTag));
    }
}