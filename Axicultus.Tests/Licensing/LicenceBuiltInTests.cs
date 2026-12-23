using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Axicultus.Licensing;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Licensing;

/// <summary>The accounts service that is built into the programs. None today: the check is off.</summary>
public sealed class LicenceBuiltInTests
{
    // Off, or a service that can work: a wrong value would be seen only when a church cannot send.
    private static bool NoneOrUsable(LicenceCheckOptions? options) =>
        options is null || (options.Server.Scheme == Uri.UriSchemeHttps && options.PublicKeys.Count > 0
            // A token of another key gets as far as its signature only when the built-in key is a point of the curve.
            && options.PublicKeys.All(key => LicenceToken.Verify(
                TestLicences.Sign(TestLicences.Payload([], 1, 2, keyId: key.Key)), key.Value).Error == LicenceTokenError.Signature));

    [Fact]
    public void TheBuiltInServiceIsNoneOrUsable() => NoneOrUsable(LicenceCheckOptions.BuiltIn).Should().BeTrue();

    [Fact]
    public void TheRuleForTheBuiltInServiceFindsAWrongOne()
    {
        static LicenceCheckOptions With(string server, string? key) =>
            new(new Uri(server), key is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["key-1"] = key });

        NoneOrUsable(With("https://accounts.example.org/", TestLicences.OtherPublicKey)).Should().BeTrue();
        NoneOrUsable(With("http://accounts.example.org/", TestLicences.OtherPublicKey)).Should().BeFalse();
        NoneOrUsable(With("https://accounts.example.org/", null)).Should().BeFalse();
        NoneOrUsable(With("https://accounts.example.org/", TestLicences.OtherPublicKey[..^2])).Should().BeFalse();
        NoneOrUsable(With("https://accounts.example.org/", TestLicences.PublicKey)).Should().BeFalse("its private key is in the tests");
    }

    /// <summary>No variable, argument or setting of the PC turns the check on or off.</summary>
    [Fact]
    public void TheLicenceCodeReadsNoSwitchFromOutsideTheProgram()
    {
        string? root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "Axicultus.sln"))) root = Path.GetDirectoryName(root);
        string[] files = Directory.GetFiles(Path.Combine(root!, "Axicultus.Core", "Licensing"), "*.cs");

        files.Should().NotBeEmpty();
        foreach (string file in files)
            foreach (string source in new[] { "Environment.", "AppContext.", "Microsoft.Win32", "ConfigurationManager" })
                File.ReadAllText(file).Should().NotContain(source, Path.GetFileName(file));
    }

    [Fact]
    public void TheLicenceFolderIsOneFixedNameUnderTheGivenParent() =>
        ProductStorage.LicenceStateDirectory(@"X:\Local").Should().Be(@"X:\Local\AxicultusLicence");
}
