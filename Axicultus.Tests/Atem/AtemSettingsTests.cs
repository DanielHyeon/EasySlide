using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Axicultus.Atem;
using Xunit;

namespace Axicultus.Wpf.Tests.Atem;

public sealed class AtemSettingsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "axicultus-atem-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private string FilePath => Path.Combine(_folder, AtemSettings.FileName);

    private AtemSettings ReadFile(string json)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, json);
        return AtemSettings.Read(_folder);
    }

    [Fact]
    public void WithoutAFileItIsNotUsed()
    {
        Assert.Equal(new AtemSettings(AtemMode.NotUsed, ""), AtemSettings.Read(_folder));
        Assert.False(Directory.Exists(_folder));
    }

    // The common case at every start (no atem.json): read without an exception, not even a caught one.
    [Fact]
    public void AMissingFileIsReadWithoutAnException()
    {
        Directory.CreateDirectory(_folder);
        int thread = Environment.CurrentManagedThreadId, thrown = 0;
        void Count(object? sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            if (Environment.CurrentManagedThreadId == thread) thrown++;
        }
        AppDomain.CurrentDomain.FirstChanceException += Count;
        try { Assert.Equal(new AtemSettings(), AtemSettings.Read(_folder)); }
        finally { AppDomain.CurrentDomain.FirstChanceException -= Count; }
        Assert.Equal(0, thrown);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"mode\":\"usb\"")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"usb\"")]
    [InlineData("{}")]
    [InlineData("{\"mode\":2,\"address\":true}")]
    [InlineData("{\"mode\":null,\"address\":null}")]
    [InlineData("{\"mode\":\"serial\"}")]
    [InlineData("{\"mode\":\"\"}")]
    [InlineData("{\"mode\":\"2\"}")]
    public void ADamagedFileReadsAsTheDefault(string json) =>
        Assert.Equal(new AtemSettings(), ReadFile(json));

    [Theory]
    [InlineData("{\"mode\":\"usb\",\"address\":7}", AtemMode.Usb, "")]
    [InlineData("{\"mode\":\"bogus\",\"address\":\"10.0.0.5\"}", AtemMode.NotUsed, "10.0.0.5")]
    [InlineData("{\"mode\":\"network\",\"address\":\" 192.168.10.240 \",\"other\":1}", AtemMode.Network, "192.168.10.240")]
    [InlineData("{\"mode\":\"Network\",\"address\":\"10.0.0.5\"}", AtemMode.Network, "10.0.0.5")]
    [InlineData("{\"mode\":\"notUsed\",\"address\":\"10.0.0.5\"}", AtemMode.NotUsed, "10.0.0.5")]
    [InlineData("{\"mode\":\"usb \",\"address\":\"\"}", AtemMode.Usb, "")]
    [InlineData("{\"mode\":\"\\tNetwork\\n\",\"address\":\"10.0.0.5\"}", AtemMode.Network, "10.0.0.5")]
    // a lone surrogate escape: valid JSON, not a string .NET can hold
    [InlineData("{\"mode\":\"\\ud800\",\"address\":\"10.0.0.5\"}", AtemMode.NotUsed, "10.0.0.5")]
    [InlineData("{\"mode\":\"usb\",\"address\":\"\\udc00\"}", AtemMode.Usb, "")]
    public void EachFieldReadsOnItsOwn(string json, AtemMode mode, string address) =>
        Assert.Equal(new AtemSettings(mode, address), ReadFile(json));

    public static readonly TheoryData<byte[]> AsNotepadSavesIt = new()
    {
        System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes("{\"mode\":\"network\",\"address\":\"10.0.0.5\"}")).ToArray(),
        System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes("{\"mode\":\"network\",\"address\":\"10.0.0.5\"}")).ToArray(),
        System.Text.Encoding.UTF8.GetBytes("{\"mode\":\"network\",\"address\":\"10.0.0.5\",}"),
        System.Text.Encoding.UTF8.GetBytes("// the church's ATEM\n{\"mode\":\"network\", /* lan */ \"address\":\"10.0.0.5\"}"),
    };

    [Theory]
    [MemberData(nameof(AsNotepadSavesIt))]
    public void AHandEditedFileIsRead(byte[] file)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(FilePath, file);
        Assert.Equal(new AtemSettings(AtemMode.Network, "10.0.0.5"), AtemSettings.Read(_folder));
    }

    [Fact]
    public void AFileAnotherProgramHoldsReadsAsTheDefaultAndCannotBeReplaced()
    {
        Assert.True(new AtemSettings(AtemMode.Network, "10.0.0.5").Write(_folder));
        using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal(new AtemSettings(), AtemSettings.Read(_folder));
            Assert.False(new AtemSettings(AtemMode.Usb).Write(_folder));
        }
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.False(new AtemSettings(AtemMode.Usb).Write(_folder));

        Assert.Equal(new AtemSettings(AtemMode.Network, "10.0.0.5"), AtemSettings.Read(_folder));
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(_folder));
    }

    [Fact]
    public void AFolderThatCannotBeMadeIsNotSaved()
    {
        Directory.CreateDirectory(_folder);
        var file = Path.Combine(_folder, "not a folder");
        File.WriteAllText(file, "");
        Assert.False(new AtemSettings(AtemMode.Usb).Write(file));
    }

    [Fact]
    public void AFolderInPlaceOfTheFileReadsAsTheDefault()
    {
        Directory.CreateDirectory(FilePath);
        Assert.Equal(new AtemSettings(), AtemSettings.Read(_folder));
    }

    [Theory]
    [InlineData(AtemMode.NotUsed, "")]
    [InlineData(AtemMode.Usb, "")]
    [InlineData(AtemMode.Network, "192.168.10.240")]
    public void WhatIsWrittenReadsBack(AtemMode mode, string address)
    {
        Assert.True(new AtemSettings(AtemMode.Network, "10.0.0.1").Write(_folder));
        Assert.True(new AtemSettings(mode, address).Write(_folder));

        Assert.Equal(new AtemSettings(mode, address), AtemSettings.Read(_folder));
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(_folder));
        using var file = JsonDocument.Parse(File.ReadAllText(FilePath));
        Assert.Equal(address, file.RootElement.GetProperty("address").GetString());
    }

    [Fact]
    public void NotUsedMakesNoConnection() => Assert.Null(new AtemSettings().CreateConnection());

    [Fact]
    public void UsbMakesTheSdkConnectionAndTheAddressMakesTheNetworkOne()
    {
        using var usb = new AtemSettings(AtemMode.Usb, "10.0.0.5").CreateConnection();
        Assert.IsType<UsbAtemConnection>(usb);
        using var network = new AtemSettings(AtemMode.Network, "10.0.0.5").CreateConnection();
        Assert.IsType<NetworkAtemConnection>(network);
        Assert.Equal(AtemState.NotConnected, network!.Status.State);
    }

    [Fact]
    public void ANetworkSettingWithoutAnAddressFailsAndNeverFallsBackToUsb()
    {
        using var network = new AtemSettings(AtemMode.Network, "").CreateConnection();
        Assert.IsType<NetworkAtemConnection>(network);
        network!.Start();
        Assert.Equal(new AtemStatus(AtemState.Failed, AtemFailure.InvalidAddress), network.Status);
    }
}
